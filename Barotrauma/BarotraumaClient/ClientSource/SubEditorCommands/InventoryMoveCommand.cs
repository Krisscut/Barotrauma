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
    /// A command that moves items around in inventories
    /// </summary>
    /// <see cref="oldInventory"/>
    /// <see cref="MapEntity"/>
    internal class InventoryMoveCommand : Command, IReplicableCommand
    {
        private readonly Inventory oldInventory;
        private readonly Inventory newInventory;
        private readonly int oldSlot;
        private readonly int newSlot;
        private readonly Item targetItem;

        public InventoryMoveCommand(Inventory oldInventory, Inventory newInventory, Item item, int oldSlot, int newSlot)
        {
            this.newInventory = newInventory;
            this.oldInventory = oldInventory;
            this.oldSlot = oldSlot;
            this.newSlot = newSlot;
            targetItem = item;
        }

        public override void Execute()
        {
            if (targetItem.GetReplacementOrThis() is Item item)
            {
                newInventory?.GetReplacementOrThis().TryPutItem(item, newSlot, true, false, null, createNetworkEvent: false);
            }
        }

        public override void UnExecute()
        {
            if (targetItem.GetReplacementOrThis() is Item item)
            {
                oldInventory?.GetReplacementOrThis().TryPutItem(item, oldSlot, true, false, null, createNetworkEvent: false);
            }
        }

        public override void Cleanup() { }

        public override LocalizedString GetDescription()
        {
            return TextManager.GetWithVariable("Undo.MovedItem", "[item]", targetItem.Name);
        }

        // MODIFIED (two worlds, T61c): replication. Either inventory can be null (the item came from or went to the floor):
        // the attribute is then left out.
        public XElement Serialize()
        {
            var element = new XElement(EditorCommandSerializer.InventoryMoveElement,
                new XAttribute("item", new EditorRef(targetItem.GetReplacementOrThis().ID).ToString()),
                new XAttribute("oldslot", oldSlot.ToString(CultureInfo.InvariantCulture)),
                new XAttribute("newslot", newSlot.ToString(CultureInfo.InvariantCulture)));
            AddInventory(element, "old", oldInventory);
            AddInventory(element, "new", newInventory);
            return element;
        }

        private static void AddInventory(XElement element, string name, Inventory inventory)
        {
            if (inventory == null) { return; }
            EditorRef r = EditorCommandSerializer.InventoryRef(inventory)
                ?? throw new NotSupportedException("The inventory has no editor reference.");
            element.Add(new XAttribute(name, r.ToString()));
        }

        public static InventoryMoveCommand FromXml(XElement element, IEditorEntityResolver resolver)
        {
            if (!int.TryParse(element.Attribute("oldslot")?.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int oldSlot) ||
                !int.TryParse(element.Attribute("newslot")?.Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int newSlot) ||
                !EditorRef.TryParse(element.Attribute("item")?.Value, out EditorRef itemRef) ||
                itemRef.ComponentIndex >= 0 ||
                itemRef.ResolveEntity(resolver) is not Item item)
            {
                return null;
            }
            if (!TryReadInventory(element, "old", resolver, out Inventory oldInventory) ||
                !TryReadInventory(element, "new", resolver, out Inventory newInventory))
            {
                return null;
            }
            return new InventoryMoveCommand(oldInventory, newInventory, item, oldSlot, newSlot);
        }

        /// <summary>A missing attribute is a null inventory; one that does not resolve fails.</summary>
        private static bool TryReadInventory(XElement element, string name, IEditorEntityResolver resolver, out Inventory inventory)
        {
            inventory = null;
            string text = element.Attribute(name)?.Value;
            if (text == null) { return true; }
            if (!EditorRef.TryParse(text, out EditorRef r)) { return false; }
            inventory = EditorCommandSerializer.ResolveInventory(r, resolver);
            return inventory != null;
        }
    }
}
