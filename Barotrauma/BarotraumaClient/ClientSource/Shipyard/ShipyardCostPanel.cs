#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Items.Components;
using Barotrauma.Shipyard;
using Microsoft.Xna.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma
{
    /// <summary>
    /// The shipyard cost panel of the submarine editor (T74): while a shipyard session is open, shows what the changes made since
    /// the session opened cost (<see cref="ShipyardCostSummary"/>): materials needed, materials given back for removed parts, the
    /// net, whether the storage holds them, the money price (secondary, for playtests), unbuildable parts and the balance-rule
    /// issues, with a button that deletes the new items that deleting fixes.
    /// Owned by <see cref="SubEditorScreen"/> (an instance field, no static state). Nothing exists without a session.
    /// Recomputed after an edit (an undo/redo history change or a change in the entity count), once the editor has been idle
    /// for <see cref="RecomputeDelay"/> seconds and the mouse button is up, so a drag never saves the design every frame.
    /// </summary>
    internal sealed class ShipyardCostPanel
    {
        /// <summary>
        /// What removing a part gives back. The brief of T74 asks for 100% of the part's materials (owner's decision: refunds
        /// are 100% in materials). Open question in the T74 report: original parts never cost anything, so refunding them turns
        /// a submarine's machines into materials; <see cref="ShipyardRemovalRefund.None"/> is the other option.
        /// </summary>
        private const ShipyardRemovalRefund RemovalRefund = ShipyardRemovalRefund.Materials;

        /// <summary>Seconds without edits before the costs are computed again.</summary>
        private const float RecomputeDelay = 0.75f;

        private const int MaxIssuesShown = 30;

        public ShipyardSession Session { get; }

        private readonly Point resolution;
        private readonly GUIFrame frame;
        private readonly GUIButton headerButton;
        private readonly GUIListBox list;
        private readonly GUIButton refreshButton;
        private readonly GUIButton removeForbiddenButton;
        private bool expanded = true;

        private bool dirty = true;
        private float idleTimer = RecomputeDelay;
        private int lastEntityCount = -1;
        private int lastCommandCount = -1;
        private object? lastCommand;

        private ShipyardCostSummary? summary;
        private string? error;
        private IReadOnlyList<ushort> removableIds = Array.Empty<ushort>();
        private long lastComputeMs;

        private ShipyardCostPanel(ShipyardSession session, int topOffset)
        {
            Session = session;
            resolution = new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight);

            frame = new GUIFrame(new RectTransform(new Vector2(0.22f, 0.36f), GUI.Canvas, Anchor.TopRight)
            {
                MinSize = new Point(300, 220),
                AbsoluteOffset = new Point(0, topOffset)
            });
            var layout = new GUILayoutGroup(new RectTransform(new Vector2(0.95f, 0.95f), frame.RectTransform, Anchor.Center))
            {
                Stretch = true,
                AbsoluteSpacing = (int)(4 * GUI.Scale)
            };
            headerButton = new GUIButton(new RectTransform(new Point(0, (int)(28 * GUI.Scale)), layout.RectTransform) { MinSize = new Point(0, 24) },
                "Shipyard costs", Alignment.CenterLeft, style: "GUIButtonSmall")
            {
                ToolTip = "Click to collapse or expand the shipyard cost panel.",
                OnClicked = (_, _) => { SetExpanded(!expanded); return true; }
            };
            list = new GUIListBox(new RectTransform(new Vector2(1.0f, 0.8f), layout.RectTransform))
            {
                PlaySoundOnSelect = false,
                CanTakeKeyBoardFocus = false
            };
            var buttons = new GUILayoutGroup(new RectTransform(new Point(0, (int)(28 * GUI.Scale)), layout.RectTransform) { MinSize = new Point(0, 24) },
                isHorizontal: true)
            {
                Stretch = true,
                RelativeSpacing = 0.02f
            };
            refreshButton = new GUIButton(new RectTransform(new Vector2(0.35f, 1.0f), buttons.RectTransform), "Refresh", style: "GUIButtonSmall")
            {
                OnClicked = (_, _) => { MarkDirty(); idleTimer = RecomputeDelay; return true; }
            };
            removeForbiddenButton = new GUIButton(new RectTransform(new Vector2(0.65f, 1.0f), buttons.RectTransform), "Remove forbidden items", style: "GUIButtonSmall")
            {
                ToolTip = "Deletes the new items the shipyard cannot build: new contents of containers, new loose items, new resources. Can be undone.",
                Enabled = false,
                OnClicked = (_, _) => { RemoveForbiddenItems(); return true; }
            };
        }

        /// <summary>
        /// Called by the editor every frame (in the editor world): creates the panel when a shipyard session is open and its editor
        /// world is the current one, drops it otherwise or when the resolution changed, and recomputes the costs when needed.
        /// </summary>
        public static void UpdateFor(ref ShipyardCostPanel? panel, int topOffset, float deltaTime)
        {
            var session = ShipyardSession.Active;
            if (session == null || WorldContext.Current != session.EditorContext)
            {
                panel = null;
                return;
            }
            if (panel == null || panel.Session != session || panel.resolution != new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight))
            {
                bool expanded = panel?.expanded ?? true;
                panel = new ShipyardCostPanel(session, topOffset);
                panel.SetExpanded(expanded);
            }
            panel.Update(deltaTime);
        }

        public void AddToGUIUpdateList() => frame.AddToGUIUpdateList();

        public bool IsMouseOn() => frame.MouseRect.Contains(PlayerInput.MousePosition);

        /// <summary>The editor's undo/redo history changed: compute again once the editor is idle.</summary>
        public void MarkDirty()
        {
            dirty = true;
            idleTimer = 0.0f;
        }

        private void SetExpanded(bool value)
        {
            expanded = value;
            list.Visible = value;
            refreshButton.Parent.Visible = value;
            frame.RectTransform.RelativeSize = value ? new Vector2(0.22f, 0.36f) : new Vector2(0.22f, 0.0f);
            frame.RectTransform.MinSize = value ? new Point(300, 220) : new Point(300, headerButton.Rect.Height + (int)(12 * GUI.Scale));
        }

        private void Update(float deltaTime)
        {
            // a fallback for edits that do not go through the undo history (and for an editor without the history hook)
            int entityCount = MapEntity.MapEntityList.Count;
            int commandCount = SubEditorScreen.Commands.Count;
            object? command = commandCount > 0 ? SubEditorScreen.Commands[commandCount - 1] : null;
            if (entityCount != lastEntityCount || commandCount != lastCommandCount || !ReferenceEquals(command, lastCommand))
            {
                lastEntityCount = entityCount;
                lastCommandCount = commandCount;
                lastCommand = command;
                MarkDirty();
            }
            if (!dirty) { return; }
            idleTimer += deltaTime;
            if (idleTimer < RecomputeDelay || PlayerInput.PrimaryMouseButtonHeld() || PlayerInput.SecondaryMouseButtonHeld()) { return; }
            dirty = false;
            Recompute();
        }

        private void Recompute()
        {
            var stopwatch = Stopwatch.StartNew();
            summary = null;
            error = null;
            removableIds = Array.Empty<ushort>();
            try
            {
                XElement? before = Session.InitialEditorDesign;
                if (before == null)
                {
                    error = "The design as loaded in the editor could not be saved: costs cannot be computed.";
                }
                else if (Submarine.MainSub == null)
                {
                    error = "No submarine in the editor.";
                }
                else
                {
                    var after = new XElement("Submarine");
                    Submarine.MainSub.SaveToXElement(after);
                    summary = ShipyardCostSummary.Compute(before, after, CreateMaterialProvider(), new MaterialsOnlyPriceProvider(),
                        RemovalRefund, new PrefabRulesPolicy(), storage: FindStorage());
                    removableIds = ShipyardCostSummary.RemovableEntityIds(summary.RuleIssues);
                }
            }
            catch (Exception e)
            {
                error = "The costs could not be computed: " + e.Message;
                DebugConsole.ThrowError("Shipyard: the cost panel could not compute the costs.", e);
            }
            lastComputeMs = stopwatch.ElapsedMilliseconds;
            Rebuild();
        }

        /// <summary>
        /// The recipes the crew has unlocked are known in the round's world only (the editor world has no game session): each
        /// identifier is looked up there once per computation.
        /// </summary>
        private PrefabMaterialProvider CreateMaterialProvider()
        {
            var game = Session.GameContext;
            var cache = new Dictionary<Identifier, bool>();
            return new PrefabMaterialProvider(id =>
            {
                if (cache.TryGetValue(id, out bool unlocked)) { return unlocked; }
                using (WorldContext.Enter(game))
                {
                    unlocked = GameSession.GetSessionCrewCharacters(CharacterType.Both).Any(c => c.HasRecipeForItem(id));
                }
                cache[id] = unlocked;
                return unlocked;
            });
        }

        /// <summary>
        /// The storage the materials would come from. TODO (T73): the outpost's storage, or the dedicated cabinet the crew
        /// configured (owner's decision); no <see cref="IShipyardStorage"/> exists game-side yet, so availability is unknown.
        /// </summary>
        private static IShipyardStorage? FindStorage() => null;

        private void Rebuild()
        {
            list.Content.ClearChildren();
            headerButton.Text = HeaderText();
            removeForbiddenButton.Enabled = removableIds.Count > 0;
            removeForbiddenButton.Text = removableIds.Count > 0 ? $"Remove forbidden items ({removableIds.Count})" : "Remove forbidden items";

            if (error != null)
            {
                AddLine(error, GUIStyle.Red);
                return;
            }
            if (summary == null) { return; }

            AddLine($"Changes: {summary.Count(ShipyardChangeKind.Added)} added, {summary.Count(ShipyardChangeKind.Removed)} removed, " +
                    $"{summary.Count(ShipyardChangeKind.Replaced)} replaced, {summary.Count(ShipyardChangeKind.Modified)} modified.", GUIStyle.TextColorNormal);

            AddHeading("Materials needed");
            var needed = summary.Lines.Where(l => l.Needed > 0).ToList();
            if (needed.Count == 0) { AddLine("None.", GUIStyle.TextColorDim); }
            foreach (var line in needed) { AddLine($"{line.Needed} × {MaterialName(line.Key)}", GUIStyle.TextColorNormal); }

            AddHeading("Refunded for removed parts");
            var refunded = summary.Lines.Where(l => l.Refunded > 0).ToList();
            if (RemovalRefund == ShipyardRemovalRefund.None) { AddLine("Removing a part gives nothing back.", GUIStyle.TextColorDim); }
            else if (refunded.Count == 0) { AddLine("None.", GUIStyle.TextColorDim); }
            foreach (var line in refunded) { AddLine($"{line.Refunded} × {MaterialName(line.Key)}", GUIStyle.TextColorNormal); }
            if (summary.UnrefundedRemovals > 0)
            {
                AddLine($"{summary.UnrefundedRemovals} removed part(s) have no material cost: nothing is given back for them.", GUIStyle.TextColorDim);
            }

            AddHeading("Net");
            if (summary.Lines.All(l => l.Net == 0)) { AddLine("Nothing to take or give back.", GUIStyle.TextColorDim); }
            foreach (var line in summary.Lines.Where(l => l.Net != 0))
            {
                if (line.ToTake > 0)
                {
                    string availability = line.IsAvailable switch { true => " (in storage)", false => " (missing)", null => "" };
                    AddLine($"Take {line.ToTake} × {MaterialName(line.Key)}{availability}",
                        line.IsAvailable == false ? GUIStyle.Red : GUIStyle.TextColorNormal);
                }
                else
                {
                    AddLine($"Give back {line.ToReturn} × {MaterialName(line.Key)}", GUIStyle.Green);
                }
            }
            if (!summary.StorageConnected)
            {
                AddLine("Storage not connected yet (T73): whether the materials are available is unknown.", GUIStyle.Orange);
            }
            else if (summary.CanTake == false)
            {
                AddLine("The storage does not hold all the materials.", GUIStyle.Red);
            }

            AddHeading($"Issues ({summary.Issues.Count})");
            if (summary.Issues.Count == 0) { AddLine("None: the plan follows the shipyard rules.", GUIStyle.Green); }
            foreach (var issue in summary.Issues.Take(MaxIssuesShown))
            {
                AddLine("- " + issue.Detail, issue.Severity == ShipyardIssueSeverity.Error ? GUIStyle.Red : GUIStyle.Orange);
            }
            if (summary.Issues.Count > MaxIssuesShown)
            {
                AddLine($"... and {summary.Issues.Count - MaxIssuesShown} more.", GUIStyle.TextColorDim);
            }

            AddHeading("Money (playtest information)");
            AddLine($"{summary.Money} mk (materials-only pricing: always 0 for now).", GUIStyle.TextColorDim);
            AddLine($"Computed in {lastComputeMs} ms.", GUIStyle.TextColorDim);

            list.RecalculateChildren();
            list.UpdateScrollBarSize();
        }

        private string HeaderText()
        {
            if (error != null) { return "Shipyard costs: error"; }
            if (summary == null) { return "Shipyard costs"; }
            int toTake = summary.ToTake.Sum(m => m.Amount);
            int errors = summary.Issues.Count(i => i.Severity == ShipyardIssueSeverity.Error);
            string text = toTake == 0 ? "Shipyard: no materials needed" : $"Shipyard: {toTake} material(s) needed";
            if (errors > 0) { text += $", {errors} issue(s)"; }
            return text;
        }

        private void AddHeading(string text)
        {
            new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.0f), list.Content.RectTransform), text, GUIStyle.TextColorNormal, GUIStyle.SubHeadingFont)
            {
                CanBeFocused = false
            };
        }

        private void AddLine(string text, Color color)
        {
            new GUITextBlock(new RectTransform(new Vector2(1.0f, 0.0f), list.Content.RectTransform), text, color, GUIStyle.SmallFont, wrap: true)
            {
                CanBeFocused = false
            };
        }

        private static string MaterialName(string key)
        {
            const string TagPrefix = "tag:";
            if (key.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return $"any \"{key.Substring(TagPrefix.Length)}\" item";
            }
            return ItemPrefab.Prefabs.TryGet(key.ToIdentifier(), out ItemPrefab? prefab) && prefab != null ? prefab.Name.Value : key;
        }

        /// <summary>
        /// Deletes the new items that break a rule deleting fixes (<see cref="ShipyardCostSummary.RemovableEntityIds"/>), as one
        /// editor command (undo restores them). An item that holds an item of the original design is kept: deleting it would delete
        /// that item too.
        /// </summary>
        private void RemoveForbiddenItems()
        {
            var items = new List<MapEntity>();
            int kept = 0;
            foreach (ushort id in removableIds)
            {
                if (Entity.FindEntityByID(id) is not Item item || item.Removed) { continue; }
                if (ShipyardEditorRules.IsExisting(item)) { continue; }
                if (item.GetComponents<ItemContainer>().Any(c => c.Inventory != null && c.Inventory.FindAllItems(recursive: true).Any(ShipyardEditorRules.IsExisting)))
                {
                    kept++;
                    continue;
                }
                items.Add(item);
            }
            // a contained item whose container is deleted too is deleted with it
            items.RemoveAll(e => e is Item item && items.Any(other => other != item && other is Item container && item.IsOwnedBy(container)));
            if (items.Count > 0)
            {
                MapEntity.SelectedList.Clear();
                SubEditorScreen.StoreCommand(new AddOrDeleteCommand(items, true));
                foreach (MapEntity entity in items)
                {
                    if (!entity.Removed) { entity.Remove(); }
                }
            }
            GUI.AddMessage(items.Count == 0 ? "No forbidden item to remove." : $"Removed {items.Count} forbidden item(s).", items.Count == 0 ? GUIStyle.Orange : GUIStyle.Green);
            if (kept > 0)
            {
                GUI.AddMessage($"{kept} item(s) kept: they hold parts of the original submarine.", GUIStyle.Orange);
            }
            MarkDirty();
        }
    }
}
