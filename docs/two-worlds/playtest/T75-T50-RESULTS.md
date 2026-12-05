# Playtest: Wave 4 remainder, T75 and T50 (2026-12-05)

Run after merging the providers branch (`5549ec60`), T75 (`d673548e`) and T50 (`69f43a26`) into `two-worlds/main` (`8e1056df`). Driven by Claude through computer use on Windows 11, Release build, Home & Harbor enabled (`-shipyardkeepdlc`). Single player: campaign "Save 5", Barsuk. Multiplayer: one client hosting a private server (`-shipyardallowmp`), Sandbox round on Azimuth.

## Bug found and fixed

| Symptom | Cause | Fix |
|---------|-------|-----|
| In the editor, typing in the entity filter box still listed loose items (wrench, ...) that T75 hides; property text fields had the same problem. | Text input arrives from window events (`KeyboardDispatcher`), outside the main loop's world scope, so the filter callback ran in the round's world, where no shipyard rule applies. | `KeyboardDispatcher` enters the selected screen's world (`WorldContext.ForScreen(Screen.Selected)`) for `TextEditing`, `KeyDown` and `CharEntered`. Without a session this is the current world, so nothing changes. |

## T75: balance rules in the editor (single player)

Checklist from [reports/T75.md](../reports/T75.md).

| Step | Result |
|------|--------|
| 1 Filter hides loose items | Fail before the fix above, pass after: "wrench" lists nothing, "button" lists the wall button. |
| 2 Fixed items still listed | Pass. |
| 3 Category tabs | Pass. Medical shows only cabinets, Equipment is empty. Material still lists minerals: hiding resources is T74. |
| 4 New item into a cabinet slot | Pass: refused with "Contents are made or bought by the crew." |
| 5 Moving an existing item into a container | Not verified: drag and drop in the editor inventory was unreliable through computer use. |
| 8 Copy/paste a cabinet | Pass: the copy is empty (items 369 to 370). |
| 11 Undo | Pass. |
| 12 Placed wrench reported on Test | Pass: "Shipyard rules (1)" with exactly one issue, so no false positives from ID differences between worlds. |
| 13 Unchanged design | Pass: no rules box. |
| 14 Main-menu editor unaffected | Pass: the Fuel tab lists the fuel rods. |

## Wave 4 remainder (single player)

| Step | Result |
|------|--------|
| Test crew moves | Pass. |
| 7.6 Main menu from a test | Pass: no crash, no new crash report. |
| 7.7 Sounds after the shipyard | Not checkable through computer use. |

## T50: network client in the round's world (one client)

Checklist from [reports/T50.md](../reports/T50.md). Only one client was available, so the steps that need client B (what B sees, B's actions while A edits, orders, chat, damage) were not run.

| Step | Result |
|------|--------|
| 1 Opening | Pass on A: "Shipyard: editing 'Azimuth' in world 'Shipyard' while the round keeps running.", no error. B's view not checked. |
| 2 No timeout | Pass: about 2.5 minutes in the editor, still connected. |
| `shipyard status` while editing | Pass: round world unchanged (entities 3521, items 1259, characters 1, hulls 45, submarines 4, physics bodies 1196, light sources 346); separate editor world (1326 entities, 754 items). |
| 3-7 (need client B) | Not run. |
| 8 Round end while editing | Pass: host `endround` while the editor was open: "Shipyard: the server sent ENDGAME, closing the shipyard before the round changes.", "Shipyard closed, back to the round.", then the normal round summary. Next round not started. |
| 9 Test in multiplayer | Not run. |
| 10 Without the switch, 11 single player regression | Not run as such; single player covered by the T75 run above. |

## Smaller findings (not fixed)

- When the game started unfocused, the round's focus-loss pause menu appeared over the editor once it opened.
- The same unchanged save gave 375 items in one run and 369 in another before the editor opened; most likely round dynamics (bots picking things up), not shipyard code.
- Open T75 questions remain: are circuit box components contents or backbone? Should the rules also run when saving?

## Still to run

- T50 steps 1 (B's side) and 3-7 with a second client, step 9 (Test in multiplayer), step 10 (no switch).
- T75 step 5 by hand.
