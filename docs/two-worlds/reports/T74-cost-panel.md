# T74 report: cost panel in the submarine editor

> MODIFIED: this repository is a modified version of Barotrauma (© Undertow Games / FakeFish), for non-commercial use under the Barotrauma EULA. This file is not part of the original source.

Written 2026-12-05. Branch `claude/tw-t74-cost-panel-3319ff`. Scope: the cost panel part of T74 only (no queue, no catalogue limit: another session handles item visibility).

## What changed

| File | What |
|---|---|
| `SharedSource/Shipyard/Diff/ShipyardCostSummary.cs` (new, pure) | `ShipyardCostSummary.Compute(before, after, materials, prices, refund, prefabs?, storage?)`: diff, bill, materials refunded for removed and replaced parts, net per material (`ShipyardCostLine`: `Needed`, `Refunded`, `Net`, `ToTake`, `ToReturn`, `IsAvailable`), `ToTake`/`ToReturn` lists, money (`Diff.TotalPrice`), `RuleIssues` (`ShipyardRules.Check`), `Issues` (rules then `Unbuildable`), `UnrefundedRemovals`, `StorageConnected`, `CanTake`, `IsValid`. `RemovableEntityIds(issues)`: the new items deleting fixes (`ContentAdded`: the contained item, never the container; `LooseItemAdded`; `ResourceAdded`). Enum `ShipyardRemovalRefund { None, Materials }`. No static state. |
| `BarotraumaTest/Shipyard/ShipyardCostSummaryTests.cs` (new) | 13 tests: empty plan, needed/refunded/net with case-insensitive keys, no-refund policy, replaced parts, removed parts with no material cost and hulls, unbuildable, issue order, storage availability per line and per plan (never takes or returns), nothing to take, negative amounts, duplicate IDs, `RemovableEntityIds`. |
| `ClientSource/Shipyard/ShipyardCostPanel.cs` (new) | The panel (instance owned by `SubEditorScreen`, no static field). |
| `ClientSource/Screens/SubEditorScreen.cs` | 5 one-line hooks, each marked `// MODIFIED (two worlds): shipyard cost panel (T74)`: the `shipyardCostPanel` instance field, `ShipyardCostPanel.UpdateFor(...)` at the top of `Update`, `AddToGUIUpdateList`, `IsMouseOnEditorGUI`, `UpdateUndoHistoryPanel` (marks the panel dirty). |

`ShipyardSession.cs` is not touched (other sessions edit it).

## The panel

Top right of the editor, below the top bar (22% × 36% of the screen, min 300×220 px; the item editing HUD is centre right). The header button collapses it to one line ("Shipyard: 12 material(s) needed, 2 issue(s)"). Content:

1. Changes: counts of added, removed, replaced, modified entities.
2. Materials needed (`ShipyardBill` totals, `PrefabMaterialProvider`), with prefab display names; tag materials as `any "wire" item`.
3. Refunded for removed parts (see open question 1), plus a line for removed parts with no material cost.
4. Net: "Take N × X" / "Give back N × X", with "(in storage)" / "(missing)" when a storage is connected. Without one: **"Storage not connected yet (T73): whether the materials are available is unknown."** (orange).
5. Issues: rule issues then `Unbuildable` parts, red for errors (30 shown at most).
6. Money (playtest information): `ShipyardDiff.TotalPrice` with `MaterialsOnlyPriceProvider` (always 0 now), and the time the last computation took.

Buttons: **Refresh**, and **Remove forbidden items (N)** (enabled when `RemovableEntityIds` is not empty): deletes those items through one `AddOrDeleteCommand`, so Ctrl+Z restores them. Items that are part of the original design (`ShipyardEditorRules.IsExisting`) are never deleted, nor a new item that holds an original item (deleting it would delete the original item too; a message says how many were kept). Contained items whose container is deleted too are left to the container's command. Upgrades, swaps and locked properties are not fixed by deleting; they stay listed.

### Details

- **Designs compared**: `ShipyardSession.InitialEditorDesign` (saved in the editor world right after loading, same entity IDs as the editor) against `Submarine.MainSub.SaveToXElement` in the editor world, the same as the T75 check on Test. Not `InitialDesign`: the round's IDs differ (see the T75 report, "Entity IDs").
- **Recipes unlocked**: the editor world has no game session, so `Character.HasRecipeForItem` would see none. The panel's provider looks each identifier up in the round's world (`WorldContext.Enter(session.GameContext)`, `GameSession.GetSessionCrewCharacters(CharacterType.Both)`, like `PrefabMaterialProvider.ForSessionCrew`), cached per computation.
- **Rules**: computed with `PrefabRulesPolicy`, so `ResourceAdded` and `LockedPropertyChanged` are listed too (the T75 message box on Test does not pass a policy yet).
- **Frame rate**: nothing is computed while editing. An edit marks the panel dirty (undo history hook, plus a per-frame fallback comparing the entity count, the command count and the last command reference: three integer/reference reads). The design is saved and compared once the editor has been idle for 0.75 s and no mouse button is held (a drag never triggers it). The panel shows how long it took ("Computed in N ms").
- **Saving side effects**: `SaveToXElement` is what the editor's Test and autosave run; it applies pending item swaps to connected items and sets `Submarine` on items not carried by the dummy character. Same as T75's check on Test; noted in case a playtest shows a problem.

## Open questions for the owner

1. **Refund for removed parts.** The brief asks for "the materials refunded for removed parts" (owner's decision: refunds 100% in materials). `balance-rules.md` says removing original parts gives nothing ("Removing original parts"). Refunding them in materials lets a crew turn the machines the submarine came with into materials (remove a reactor, get its recipe). The panel uses `ShipyardRemovalRefund.Materials` (one constant, `ShipyardCostPanel.RemovalRefund`); `None` is one word away. A middle ground for later: refund only parts built by an earlier shipyard plan (needs the ledger and an ID mapping, T71/T73), or refund the deconstruction output instead of the recipe.
2. **Storage**: no `IShipyardStorage` exists game-side. `ShipyardCostPanel.FindStorage()` returns null with a `TODO (T73)`: the outpost's storage or the dedicated cabinet. Once it exists, the panel shows availability per material with no other change.

## Not done (other tasks)

- Catalogue limited to research-unlocked items (another session).
- Queue / plan validation UI (T71/T74 rest).
- "Build price ≥ sell price and deconstruction value" check over all prefabs (T74 rest).

## Validation

- `dotnet build Barotrauma/BarotraumaClient/WindowsClient.csproj -c Release -p:Platform=x64`: succeeded (only the existing Farseer warning).
- `dotnet test Barotrauma/BarotraumaTest/WindowsTest.csproj -c Release -p:Platform=x64 --filter "FullyQualifiedName!~TestLidgren"`: 187 passed, 0 failed (13 new in `ShipyardCostSummaryTests`). `StaticWorldStateTests.EveryStaticFieldIsClassified` passes: no new static field.
- **Not playtested.** Another session's game (main checkout build) was running and being driven during this task, so a second instance under computer use would have collided with it.

### Playtest checklist (owner's session)

`Barotrauma.exe -skipintro -shipyardkeepdlc -shipyardautoload "Save 5" -shipyardautorun "shipyard"`, then:

1. The panel shows top right below the top bar, "no materials needed", no issues; it does not overlap the item editing HUD.
2. Place a pump, a junction box, a wall: needed materials appear after about 1 s; no hitch while dragging; "Computed in N ms" stays low on a large submarine.
3. Delete an original pump: its materials appear under "Refunded" and the net shows "Give back".
4. Ctrl+Z / Ctrl+Y: the panel follows.
5. Put a new item in a cabinet (with the T75 hooks this is refused; paste a container with contents from before the session, or use a circuit box copy): `ContentAdded` listed, "Remove forbidden items (N)" deletes them, Ctrl+Z restores them.
6. Collapse/expand with the header; change resolution: the panel is rebuilt.
7. Main-menu editor: no panel.
8. A locked recipe (an item whose recipe the crew has not unlocked): listed as unbuildable.
