#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Shipyard;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma
{
    /// <summary>
    /// Temporary playtest tool: the shipyard settings (<see cref="ShipyardSettings"/>), kept in a file next to the game, a window to
    /// change them ("shipyard settings" in the console, or the editor's right-click menu) and right-click options in the editor to
    /// hide or always show an item. Only what the entity list offers changes; <see cref="ShipyardRules"/> still checks designs.
    /// </summary>
    internal static class ShipyardSettingsMenu
    {
        public const string FileName = "shipyard_settings.xml";

        private static ShipyardSettings? current;

        /// <summary>The settings, read from <see cref="FileName"/> the first time (defaults if the file is missing or unreadable).</summary>
        public static ShipyardSettings Current => current ??= Load();

        private static ShipyardSettings Load()
        {
            if (!System.IO.File.Exists(FileName)) { return new ShipyardSettings(); }
            try
            {
                return ShipyardSettings.FromXml(XDocument.Load(FileName).Root);
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard: could not read {FileName}, using the defaults.", e);
                return new ShipyardSettings();
            }
        }

        /// <summary>Writes the settings and refreshes the editor's entity list.</summary>
        private static void Changed()
        {
            try
            {
                new XDocument(Current.ToXml()).Save(FileName);
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard: could not save {FileName}.", e);
            }
            GameMain.SubEditorScreen?.RefreshShipyardEntityList();
        }

        public static IEnumerable<string> CategoryNames(MapEntityPrefab prefab) =>
            Enum.GetValues(typeof(MapEntityCategory)).Cast<MapEntityCategory>()
                .Where(c => c != MapEntityCategory.None && prefab.Category.HasFlag(c))
                .Select(c => c.ToString());

        public static ShipyardVisibilityReason Decide(MapEntityPrefab prefab) =>
            Current.Decide(prefab.Identifier.Value, CategoryNames(prefab), prefab is ItemPrefab item && ShipyardEditorRules.IsLoosePrefab(item));

        private static string DisplayName(string identifier) =>
            MapEntityPrefab.FindByIdentifier(identifier.ToIdentifier()) is { } prefab ? $"{prefab.Name.Value} ({identifier})" : identifier;

        /// <summary>Right-click options for these prefabs (entity list or placed entities): hide, always show, reset, settings window.</summary>
        public static ContextMenuOption[] OptionsFor(IEnumerable<MapEntityPrefab> prefabs)
        {
            var distinct = prefabs.Where(p => p != null).Distinct().ToList();
            var options = new List<ContextMenuOption>();
            if (distinct.Count > 0)
            {
                string what = distinct.Count == 1 ? distinct[0].Name.Value : $"{distinct.Count} kinds of entities";
                options.Add(new ContextMenuOption($"Shipyard: hide {what} from the list", isEnabled: true, onSelected: () =>
                {
                    distinct.ForEach(p => Current.Hide(p.Identifier.Value));
                    Changed();
                }));
                options.Add(new ContextMenuOption($"Shipyard: always show {what}", isEnabled: true, onSelected: () =>
                {
                    distinct.ForEach(p => Current.Allow(p.Identifier.Value));
                    Changed();
                }));
                bool anyFlagged = distinct.Any(p => Current.HiddenItems.Contains(p.Identifier.Value) || Current.AllowedItems.Contains(p.Identifier.Value));
                options.Add(new ContextMenuOption($"Shipyard: reset {what}", isEnabled: anyFlagged, onSelected: () =>
                {
                    distinct.ForEach(p => Current.Reset(p.Identifier.Value));
                    Changed();
                }));
            }
            options.Add(new ContextMenuOption("Shipyard settings...", isEnabled: true, onSelected: Open));
            return options.ToArray();
        }

        private static GUIMessageBox? window;

        /// <summary>Opens (or reopens, to show changes) the settings window.</summary>
        public static void Open()
        {
            window?.Close();
            var box = new GUIMessageBox("Shipyard settings (playtest)",
                $"What the shipyard editor's entity list offers. Saved in {FileName}. The balance rules still check every design.",
                new LocalizedString[] { TextManager.Get("close") }, relativeSize: new Vector2(0.4f, 0.75f));
            box.Buttons[0].OnClicked = (button, obj) => { window = null; return box.Close(button, obj); };
            window = box;

            var layout = new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0.78f), box.Content.RectTransform)) { Stretch = true, RelativeSpacing = 0.01f };
            var settings = Current;

            var loose = new GUITickBox(new RectTransform(new Vector2(1.0f, 0.05f), layout.RectTransform), "Hide loose items (tools, supplies)")
            {
                Selected = settings.HideLooseItems
            };
            loose.OnSelected = tickBox => { settings.HideLooseItems = tickBox.Selected; Changed(); return true; };

            new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.04f), layout.RectTransform), "Hidden categories", font: GUIStyle.SubHeadingFont);
            var categories = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.3f), layout.RectTransform));
            foreach (MapEntityCategory category in Enum.GetValues(typeof(MapEntityCategory)))
            {
                if (category == MapEntityCategory.None) { continue; }
                string name = category.ToString();
                var tick = new GUITickBox(new RectTransform(new Vector2(1.0f, 0.12f), categories.Content.RectTransform), TextManager.Get("MapEntityCategory." + name).Fallback(name))
                {
                    Selected = settings.HiddenCategories.Contains(name)
                };
                tick.OnSelected = tickBox =>
                {
                    if (tickBox.Selected) { settings.HiddenCategories.Add(name); } else { settings.HiddenCategories.Remove(name); }
                    Changed();
                    return true;
                };
            }

            AddItemList(layout, "Always hidden items (right-click an item in the editor to add)", settings.HiddenItems);
            AddItemList(layout, "Always shown items", settings.AllowedItems);
        }

        private static void AddItemList(GUILayoutGroup layout, string title, HashSet<string> identifiers)
        {
            new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.04f), layout.RectTransform), title, font: GUIStyle.SubHeadingFont);
            var list = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.22f), layout.RectTransform));
            if (identifiers.Count == 0)
            {
                new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.15f), list.Content.RectTransform), "(none)");
                return;
            }
            foreach (string identifier in identifiers.OrderBy(i => i, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var row = new GUILayoutGroup(new RectTransform(new Vector2(1.0f, 0.15f), list.Content.RectTransform), isHorizontal: true) { Stretch = true };
                new GUITextBlock(new RectTransform(new Vector2(0.75f, 1.0f), row.RectTransform), DisplayName(identifier));
                new GUIButton(new RectTransform(new Vector2(0.25f, 1.0f), row.RectTransform), "Remove")
                {
                    OnClicked = (button, obj) =>
                    {
                        Current.Reset(identifier);
                        Changed();
                        Open();
                        return true;
                    }
                };
            }
        }
    }
}
