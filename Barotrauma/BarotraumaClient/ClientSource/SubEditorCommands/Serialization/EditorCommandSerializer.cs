// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Barotrauma.Items.Components;

namespace Barotrauma
{
    /// <summary>
    /// A sub editor command that can be sent to the other editors of the same plan (wave 6). The server numbers and relays the
    /// XML without applying it; every client deserializes it in its own shipyard world and executes it, in the order received
    /// (T62). The XML must hold everything <see cref="Command.Execute"/> and <see cref="Command.UnExecute"/> need, with entities
    /// written as <see cref="EditorRef"/>.
    /// </summary>
    internal interface IReplicableCommand
    {
        /// <summary>The command as XML. The element name is one of the <see cref="EditorCommandSerializer"/> element names.</summary>
        XElement Serialize();
    }

    /// <summary>Finds the entities named in a received command, in the shipyard world it is applied to.</summary>
    internal interface IEditorEntityResolver
    {
        Entity? FindEntity(ushort id);
    }

    /// <summary>Resolves IDs in the current world (<see cref="Entity.FindEntityByID"/>): the editor's world while it is shown.</summary>
    internal sealed class CurrentWorldEntityResolver : IEditorEntityResolver
    {
        public Entity? FindEntity(ushort id) => Entity.FindEntityByID(id);
    }

    /// <summary>
    /// The network name of an entity or of one of an item's components: entity ID, plus the index of the component in
    /// <see cref="Item.Components"/> (-1 for the entity itself). Written as "12" or "12:3".
    /// </summary>
    internal readonly record struct EditorRef(ushort EntityId, int ComponentIndex = -1)
    {
        public static EditorRef Of(Entity entity) => new EditorRef(entity.ID);

        /// <summary>An entity (item, structure, hull, gap, waypoint...) or an item component.</summary>
        public static EditorRef Of(ISerializableEntity target) => target switch
        {
            ItemComponent component => new EditorRef(component.Item.ID, component.Item.Components.IndexOf(component)),
            Entity entity => new EditorRef(entity.ID),
            _ => throw new ArgumentException($"{target.GetType().Name} has no editor reference.", nameof(target))
        };

        public override string ToString() =>
            ComponentIndex < 0
                ? EntityId.ToString(CultureInfo.InvariantCulture)
                : $"{EntityId.ToString(CultureInfo.InvariantCulture)}:{ComponentIndex.ToString(CultureInfo.InvariantCulture)}";

        public static bool TryParse(string? text, out EditorRef result)
        {
            result = default;
            if (string.IsNullOrWhiteSpace(text)) { return false; }
            string[] parts = text.Split(':');
            if (parts.Length > 2) { return false; }
            if (!ushort.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out ushort id)) { return false; }
            int componentIndex = -1;
            if (parts.Length == 2 && !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out componentIndex)) { return false; }
            result = new EditorRef(id, componentIndex);
            return true;
        }

        public Entity? ResolveEntity(IEditorEntityResolver resolver) => resolver.FindEntity(EntityId);

        /// <summary>The entity, or its component when <see cref="ComponentIndex"/> is set. Null when it does not exist there.</summary>
        public ISerializableEntity? Resolve(IEditorEntityResolver resolver)
        {
            Entity? entity = resolver.FindEntity(EntityId);
            if (ComponentIndex < 0) { return entity as ISerializableEntity; }
            if (entity is not Item item || ComponentIndex >= item.Components.Count) { return null; }
            return item.Components[ComponentIndex];
        }
    }

    /// <summary>
    /// Turns the XML of a replicable command back into a command (wave 6, T61). Deserializing must not change the world: it only
    /// finds the entities and builds the command; the caller executes it. Returns null when the element is unknown or an entity
    /// cannot be found (the plans have diverged: T62 then asks for a full snapshot).
    /// Each command family has its own file (EditorCommandSerializer.*.cs), owned by one task: T61a transforms, T61b properties,
    /// T61c add/delete and inventories.
    /// </summary>
    internal static partial class EditorCommandSerializer
    {
        public const string TransformElement = "transform";
        public const string TransformToolElement = "transformtool";
        public const string PropertyElement = "property";
        public const string AddOrDeleteElement = "addordelete";
        public const string InventoryPlaceElement = "inventoryplace";
        public const string InventoryMoveElement = "inventorymove";

        public static Command? Deserialize(XElement element, IEditorEntityResolver resolver)
        {
            return element.Name.LocalName switch
            {
                TransformElement => DeserializeTransform(element, resolver),
                TransformToolElement => DeserializeTransformTool(element, resolver),
                PropertyElement => DeserializeProperty(element, resolver),
                AddOrDeleteElement => DeserializeAddOrDelete(element, resolver),
                InventoryPlaceElement => DeserializeInventoryPlace(element, resolver),
                InventoryMoveElement => DeserializeInventoryMove(element, resolver),
                _ => null
            };
        }

        private static partial Command? DeserializeTransform(XElement element, IEditorEntityResolver resolver);
        private static partial Command? DeserializeTransformTool(XElement element, IEditorEntityResolver resolver);
        private static partial Command? DeserializeProperty(XElement element, IEditorEntityResolver resolver);
        private static partial Command? DeserializeAddOrDelete(XElement element, IEditorEntityResolver resolver);
        private static partial Command? DeserializeInventoryPlace(XElement element, IEditorEntityResolver resolver);
        private static partial Command? DeserializeInventoryMove(XElement element, IEditorEntityResolver resolver);

        /// <summary>Writes references as one attribute, "12 15:2 40".</summary>
        public static XAttribute RefsAttribute(string name, IEnumerable<EditorRef> refs) =>
            new XAttribute(name, string.Join(" ", refs.Select(r => r.ToString())));

        /// <summary>Reads an attribute written by <see cref="RefsAttribute"/>. Null when it is missing or malformed.</summary>
        public static List<EditorRef>? ReadRefs(XElement element, string name)
        {
            string? text = element.Attribute(name)?.Value;
            if (text == null) { return null; }
            var refs = new List<EditorRef>();
            foreach (string part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!EditorRef.TryParse(part, out EditorRef r)) { return null; }
                refs.Add(r);
            }
            return refs;
        }

        /// <summary>
        /// Dev check without a network (console "shipyard roundtrip"): serializes the command, deserializes it in the current world,
        /// serializes the result again and compares the two XML texts. Executes nothing.
        /// </summary>
        public static RoundTripResult RoundTrip(Command command, IEditorEntityResolver resolver)
        {
            string name = command.GetType().Name;
            if (command is not IReplicableCommand replicable) { return new RoundTripResult(RoundTripState.NotReplicable, name); }
            string first;
            try { first = replicable.Serialize().ToString(SaveOptions.DisableFormatting); }
            catch (Exception e) { return new RoundTripResult(RoundTripState.Failed, $"{name}: Serialize threw {e.GetType().Name}: {e.Message}"); }
            Command? copy;
            try { copy = Deserialize(XElement.Parse(first), resolver); }
            catch (Exception e) { return new RoundTripResult(RoundTripState.Failed, $"{name}: Deserialize threw {e.GetType().Name}: {e.Message}"); }
            if (copy is not IReplicableCommand copyReplicable) { return new RoundTripResult(RoundTripState.Failed, $"{name}: deserialized to {copy?.GetType().Name ?? "null"}"); }
            string second = copyReplicable.Serialize().ToString(SaveOptions.DisableFormatting);
            return first == second
                ? new RoundTripResult(RoundTripState.Ok, name)
                : new RoundTripResult(RoundTripState.Failed, $"{name}: the XML differs after a round trip:\n  {first}\n  {second}");
        }

        /// <summary>Round trip of every command in the editor's undo list, as console lines.</summary>
        public static IEnumerable<string> RoundTripAll(IReadOnlyList<Command> commands)
        {
            var resolver = new CurrentWorldEntityResolver();
            var results = commands.Select(c => RoundTrip(c, resolver)).ToList();
            yield return $"Shipyard round trip: {commands.Count} commands, {results.Count(r => r.State == RoundTripState.Ok)} ok, " +
                         $"{results.Count(r => r.State == RoundTripState.Failed)} failed, {results.Count(r => r.State == RoundTripState.NotReplicable)} not replicable yet.";
            foreach (var group in results.Where(r => r.State == RoundTripState.NotReplicable).GroupBy(r => r.Detail))
            {
                yield return $"  not replicable yet: {group.Key} x{group.Count()}";
            }
            foreach (var failed in results.Where(r => r.State == RoundTripState.Failed))
            {
                yield return $"  FAILED {failed.Detail}";
            }
        }
    }

    internal enum RoundTripState { Ok, Failed, NotReplicable }

    internal readonly record struct RoundTripResult(RoundTripState State, string Detail);
}
