# Wave 4 playtest: results (2026-12-04)

First run of [WAVE4-CHECKLIST.md](WAVE4-CHECKLIST.md), driven by Claude through computer use on Windows 11 (RTX 4080 SUPER, 2560x1440 borderless), Release build of `two-worlds/main` at `f671d810` plus the fixes below. Single player campaign, Barsuk, starting outpost, Home & Harbor enabled.

## Bugs found and fixed

| # | Symptom | Cause | Fix |
|---|---------|-------|-----|
| 1 | `shipyard` crashes the game: `Event with the identifier "Submarine65532" has already been registered` (Submarine ctor, Submarine.cs:2025). | The editor world saw the campaign's `GameSession`, so the editor's copy of the submarine (same ID as the round's) registered on the campaign's `UpgradeManager.OnUpgradesChanged`. The original editor runs with no session. | The editor world overrides the session with none: `new WorldContext("Shipyard", Editor) { OverridesGameSession = true }` (ShipyardSession.Open). |
| 2 | `shipyard close` prints "Attempting to remove an already removed item" and "Some items were not removed in Entity.RemoveAll" for every item with a light (reactor, lamps, flashlights, diving suits...). Round not affected. | `Close` disposed and cleared the editor world's `LightManager` before unloading the editor world; `LightSource.Remove` dereferences `GameMain.LightManager` and threw half-way through `Item.Remove`. | Unload the editor world first, then dispose its light manager (same order as the test's teardown). |
| 3 | In the editor, the top toolbar (Back, Open, Save, Test...) does not react to the mouse. The round's NPC conversation box is drawn over the editor. | Message boxes are process-wide: the round's `ConversationAction` box stays in the GUI update list while the editor is shown. Its portrait image sat at (0,0)-(256,256), invisible, and took `GUI.MouseOn` (found with the new `shipyard mouse` diagnostic). | Each `GUIMessageBox` remembers the world it was created in; while a shipyard session is open, only boxes of the selected screen's world are added to the update list (`ShipyardSession.IsShownInSelectedWorld`). Nothing changes without a session. |
| 4 | After "Return to editor", one red error per coroutine: `Coroutine VisualSlot.UpdateBorderHighlight threw an exception: The context "Shipyard test" has been disposed`. | Coroutines started in the test world outlive it; `CoroutineManager.IsDone` enters their (disposed) world. | A coroutine ends silently when its world is disposed (`CoroutineManager.IsDone`). The default world is never disposed, so nothing changes without a session. |

## Checklist results (after the fixes)

| Step | Result |
|------|--------|
| 1.1-1.3 Round, console, `shipyard status` | Pass. No `enablecheats` needed. Baseline: entities 2558, items 850, characters 8, hulls 31, submarines 2, physics bodies 704, light sources 226. |
| 2.1 Open the editor | Pass after fix 1. Shows "Barsuk". |
| 2.2 Status while editing | Pass. Round world = baseline. Editor world: 842 / 375 / 1 / 11 / 1 / 283 / 95. |
| 3.2 WASD while editing | Pass. After the opening NPC conversation was finished (it blocks movement in vanilla, `ConversationAction.IsDialogOpen`), D held for 2 s walks the character in the round; D held for 3 s in the editor, then `shipyard close`: the round view and the character's position are unchanged. |
| 3.3 Round keeps running | Pass (NPCs moved while the editor was open). |
| 4.1 Edits | Partial: placing a structure (decal) works. Walls, items, wiring not tried. |
| 4.2-4.3 Round unchanged after close | Pass (counts back to baseline). |
| 5.1 Back button | Pass after fix 3 (button reacts; closing through it not re-run after the fix). Pause menu of the round works after closing. |
| 5.2 `shipyard close` | Pass. |
| 6 Five open/close cycles | Pass. Counts identical to the baseline after every close; process memory 1.9 GB after 2 cycles, 2.1 GB at the end (with 3 tests in between), no growth in counts. |
| 7.1 Test | Pass: test crew, campaign character absent. Movement not verified (same limit as 3.2). |
| 7.2 Esc in test | Pass: "Return to editor" (no Retry/Save). Design intact after the test, unsaved change included. |
| 7.3 Status during/after test | Pass: third "Shipyard test" world during the test, gone after. |
| 7.4 Three tests in a row | Pass after fix 4: no errors, counts unchanged. |
| 7.5 `shipyard close` during a test | Pass: no crash, back to the round. |
| 7.6 Quit to main menu from a test | Not run. |
| 7.7 Round after the shipyard | Partial: HUD, crew list, camera OK. The objectives list was replaced by the "Select mission and leave..." banner after a test (known limit: ObjectiveManager shared with the test). Sounds and afflictions not checked. |
| 8.1 Main-menu editor | Pass (open, Back, confirmation, main menu). Test from the main-menu editor not run. |
| 8.2-8.3 Normal round, multiplayer | Not run. |

## Smaller findings (not fixed)

- When the editor opens, the open console stays visible but loses keyboard focus (press F3 twice to type again).
- The test's pause menu still offers "Main menu" (7.6 not run, so unknown whether it is safe).
- The NPC conversation box "drifting" over the editor (seen before fix 3) was the round's `ConversationAction` box, positioned from the round's camera. With fix 3 it is hidden in the editor and in tests and comes back, intact, in the round.
- Home & Harbor is disabled at every launch after a rebuild, with the "These mods contain custom code" prompt. Cause: `approvedassemblies.xml` approves a DLL by path and MD5, and every build of the fork's DLC DLL has a new hash. Upstream skips this check for DLC packages in DEBUG builds only. Dev switch added: `-shipyardkeepdlc` (Release builds too; DLC packages only; ownership checks untouched; nothing changes without the argument).
- `GUIMessageBox.VisibleBox` (Enter/Escape handling of the topmost box) still sees boxes of other worlds.

## Playtest shortcut (new, launch arguments only)

```
Barotrauma.exe -skipintro -shipyardkeepdlc -shipyardautoload "Save 5" -shipyardautorun "shipyard status;shipyard"
```

- `-shipyardkeepdlc`: keeps a DLC rebuilt from source enabled (no "custom code" prompt), as upstream DEBUG builds do.
- `-skipintro` (original): no splash videos.
- `-shipyardautoload ["save"]`: skips the "press any key" waits and loads that single player save (the newest one without a name) once the main menu has no dialog open.
- `-shipyardautorun "cmd;cmd"`: runs console commands once the round is on screen.
- New console command `shipyard mouse`: after 3 s, prints `GUI.MouseOn`, inventory hover flags and every GUI component under the cursor.

From launch to the open editor: about 25-40 s, no input.

## Unit tests

`dotnet test Barotrauma\BarotraumaTest\WindowsTest.csproj --filter "FullyQualifiedName!~TestLidgren"`: 101/101 pass. Two Windows-only OpenAL statics (`Alc.CurrentErrorReasonCallback`, `CurrentErrorReasonCallbackPtr`), which predate this work, were added to static-inventory.csv as process state.
