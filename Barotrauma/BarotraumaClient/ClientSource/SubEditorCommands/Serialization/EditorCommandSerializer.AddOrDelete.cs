// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Barotrauma.Items.Components;

namespace Barotrauma
{
    // T61c: add/delete and inventory commands. Format and ID scheme: docs/two-worlds/reports/T61c.md.
    internal static partial class EditorCommandSerializer
    {
        /// <summary>
        /// Builds the command without touching the world. The entities of an "add" do not exist yet and those of a "delete" are only
        /// looked up by the first Execute (<see cref="AddOrDeleteCommand.CanExecute"/> tells whether that can work), so only a
        /// malformed element gives null here.
        /// </summary>
        private static partial Command? DeserializeAddOrDelete(XElement element, IEditorEntityResolver resolver) =>
            AddOrDeleteCommand.FromXml(element);

        private static partial Command? DeserializeInventoryPlace(XElement element, IEditorEntityResolver resolver) =>
            InventoryPlaceCommand.FromXml(element, resolver);

        private static partial Command? DeserializeInventoryMove(XElement element, IEditorEntityResolver resolver) =>
            InventoryMoveCommand.FromXml(element, resolver);

        /// <summary>
        /// The network name of an inventory: its owner. An item's container is its <see cref="ItemContainer"/> component index
        /// ("12:0"), a character's inventory is the character ("5"). The inventory a replaced one points to is used (undo and redo of
        /// an add or delete rebuild containers). Null when the owner has no editor reference.
        /// </summary>
        internal static EditorRef? InventoryRef(Inventory inventory)
        {
            inventory = inventory.GetReplacementOrThis();
            switch (inventory.Owner)
            {
                case Item item when inventory is ItemInventory itemInventory:
                    int index = item.Components.IndexOf(itemInventory.Container);
                    return index < 0 ? null : new EditorRef(item.ID, index);
                case Character character:
                    return new EditorRef(character.ID);
                default:
                    return null;
            }
        }

        /// <summary>Finds the inventory <see cref="InventoryRef"/> wrote. Null if its owner does not exist here.</summary>
        internal static Inventory? ResolveInventory(EditorRef reference, IEditorEntityResolver resolver)
        {
            Entity? entity = resolver.FindEntity(reference.EntityId);
            if (reference.ComponentIndex < 0) { return (entity as Character)?.Inventory; }
            if (entity is Item item &&
                reference.ComponentIndex < item.Components.Count &&
                item.Components[reference.ComponentIndex] is ItemContainer container)
            {
                return container.Inventory;
            }
            return null;
        }

        /// <summary>
        /// Dev check (console "shipyard roundtrip apply"): plays the last "add" command of the undo list as a second editor would. The
        /// command is serialized and undone, the XML is deserialized and executed (the entities must come back with the same IDs and the
        /// same saved XML), then the same XML with deleted="true" is applied and undone (the entities must go, then come back).
        /// The history keeps working: the received command replaces the original one.
        /// </summary>
        public static IEnumerable<string> ReplayLastAdd(List<Command> commands)
        {
            if (commands.Count == 0 || commands[^1] is not AddOrDeleteCommand last)
            {
                yield return "The last command is not an add/delete command.";
                yield break;
            }
            XElement? xml = null;
            string? error = null;
            try { xml = last.Serialize(); }
            catch (System.Exception e) { error = e.Message; }
            if (xml == null) { yield return $"Serialize failed: {error}"; yield break; }
            if (xml.Attribute("deleted")?.Value != "false")
            {
                yield return "The last command is a deletion; place an item first.";
                yield break;
            }
            // every entity of the command and of the nested ones
            var ids = xml.DescendantsAndSelf("entities").Elements().Select(static e => ushort.Parse(e.Attribute("ID")!.Value)).ToList();
            var before = ids.Select(id => (Entity.FindEntityByID(id) as MapEntity)).ToList();
            if (before.Any(static e => e == null || e.Removed)) { yield return "The entities of the last command are not in the world (undone?)."; yield break; }
            string SavedXml(ushort id) => ((MapEntity)Entity.FindEntityByID(id)!).Save(new XElement("root")).ToString(SaveOptions.DisableFormatting);
            var xmlBefore = ids.Select(SavedXml).ToList();

            last.UnExecute();
            yield return $"Undone: {ids.Count(static id => Entity.FindEntityByID(id) == null)}/{ids.Count} entities gone.";

            var resolver = new CurrentWorldEntityResolver();
            var received = AddOrDeleteCommand.FromXml(XElement.Parse(xml.ToString(SaveOptions.DisableFormatting)));
            if (received == null) { yield return "FAILED: FromXml returned null."; yield break; }
            yield return $"CanExecute: {received.CanExecute(resolver)}";
            received.Execute();
            commands[^1] = received;
            int back = ids.Count(static id => Entity.FindEntityByID(id) != null);
            yield return $"{(back == ids.Count ? "ok" : "FAILED")}: received add executed, {back}/{ids.Count} entities back with their IDs.";
            for (int i = 0; i < ids.Count; i++)
            {
                if (Entity.FindEntityByID(ids[i]) == null) { continue; }
                if (SavedXml(ids[i]) != xmlBefore[i]) { yield return $"FAILED: entity {ids[i]} differs from the original: {FirstDifference(xmlBefore[i], SavedXml(ids[i]))}"; }
            }
            yield return $"Same XML after the round trip: {(received.Serialize().ToString(SaveOptions.DisableFormatting) == xml.ToString(SaveOptions.DisableFormatting) ? "ok" : "FAILED (the command XML changed)")}";

            XElement deleteXml = XElement.Parse(xml.ToString(SaveOptions.DisableFormatting));
            SetDeleted(deleteXml);
            var delete = AddOrDeleteCommand.FromXml(deleteXml);
            if (delete == null) { yield return "FAILED: FromXml returned null for the deletion."; yield break; }
            yield return $"CanExecute (delete): {delete.CanExecute(resolver)}";
            delete.Execute();
            int left = ids.Count(static id => Entity.FindEntityByID(id) != null);
            yield return $"{(left == 0 ? "ok" : "FAILED")}: received delete executed, {left} entities left.";
            delete.UnExecute();
            yield return $"Undo of the received delete created IDs: {string.Join(" ", delete.CreatedIds)} (the entities were {string.Join(" ", ids)}).";
            yield return "Done. The undo list keeps the received add command; undo/redo it to check the history.";
        }


        /// <summary>
        /// Dev check (console "shipyard roundtrip selftest"): clones a container that holds items and a wire with the two devices it
        /// connects, stores each clone set as an "add" command and replays it with <see cref="ReplayLastAdd"/>.
        /// </summary>
        public static IEnumerable<string> ReplaySelfTest(List<Command> commands)
        {
            Item? container = Item.ItemList.FirstOrDefault(static i => !i.Removed && i.GetComponents<ItemContainer>().Any(static c => c.Inventory != null && c.Inventory.AllItems.Any()));
            Item? wireItem = Item.ItemList.FirstOrDefault(static i => !i.Removed && i.GetComponent<Wire>() is { } w && w.Connections[0] != null && w.Connections[1] != null && w.Connections[0]!.Item != w.Connections[1]!.Item);
            var sets = new List<(string, List<MapEntity>)>();
            if (container != null) { sets.Add(("container with contents", new List<MapEntity> { container })); }
            if (wireItem != null)
            {
                var w = wireItem.GetComponent<Wire>();
                sets.Add(("wire and its two devices", new List<MapEntity> { wireItem, w.Connections[0]!.Item, w.Connections[1]!.Item }));
            }
            if (container != null)
            {
                ItemContainer itemContainer = container.GetComponents<ItemContainer>().First(static c => c.Inventory != null && c.Inventory.AllItems.Any());
                Inventory inventory = itemContainer.Inventory;
                Item item = inventory.AllItems.First();
                int slot = inventory.FindIndex(item);
                var resolver = new CurrentWorldEntityResolver();
                var place = new InventoryPlaceCommand(inventory, new List<Item> { item }, false);
                var move = new InventoryMoveCommand(inventory, inventory, item, slot, slot);
                foreach (Command command in new Command[] { place, move })
                {
                    RoundTripResult result = RoundTrip(command, resolver);
                    yield return $"{result.State}: {command.GetType().Name} {(result.State == RoundTripState.Ok ? ((IReplicableCommand)command).Serialize().ToString(SaveOptions.DisableFormatting) : result.Detail)}";
                    Command? copy = Deserialize(((IReplicableCommand)command).Serialize(), resolver);
                    copy?.Execute();
                    yield return $"executed the received copy: item still in slot {inventory.FindIndex(item)} (was {slot}), parent inventory is the same: {item.ParentInventory == inventory}";
                }
            }
            foreach (var (name, originals) in sets)
            {
                yield return $"--- {name}";
                List<MapEntity> clones = MapEntity.Clone(originals);
                SubEditorScreen.StoreCommand(new AddOrDeleteCommand(clones, false));
                foreach (string line in ReplayLastAdd(commands)) { yield return line; }
            }
        }

        private static string FirstDifference(string a, string b)
        {
            int i = 0;
            while (i < a.Length && i < b.Length && a[i] == b[i]) { i++; }
            int start = System.Math.Max(0, i - 40);
            return $"at {i}: \"{a.Substring(start, System.Math.Min(120, a.Length - start))}\" vs \"{b.Substring(start, System.Math.Min(120, b.Length - start))}\"";
        }

        private static void SetDeleted(XElement command)
        {
            command.SetAttributeValue("deleted", "true");
            foreach (XElement nested in command.Element("contained")?.Elements() ?? Enumerable.Empty<XElement>()) { SetDeleted(nested); }
        }
    }
}
