// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
// Moved from SubEditorCommands.cs (T60); made replicable between editors (T61c, see docs/two-worlds/reports/T61c.md).
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Barotrauma.Extensions;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barotrauma
{
    /// <summary>
    /// A command that removes and unremoves map entities
    /// <see cref="ItemPrefab"/>
    /// <see cref="StructurePrefab"/>
    /// <seealso cref="SubEditorScreen"/>
    /// </summary>
    internal class AddOrDeleteCommand : Command, IReplicableCommand
    {
        private readonly Dictionary<InventorySlotItem, Inventory> PreviousInventories = new Dictionary<InventorySlotItem, Inventory>();
        public readonly List<MapEntity> Receivers;
        private readonly List<MapEntity> CloneList;
        private readonly bool WasDeleted;
        private readonly List<AddOrDeleteCommand> ContainedItemsCommand = new List<AddOrDeleteCommand>();

        // We need to 'snapshot' the state of the circuit box and the best way to do that is to save it to XML.
        private readonly List<XElement> CircuitBoxData = new List<XElement>();

        // MODIFIED (two worlds, T61c): what a peer needs to apply the command in its own world. Captured when the command is made,
        // while the receivers are alive, so that serializing later (after an undo, a delete...) gives the same text.
        /// <summary>The IDs the receivers had when the command was made (the IDs in <see cref="entityXml"/>).</summary>
        private readonly List<ushort> receiverIds = new List<ushort>();
        /// <summary>MapEntity.Save of each receiver (the sub file format), same order as <see cref="receiverIds"/>.</summary>
        private readonly List<XElement> entityXml = new List<XElement>();
        private readonly List<PreviousInventoryRef> previousInventoryRefs = new List<PreviousInventoryRef>();
        /// <summary>False when an entity or inventory could not be written (the command then cannot be sent).</summary>
        private bool replicable = true;
        /// <summary>
        /// True for a command built from received XML that was not executed yet: it holds no entity, <see cref="Receivers"/> is empty.
        /// The first <see cref="Execute"/> does what the sender did (spawns the entities from the XML for an "add", removes them for a "delete").
        /// </summary>
        private bool pending;

        private readonly List<ushort> createdIds = new List<ushort>();

        /// <summary>
        /// The IDs of the entities that the last <see cref="Execute"/> or <see cref="UnExecute"/> created (nested commands included, in
        /// creation order). Peers that apply the same commands in the same order must get the same list: T62 compares them.
        /// </summary>
        public IReadOnlyList<ushort> CreatedIds => createdIds;

        private readonly record struct PreviousInventoryRef(int Slot, ushort ItemId, EditorRef Inventory);

        /// <summary>Command received from another editor: nothing exists yet, see <see cref="FromXml"/>.</summary>
        private AddOrDeleteCommand(bool wasDeleted)
        {
            WasDeleted = wasDeleted;
            Receivers = new List<MapEntity>();
            CloneList = new List<MapEntity>();
            pending = true;
        }

        /// <summary>
        /// Creates a command where all entities share the same state.
        /// </summary>
        /// <param name="receivers">Entities that were deleted or added</param>
        /// <param name="wasDeleted">Whether or not all entities are or are going to be deleted</param>
        /// <param name="handleInventoryBehavior">Ignore item inventories when set to false, workaround for pasting</param>
        public AddOrDeleteCommand(List<MapEntity> receivers, bool wasDeleted, bool handleInventoryBehavior = true)
        {
            Debug.Assert(receivers.Count > 0, "Command has 0 receivers");
            WasDeleted = wasDeleted;
            Receivers = new List<MapEntity>(receivers);

            try
            {
                foreach (MapEntity receiver in receivers)
                {
                    if (receiver is Item { ParentInventory: not null } it)
                    {
                        PreviousInventories.Add(new InventorySlotItem(it.ParentInventory.FindIndex(it), it), it.ParentInventory);
                        EditorRef? inventoryRef = EditorCommandSerializer.InventoryRef(it.ParentInventory);
                        if (inventoryRef.HasValue)
                        {
                            previousInventoryRefs.Add(new PreviousInventoryRef(it.ParentInventory.FindIndex(it), it.ID, inventoryRef.Value));
                        }
                        else
                        {
                            replicable = false;
                        }
                    }
                }

                CaptureEntityXml(receivers);

                List<MapEntity> clonedTargets = MapEntity.Clone(receivers);

                List<MapEntity> itemsToDelete = new List<MapEntity>();
                foreach (MapEntity receiver in Receivers)
                {
                    if (receiver is not Item it) { continue; }

                    foreach (var cb in it.GetComponents<CircuitBox>())
                    {
                        CircuitBoxData.Add(cb.Save(new XElement("root")));
                    }

                    foreach (ItemContainer component in it.GetComponents<ItemContainer>())
                    {
                        if (component.Inventory == null) { continue; }
                        itemsToDelete.AddRange(component.Inventory.AllItems.Where(static item => !item.Removed));
                    }
                }

                if (itemsToDelete.Any() && handleInventoryBehavior)
                {
                    ContainedItemsCommand.Add(new AddOrDeleteCommand(itemsToDelete, wasDeleted));
                    if (wasDeleted)
                    {
                        foreach (MapEntity item in itemsToDelete)
                        {
                            if (item != null && !item.Removed)
                            {
                                item.Remove();
                            }
                        }
                    }
                }

                foreach (MapEntity clone in clonedTargets)
                {
                    clone.ShallowRemove();
                    if (clone is Item it)
                    {
                        foreach (ItemContainer container in it.GetComponents<ItemContainer>())
                        {
                            container.Inventory?.DeleteAllItems();
                        }
                    }
                }

                CloneList = clonedTargets;
            }
            // This should never happen except if we decide to make a new type of MapEntity that isn't finished yet
            catch (Exception e)
            {
                Receivers = new List<MapEntity>();
                CloneList = new List<MapEntity>();
                replicable = false;
                DebugConsole.ThrowError("Could not store object", e);
            }
        }

        private void CaptureEntityXml(List<MapEntity> receivers)
        {
            foreach (MapEntity receiver in receivers)
            {
                XElement saved = null;
                try { saved = receiver.Save(new XElement("root")); }
                catch (Exception e) { DebugConsole.ThrowError($"Could not save {receiver} for replication", e); }
                if (saved == null)
                {
                    replicable = false;
                    continue;
                }
                receiverIds.Add(receiver.ID);
                // detach the copy from the temporary parent
                entityXml.Add(new XElement(saved));
            }
            if (receiverIds.Count != receivers.Count) { replicable = false; }
        }

        public override void Execute()
        {
            createdIds.Clear();
            if (pending)
            {
                ApplyReceived();
                return;
            }
            Process(true, createdIds);
        }

        public override void UnExecute()
        {
            createdIds.Clear();
            if (pending)
            {
                DebugConsole.ThrowError("Tried to undo a command received from another editor before it was applied.");
                return;
            }
            Process(false, createdIds);
        }

        private void Process(bool redo, List<ushort> created)
        {
            var items = DeleteUndelete(redo, created);
            foreach (var cmd in ContainedItemsCommand)
            {
                cmd.Process(redo, created);
            }
            ApplyCircuitBoxDataIfAny(items);
        }

        /// <summary>
        /// We need to manually copy over the circuit box data because of how the undo handles inventory items.
        /// The undo system recursively deletes inventory items and creates a separate command for each one.
        /// This causes the circuit box to lose its internal inventory when it's cloned and then restored and make it
        /// unable to load the state from XML.
        ///
        /// The workaround to this is to ignore the XML that is being loaded when the item is created and instead
        /// save the XML into the command and then load it back after the undo system has restored the items which
        /// is what this function does.
        /// </summary>
        private void ApplyCircuitBoxDataIfAny(ImmutableArray<Item> items)
        {
            int cbIndex = 0;
            foreach (var newItem in items)
            {
                foreach (ItemComponent component in newItem.Components)
                {
                    if (component is not CircuitBox cb) { continue; }

                    if (cbIndex < 0 || cbIndex >= CircuitBoxData.Count)
                    {
                        DebugConsole.ThrowError("Unable to restore wiring in circuit box, index out of range.");
                        continue;
                    }

                    var cbData = CircuitBoxData[cbIndex];
                    cbIndex++;

                    cb.LoadFromXML(new ContentXElement(null, cbData));
                }
            }
        }

        public override void Cleanup()
        {
            foreach (MapEntity entity in CloneList)
            {
                if (!entity.Removed)
                {
                    entity.Remove();
                }
            }

            CloneList?.Clear();
            Receivers.Clear();
            PreviousInventories?.Clear();
            ContainedItemsCommand?.ForEach(static cmd => cmd.Cleanup());
            CircuitBoxData.Clear();
            receiverIds.Clear();
            entityXml.Clear();
            previousInventoryRefs.Clear();
        }

        private ImmutableArray<Item> DeleteUndelete(bool redo, List<ushort> created)
        {
            bool wasDeleted = WasDeleted;

            // We are redoing instead of undoing, flip the behavior
            if (redo) { wasDeleted = !wasDeleted; }

            // collect newly created items so we can update their circuit boxes if any
            var builder = ImmutableArray.CreateBuilder<Item>();

            if (wasDeleted)
            {
                Debug.Assert(Receivers.All(static entity => entity.GetReplacementOrThis().Removed), "Tried to redo a deletion but some items were not deleted");

                List<MapEntity> clones = MapEntity.Clone(CloneList);
                // MODIFIED (two worlds, T61c): the new IDs come from Entity.FindFreeId in creation order, so the same commands applied in the
                // same order give the same IDs in every editor; the caller compares them (CreatedIds).
                created?.AddRange(clones.Select(static clone => clone.ID));
                int length = Math.Min(Receivers.Count, clones.Count);
                for (int i = 0; i < length; i++)
                {
                    MapEntity clone = clones[i],
                              receiver = Receivers[i];

                    if (receiver.GetReplacementOrThis() is Item item && clone is Item cloneItem)
                    {
                        builder.Add(cloneItem);
                        foreach (ItemComponent ic in item.Components)
                        {
                            int index = item.GetComponentIndex(ic);
                            ItemComponent component = cloneItem.Components.ElementAtOrDefault(index);
                            switch (component)
                            {
                                case null:
                                    continue;
                                case ItemContainer { Inventory: not null } newContainer when ic is ItemContainer { Inventory: not null } itemContainer:
                                    itemContainer.Inventory.GetReplacementOrThis().ReplacedBy = newContainer.Inventory;
                                    goto default;
                                default:
                                    ic.GetReplacementOrThis().ReplacedBy = component;
                                    break;
                            }
                        }
                    }

                    receiver.GetReplacementOrThis().ReplacedBy = clone;
                }

                for (int i = 0; i < length; i++)
                {
                    MapEntity clone = clones[i],
                              receiver = Receivers[i];

                    if (clone is Item it)
                    {
                        foreach (var (slotRef, inventory) in PreviousInventories)
                        {
                            if (slotRef.Item == receiver)
                            {
                                inventory.GetReplacementOrThis().TryPutItem(it, slotRef.Slot, false, false, null, createNetworkEvent: false);
                            }
                        }
                    }
                }

                foreach (MapEntity clone in clones)
                {
                    clone.Submarine = Submarine.MainSub;
                }

                return builder.ToImmutable();
            }
            else
            {
                foreach (MapEntity t in Receivers)
                {
                    MapEntity receiver = t.GetReplacementOrThis();
                    if (!receiver.Removed)
                    {
                        receiver.Remove();
                    }
                }

                return builder.ToImmutable();
            }
        }

        public void MergeInto(AddOrDeleteCommand master)
        {
            master.Receivers.AddRange(Receivers);
            master.CloneList.AddRange(CloneList);
            master.ContainedItemsCommand.AddRange(ContainedItemsCommand);
            foreach (var (slot, item) in PreviousInventories)
            {
                master.PreviousInventories.Add(slot, item);
            }
            // MODIFIED (two worlds, T61c): the replication data follows the receivers
            master.receiverIds.AddRange(receiverIds);
            master.entityXml.AddRange(entityXml);
            master.previousInventoryRefs.AddRange(previousInventoryRefs);
            master.replicable &= replicable;
        }

        public override LocalizedString GetDescription()
        {
            int count = pending ? receiverIds.Count : Receivers.Count;
            string firstName = pending
                ? entityXml.FirstOrDefault()?.GetAttributeString("name", null) ?? "null"
                : Receivers.FirstOrDefault()?.Name ?? "null";
            if (WasDeleted)
            {
                return count > 1
                    ? TextManager.GetWithVariable("Undo.RemovedItemsMultiple", "[count]", count.ToString())
                    : TextManager.GetWithVariable("Undo.RemovedItem", "[item]", firstName);
            }

            return count > 1
                ? TextManager.GetWithVariable("Undo.AddedItemsMultiple", "[count]", count.ToString())
                : TextManager.GetWithVariable("Undo.AddedItem", "[item]", firstName);
        }

        // ---- Replication (T61c) --------------------------------------------------------------------------------------------------

        /// <summary>
        /// The command as XML: the entity IDs, the full XML of the entities (the sub file format, wiring included), the inventory each
        /// entity came from, the circuit box snapshots and the nested commands for the contents of containers.
        /// </summary>
        public XElement Serialize()
        {
            if (!replicable) { throw new NotSupportedException("An entity or inventory of this command has no editor reference or could not be saved."); }
            var element = new XElement(EditorCommandSerializer.AddOrDeleteElement,
                new XAttribute("deleted", WasDeleted),
                EditorCommandSerializer.RefsAttribute("receivers", receiverIds.Select(static id => new EditorRef(id))));

            var entities = new XElement("entities");
            entityXml.ForEach(xml => entities.Add(new XElement(xml)));
            element.Add(entities);

            if (previousInventoryRefs.Count > 0)
            {
                var inventories = new XElement("inventories");
                foreach (var r in previousInventoryRefs)
                {
                    inventories.Add(new XElement("slot",
                        new XAttribute("index", r.Slot.ToString(CultureInfo.InvariantCulture)),
                        new XAttribute("item", r.ItemId.ToString(CultureInfo.InvariantCulture)),
                        new XAttribute("inventory", r.Inventory.ToString())));
                }
                element.Add(inventories);
            }

            if (CircuitBoxData.Count > 0)
            {
                var boxes = new XElement("circuitboxes");
                CircuitBoxData.ForEach(data => boxes.Add(new XElement(data)));
                element.Add(boxes);
            }

            if (ContainedItemsCommand.Count > 0)
            {
                var contained = new XElement("contained");
                ContainedItemsCommand.ForEach(cmd => contained.Add(cmd.Serialize()));
                element.Add(contained);
            }
            return element;
        }

        /// <summary>
        /// Builds a command from received XML without touching the world. Null when the XML is malformed. The entities are looked
        /// up (delete) or created (add) by the first <see cref="Execute"/>, see <see cref="CanExecute"/>.
        /// </summary>
        public static AddOrDeleteCommand FromXml(XElement element)
        {
            if (element.Name.LocalName != EditorCommandSerializer.AddOrDeleteElement) { return null; }
            if (!bool.TryParse(element.Attribute("deleted")?.Value, out bool deleted)) { return null; }

            List<EditorRef> refs = EditorCommandSerializer.ReadRefs(element, "receivers");
            if (refs == null || refs.Count == 0 || refs.Any(static r => r.ComponentIndex >= 0)) { return null; }

            List<XElement> entities = element.Element("entities")?.Elements().ToList();
            if (entities == null || entities.Count != refs.Count) { return null; }
            for (int i = 0; i < refs.Count; i++)
            {
                if (!ushort.TryParse(entities[i].Attribute("ID")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id) ||
                    id != refs[i].EntityId)
                {
                    return null;
                }
            }

            var command = new AddOrDeleteCommand(deleted);
            command.receiverIds.AddRange(refs.Select(static r => r.EntityId));
            command.entityXml.AddRange(entities.Select(static xml => new XElement(xml)));

            if (element.Element("inventories") is XElement inventories)
            {
                foreach (XElement slot in inventories.Elements())
                {
                    if (!int.TryParse(slot.Attribute("index")?.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int index) ||
                        !ushort.TryParse(slot.Attribute("item")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out ushort itemId) ||
                        !EditorRef.TryParse(slot.Attribute("inventory")?.Value, out EditorRef inventory) ||
                        !command.receiverIds.Contains(itemId))
                    {
                        return null;
                    }
                    command.previousInventoryRefs.Add(new PreviousInventoryRef(index, itemId, inventory));
                }
            }

            if (element.Element("circuitboxes") is XElement boxes)
            {
                command.CircuitBoxData.AddRange(boxes.Elements().Select(static xml => new XElement(xml)));
            }

            if (element.Element("contained") is XElement contained)
            {
                foreach (XElement nestedElement in contained.Elements())
                {
                    AddOrDeleteCommand nested = FromXml(nestedElement);
                    if (nested == null || nested.WasDeleted != deleted) { return null; }
                    command.ContainedItemsCommand.Add(nested);
                }
            }
            return command;
        }

        /// <summary>This command and the nested ones, outer first.</summary>
        private IEnumerable<AddOrDeleteCommand> Tree()
        {
            yield return this;
            foreach (var nested in ContainedItemsCommand)
            {
                foreach (var cmd in nested.Tree()) { yield return cmd; }
            }
        }

        /// <summary>
        /// For a command received from another editor: whether the first <see cref="Execute"/> can work in this world. A "delete" needs
        /// its entities to exist, an "add" needs its IDs to be free. When false, the editors have diverged (T62 asks for a snapshot).
        /// Always true for a command that was made here.
        /// </summary>
        public bool CanExecute(IEditorEntityResolver resolver)
        {
            if (!pending) { return true; }
            foreach (var cmd in Tree())
            {
                foreach (ushort id in cmd.receiverIds)
                {
                    bool exists = resolver.FindEntity(id) is MapEntity;
                    if (WasDeleted != exists) { return false; }
                }
            }
            return true;
        }

        /// <summary>
        /// The first execution of a received command: does what the sender did when the command was made.
        /// "Delete": finds the entities, takes the clone snapshot that undo needs (before anything is removed, as the constructor does)
        /// and removes them. "Add": loads the entities from the XML with exactly the IDs written in it (all the entities of the tree
        /// in one batch, like a sub file, so containers find their contents and wires their connections), then takes the snapshot.
        /// </summary>
        private void ApplyReceived()
        {
            var tree = Tree().ToList();
            try
            {
                if (WasDeleted)
                {
                    foreach (var cmd in tree)
                    {
                        if (!cmd.ResolveReceivers()) { return; }
                    }
                }
                else
                {
                    var parent = new XElement("Entities");
                    foreach (var cmd in tree)
                    {
                        foreach (ushort id in cmd.receiverIds)
                        {
                            if (Entity.FindEntityByID(id) != null)
                            {
                                DebugConsole.ThrowError($"Cannot add the entities of a command received from another editor: the ID {id} is taken by {Entity.FindEntityByID(id)}.");
                                return;
                            }
                        }
                        cmd.entityXml.ForEach(xml => parent.Add(new XElement(xml)));
                    }

                    List<MapEntity> loaded = MapEntity.LoadAll(Submarine.MainSub, parent, "shipyard command", new IdRemap(null, 0), allowEntityReplacement: false);
                    // the sub file stores positions relative to the hidden sub position, and Submarine.Load moves the entities back before MapLoaded
                    foreach (MapEntity loadedEntity in loaded) { loadedEntity.Move(Submarine.MainSub.HiddenSubPosition, ignoreContacts: true); }
                    MapEntity.MapLoaded(loaded, true);
                    foreach (var cmd in tree)
                    {
                        if (!cmd.ResolveReceivers()) { return; }
                    }
                }

                foreach (var cmd in tree)
                {
                    if (!cmd.ResolvePreviousInventories()) { return; }
                }
                foreach (var cmd in tree)
                {
                    cmd.TakeSnapshot();
                }
            }
            finally
            {
                foreach (var cmd in tree) { cmd.pending = false; }
            }

            if (WasDeleted)
            {
                Process(true, createdIds);
            }
        }

        private bool ResolveReceivers()
        {
            foreach (ushort id in receiverIds)
            {
                if (Entity.FindEntityByID(id) is not MapEntity entity)
                {
                    DebugConsole.ThrowError($"A command received from another editor refers to the entity {id}, which does not exist here.");
                    return false;
                }
                Receivers.Add(entity);
            }
            return true;
        }

        private bool ResolvePreviousInventories()
        {
            var resolver = new CurrentWorldEntityResolver();
            foreach (var r in previousInventoryRefs)
            {
                int index = receiverIds.IndexOf(r.ItemId);
                Inventory inventory = EditorCommandSerializer.ResolveInventory(r.Inventory, resolver);
                if (index < 0 || index >= Receivers.Count || Receivers[index] is not Item item || inventory == null)
                {
                    DebugConsole.ThrowError($"A command received from another editor refers to the inventory {r.Inventory}, which does not exist here.");
                    return false;
                }
                PreviousInventories.Add(new InventorySlotItem(r.Slot, item), inventory);
            }
            return true;
        }

        /// <summary>The off-world copies that undo and redo clone from (what the constructor does to the receivers).</summary>
        private void TakeSnapshot()
        {
            List<MapEntity> clones = MapEntity.Clone(Receivers);
            foreach (MapEntity clone in clones)
            {
                clone.ShallowRemove();
                if (clone is Item it)
                {
                    foreach (ItemContainer container in it.GetComponents<ItemContainer>())
                    {
                        container.Inventory?.DeleteAllItems();
                    }
                }
            }
            CloneList.AddRange(clones);
        }
    }
}
