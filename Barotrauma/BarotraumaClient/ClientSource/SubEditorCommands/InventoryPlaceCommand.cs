// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
// Moved from SubEditorCommands.cs (T60); made replicable between editors (T61c).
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
    /// A command that places or drops items out of inventories
    /// </summary>
    /// <see cref="Inventory"/>
    /// <see cref="MapEntity"/>
    internal class InventoryPlaceCommand : Command, IReplicableCommand
    {
        private readonly Inventory Inventory;
        private readonly List<InventorySlotItem> Receivers;
        private readonly bool wasDropped;

        public InventoryPlaceCommand(Inventory inventory, List<Item> items, bool dropped)
        {
            Inventory = inventory;
            Receivers = items.Select(item => new InventorySlotItem(inventory.FindIndex(item), item)).ToList();
            wasDropped = dropped;
        }

        /// <summary>Command received from another editor: the slots are the ones the sender used.</summary>
        public InventoryPlaceCommand(Inventory inventory, List<InventorySlotItem> receivers, bool dropped)
        {
            Inventory = inventory;
            Receivers = receivers;
            wasDropped = dropped;
        }

        public override void Execute() => ContainUncontain(false);
        public override void UnExecute() => ContainUncontain(true);

        public override void Cleanup()
        {
            Receivers.Clear();
        }

        private void ContainUncontain(bool drop)
        {
            // flip the behavior if the item was dropped instead of inserted
            if (wasDropped) { drop = !drop; }

            foreach (var (slot, receiver) in Receivers)
            {
                Item item = (Item) receiver.GetReplacementOrThis();

                if (drop)
                {
                    item.Drop(null, createNetworkEvent: false);
                }
                else
                {
                    Inventory.GetReplacementOrThis().TryPutItem(item, slot, false, false, null, createNetworkEvent: false);
                }
            }
        }

        public override LocalizedString GetDescription()
        {
            if (wasDropped)
            {
                return TextManager.GetWithVariable("Undo.DroppedItem", "[item]", Receivers.FirstOrDefault().Item.Name);
            }

            string container = "[ERROR]";

            if (Inventory.Owner is Item item)
            {
                container = item.Name;
            }

            return Receivers.Count > 1
                ? TextManager.GetWithVariables("Undo.ContainedItemsMultiple", ("[count]", Receivers.Count.ToString()), ("[container]", container))
                : TextManager.GetWithVariables("Undo.ContainedItem", ("[item]", Receivers.FirstOrDefault().Item.Name), ("[container]", container));
        }

        // MODIFIED (two worlds, T61c): replication. Items are written by their current ID (after undo/redo of an add or delete
        // an item may have replaced the one the command was made with), the inventory by its owner.
        public XElement Serialize()
        {
            EditorRef inventory = EditorCommandSerializer.InventoryRef(Inventory)
                ?? throw new NotSupportedException("The inventory has no editor reference.");
            var element = new XElement(EditorCommandSerializer.InventoryPlaceElement,
                new XAttribute("dropped", wasDropped),
                new XAttribute("inventory", inventory.ToString()));
            foreach (var (slot, item) in Receivers)
            {
                element.Add(new XElement("item",
                    new XAttribute("slot", slot.ToString(CultureInfo.InvariantCulture)),
                    new XAttribute("ref", new EditorRef(item.GetReplacementOrThis().ID).ToString())));
            }
            return element;
        }

        public static InventoryPlaceCommand FromXml(XElement element, IEditorEntityResolver resolver)
        {
            if (!bool.TryParse(element.Attribute("dropped")?.Value, out bool dropped)) { return null; }
            if (!EditorRef.TryParse(element.Attribute("inventory")?.Value, out EditorRef inventoryRef)) { return null; }
            Inventory inventory = EditorCommandSerializer.ResolveInventory(inventoryRef, resolver);
            if (inventory == null) { return null; }

            var receivers = new List<InventorySlotItem>();
            foreach (XElement itemElement in element.Elements("item"))
            {
                if (!int.TryParse(itemElement.Attribute("slot")?.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int slot) ||
                    !EditorRef.TryParse(itemElement.Attribute("ref")?.Value, out EditorRef itemRef) ||
                    itemRef.ComponentIndex >= 0 ||
                    itemRef.ResolveEntity(resolver) is not Item item)
                {
                    return null;
                }
                receivers.Add(new InventorySlotItem(slot, item));
            }
            return receivers.Count == 0 ? null : new InventoryPlaceCommand(inventory, receivers, dropped);
        }
    }
}
