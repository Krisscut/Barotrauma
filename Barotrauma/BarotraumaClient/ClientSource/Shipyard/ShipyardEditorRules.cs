#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Items.Components;
using Barotrauma.Shipyard;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma
{
    /// <summary>
    /// The shipyard balance rules inside the submarine editor (T75, see docs/two-worlds/design/balance-rules.md): the shipyard builds
    /// the backbone of the submarine, never its supplies. This layer is for comfort only; validation and apply run
    /// <see cref="ShipyardRules"/> again. Every method does nothing (or allows everything) unless a shipyard session is open and the
    /// current world is its editor world, so the main-menu editor keeps every vanilla feature.
    /// </summary>
    internal static class ShipyardEditorRules
    {
        /// <summary>The open shipyard session, if the current world is its editor world; null otherwise.</summary>
        private static ShipyardSession? EditorSession =>
            ShipyardSession.Active is { } session && WorldContext.Current == session.EditorContext ? session : null;

        private static void ShowContentsRefused()
        {
            GUI.AddMessage("Contents are made or bought by the crew.", GUIStyle.Red);
        }

        /// <summary>
        /// Same component names as <see cref="ShipyardRules"/>' pick-up components: <c>Pickable</c> and the classes derived from it,
        /// except <c>Door</c>.
        /// </summary>
        private static bool IsPickableComponent(string elementName)
        {
            switch (elementName.ToLowerInvariant())
            {
                case "pickable":
                case "holdable":
                case "wearable":
                case "idcard":
                case "throwable":
                case "meleeweapon":
                case "rangedweapon":
                case "repairtool":
                case "sprayer":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// True if a new item of this prefab, placed in the world, would always be <see cref="ShipyardIssueCode.LooseItemAdded"/>:
        /// it has a pick-up component and none of them can be attached to a wall. Wires are part of the backbone.
        /// </summary>
        public static bool IsLoosePrefab(ItemPrefab prefab)
        {
            var components = prefab.ConfigElement?.Elements().ToList();
            if (components == null) { return false; }
            if (components.Any(c => c.Name.LocalName.Equals("Wire", StringComparison.OrdinalIgnoreCase))) { return false; }
            var pickable = components.Where(c => IsPickableComponent(c.Name.LocalName)).ToList();
            if (pickable.Count == 0) { return false; }
            return !pickable.Any(c => c.GetAttributeBool("attachable", false));
        }

        /// <summary>
        /// Entity list while a shipyard session is open: what the shipyard settings show (by default, everything but item prefabs
        /// that could only be placed as loose items; see <see cref="ShipyardSettingsMenu"/>).
        /// </summary>
        public static bool ShowInEntityList(MapEntityPrefab? prefab)
        {
            if (EditorSession == null || prefab == null) { return true; }
            return ShipyardSettings.IsShown(ShipyardSettingsMenu.Decide(prefab));
        }

        /// <summary>
        /// Right-click with the mouse on an entry of the entity list, during a session: opens the shipyard settings options for that
        /// prefab instead of the editor's menu (which acts on the highlighted entities) and returns true. False otherwise.
        /// </summary>
        public static bool TryOpenEntityListMenu()
        {
            if (EditorSession == null) { return false; }
            for (GUIComponent? component = GUI.MouseOn; component != null; component = component.Parent)
            {
                if (component.UserData is MapEntityPrefab prefab)
                {
                    GUIContextMenu.CreateContextMenu(ShipyardSettingsMenu.OptionsFor(new[] { prefab }));
                    return true;
                }
            }
            return false;
        }

        /// <summary>The editor's right-click menu on placed entities, with the shipyard settings options added during a session.</summary>
        public static ContextMenuOption[] WithSettingsOptions(IEnumerable<MapEntity> targets, params ContextMenuOption[] options)
        {
            if (EditorSession == null) { return options; }
            return options
                .Append(new ContextMenuOption(string.Empty, isEnabled: false, onSelected: () => { }))
                .Concat(ShipyardSettingsMenu.OptionsFor(targets.Select(t => t.Prefab)))
                .ToArray();
        }

        /// <summary>
        /// True if the item was in the editor when the session opened (or is what undo/redo turned such an item into).
        /// Without a session, every item counts as existing.
        /// </summary>
        public static bool IsExisting(Item item)
        {
            var session = EditorSession;
            if (session == null) { return true; }
            var initialItems = session.InitialEditorItems;
            if (initialItems.Contains(item)) { return true; }
            return initialItems.Any(initial => initial.ReplacedBy != null && initial.GetReplacementOrThis() == item);
        }

        /// <summary>
        /// Depositing a prefab dragged from the entity list into the slots of an opened container: refused while a session is open
        /// (returns true), with a message when the player clicks on a slot.
        /// </summary>
        public static bool RefuseNewItemsInSlots(Inventory inventory)
        {
            if (EditorSession == null) { return false; }
            if (PlayerInput.PrimaryMouseButtonClicked() &&
                inventory.visualSlots != null && inventory.visualSlots.Any(slot => slot != null && Inventory.IsMouseOnSlot(slot)))
            {
                ShowContentsRefused();
            }
            return true;
        }

        /// <summary>Placing a new item with shift held over a container (it is put inside): refused while a session is open.</summary>
        public static bool RefuseNewItemInContainer(Item? container)
        {
            if (EditorSession == null || container == null) { return false; }
            ShowContentsRefused();
            return true;
        }

        /// <summary>Moving an item into a container (shift-drag in the world, drag and drop in an inventory): refused for new items.</summary>
        public static bool RefuseMoveIntoContainer(IEnumerable<Item> items, Inventory? targetInventory)
        {
            if (EditorSession == null || targetInventory is not ItemInventory) { return false; }
            if (items.All(IsExisting)) { return false; }
            ShowContentsRefused();
            return true;
        }

        /// <summary>
        /// Called after the editor cloned entities (copy, paste, ctrl-drag duplicate). While a session is open, the clones lose their
        /// contents (removed from the world) and the property values the originals' upgrades changed are set back to their value
        /// without the upgrade (<see cref="MapEntity.Clone"/> never copies the upgrades themselves, but copies the upgraded values).
        /// </summary>
        public static void OnCloned(IList<MapEntity> originals, IList<MapEntity> clones)
        {
            if (EditorSession == null) { return; }
            for (int i = 0; i < clones.Count; i++)
            {
                if (clones[i] is not Item clone || clone.Removed) { continue; }
                // a circuit box keeps its components: they are its circuit, removing them would break its saved links
                // (ShipyardRules reports them as ContentAdded, see the T75 report)
                if (clone.GetComponent<CircuitBox>() != null) { continue; }
                foreach (ItemContainer container in clone.GetComponents<ItemContainer>())
                {
                    container.Inventory?.DeleteAllItems();
                }
            }
            for (int i = 0; i < clones.Count && i < originals.Count; i++)
            {
                ResetUpgradedValues(originals[i], clones[i]);
            }
        }

        private static void ResetUpgradedValues(MapEntity original, MapEntity clone)
        {
            if (original == null || clone == null || clone.Removed) { return; }
            foreach (Upgrade upgrade in original.GetUpgrades())
            {
                foreach (var (target, references) in upgrade.TargetComponents)
                {
                    ISerializableEntity? cloneTarget = null;
                    if (ReferenceEquals(target, original))
                    {
                        cloneTarget = clone as ISerializableEntity;
                    }
                    else if (target is ItemComponent component && original is Item originalItem && clone is Item cloneItem)
                    {
                        int index = originalItem.GetComponentIndex(component);
                        if (index >= 0 && index < cloneItem.Components.Count) { cloneTarget = cloneItem.Components[index]; }
                    }
                    if (cloneTarget == null) { continue; }
                    foreach (PropertyReference reference in references)
                    {
                        if (reference.OriginalValue == null) { continue; }
                        if (!cloneTarget.SerializableProperties.TryGetValue(reference.Name, out SerializableProperty? property) || property == null) { continue; }
                        try
                        {
                            object current = property.GetValue(cloneTarget);
                            object value = current == null ? reference.OriginalValue : Convert.ChangeType(reference.OriginalValue, current.GetType(), NumberFormatInfo.InvariantInfo);
                            property.SetValue(cloneTarget, value);
                        }
                        catch (Exception e)
                        {
                            DebugConsole.AddWarning($"Shipyard: could not reset the upgraded property \"{reference.Name}\" of a copy of {original.Name}: {e.Message}");
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Runs the balance checks on <paramref name="design"/> (as the editor saves it) against the design the editor had when the
        /// session opened, and shows the issues in a message box. Does not block anything. Returns the number of issues.
        /// </summary>
        public static int ShowIssues(XElement? design, string when)
        {
            var session = EditorSession;
            if (session == null || design == null) { return 0; }
            IReadOnlyList<ShipyardIssue> issues;
            try
            {
                issues = ShipyardRules.Check(design, session.InitialEditorDesign);
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError("Shipyard: the balance check failed.", e);
                return 0;
            }
            if (issues.Count == 0) { return 0; }
            const int MaxShown = 12;
            var lines = issues.Take(MaxShown).Select(i => "- " + i.Detail).ToList();
            if (issues.Count > MaxShown) { lines.Add($"... and {issues.Count - MaxShown} more (see the console)."); }
            foreach (var issue in issues)
            {
                DebugConsole.NewMessage($"Shipyard rule {issue.Code}: {issue.Detail}", Color.Orange);
            }
            new GUIMessageBox($"Shipyard rules ({issues.Count})",
                $"{when}, the design breaks the shipyard rules. The plan will not be accepted as it is:\n\n" + string.Join("\n", lines),
                relativeSize: new Vector2(0.4f, 0.5f));
            return issues.Count;
        }
    }
}
