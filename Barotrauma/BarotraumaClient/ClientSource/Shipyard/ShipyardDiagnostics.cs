#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;
using System.Linq;

namespace Barotrauma
{
    /// <summary>
    /// Console diagnostics for the in-round editor (console command "shipyard status"):
    /// which worlds exist, which one the selected screen works in, and what each world contains.
    /// </summary>
    internal static class ShipyardDiagnostics
    {
        public static List<string> GetStatusLines()
        {
            var lines = new List<string>();

            var session = ShipyardSession.Active;
            lines.Add($"Shipyard session open: {(session != null ? "yes" : "no")}");
            lines.Add($"Selected screen: {Screen.Selected?.GetType().Name ?? "none"}");

            var screenWorld = WorldContext.ForScreen(Screen.Selected);
            lines.Add($"World of the selected screen: \"{screenWorld.Name}\", kind {screenWorld.Kind}, "
                + $"IsBeingEdited {screenWorld.IsBeingEdited}, IsBeingPlayed {screenWorld.IsBeingPlayed}, IsInEditorScreen {screenWorld.IsInEditorScreen}");

            if (session != null)
            {
                lines.AddRange(DescribeWorld("Round world", session.GameContext));
                lines.AddRange(DescribeWorld("Editor world", session.EditorContext));
                if (session.TestContext is { } testWorld)
                {
                    lines.AddRange(DescribeWorld("Test world", testWorld));
                }
            }
            else
            {
                lines.AddRange(DescribeWorld("Default world", WorldContext.Default));
            }

            return lines;
        }

        /// <summary>
        /// Console "shipyard mouse": what takes the mouse at the cursor position (GUI.MouseOn, inventory hover flags,
        /// and every GUI component of the update list under the cursor, topmost first). Read by reflection: diagnostics only.
        /// </summary>
        public static List<string> GetMouseLines()
        {
            var lines = new List<string>
            {
                $"Mouse at {PlayerInput.MousePosition}, GUI.MouseOn: {Describe(GUI.MouseOn)}",
                $"Inventory.IsMouseOnInventory {Inventory.IsMouseOnInventory}, IsMouseOnSubInventoryHoverArea {Inventory.IsMouseOnSubInventoryHoverArea}, "
                    + $"Character.Controlled {Character.Controlled?.Name ?? "none"} (world \"{WorldContext.Current.Name}\")"
            };
            var field = typeof(GUI).GetField("updateList", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (field?.GetValue(null) is List<GUIComponent> updateList)
            {
                lines.Add($"GUI update list: {updateList.Count} components; under the cursor, topmost first:");
                for (int i = updateList.Count - 1; i >= 0; i--)
                {
                    var c = updateList[i];
                    if (c.MouseRect.Contains(PlayerInput.MousePosition))
                    {
                        lines.Add($"  [{i}] {Describe(c)} CanBeFocused {c.CanBeFocused}");
                    }
                }
            }
            return lines;
        }

        private static string Describe(GUIComponent? c)
        {
            if (c == null) { return "none"; }
            string parents = "";
            for (var p = c.Parent; p != null && parents.Length < 200; p = p.Parent)
            {
                parents += $" < {p.GetType().Name}{(p.UserData != null ? $"({p.UserData})" : "")}";
            }
            return $"{c.GetType().Name}{(c.UserData != null ? $"({c.UserData})" : "")} style \"{c.Style?.Name}\" rect {c.Rect}{parents}";
        }

        private static List<string> DescribeWorld(string label, WorldContext world)
        {
            var lines = new List<string>
            {
                $"{label}: \"{world.Name}\", kind {world.Kind}, IsBeingEdited {world.IsBeingEdited}, "
                    + $"IsBeingPlayed {world.IsBeingPlayed}, IsInEditorScreen {world.IsInEditorScreen}"
            };

            // the counts are read inside the world, through the normal static accessors
            using (WorldContext.Enter(world))
            {
                int entities = Entity.GetEntities().Count();
                int items = Item.ItemList.Count;
                int characters = Character.CharacterList.Count;
                int hulls = Hull.HullList.Count;
                int submarines = Submarine.Loaded.Count;
                int physicsBodies = PhysicsBody.List.Count;
                int lightSources = GameMain.LightManager?.Lights.Count() ?? 0;

                lines.Add($"  entities {entities}, items {items}, characters {characters}, hulls {hulls}, "
                    + $"submarines {submarines}, physics bodies {physicsBodies}, light sources {lightSources}");
            }

            return lines;
        }
    }
}
