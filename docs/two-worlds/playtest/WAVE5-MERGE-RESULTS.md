# Playtest: wave 5 merge, cost panel, settings and draft recovery (2026-12-05)

Run on `two-worlds/main` after merging T52 (terminal button), the T74 cost panel and T51 (server plan, presence labels), plus the shipyard drafts added here. Driven by Claude through computer use on Windows 11, Release build, single player campaign "Save 5" (Barsuk, starting outpost), Home & Harbor enabled.

## Merges

- `claude/tw-t52-terminal-3b401a`, `claude/tw-t74-cost-panel-3319ff`: no conflict.
- `claude/tw-t51-plan-server-08a03f`: one conflict, the `shipyard` command's help text in `DebugConsole.cs` (T51 added `upload`, this branch `settings`); both kept.
- Client and server build; 252 tests pass.

## Added here: local drafts of shipyard edits

The owner asked that edits survive a round end, an abort or a crash until they are committed. `ShipyardDraft` (shared, tested) and `ShipyardDrafts` (client):
- the editor's design is written, gzip-compressed, to `shipyard_drafts/<campaign>_<submarine>.draft.gz` next to the game: every 60 s while it differs from the design the editor opened on, when the editor closes, when the client leaves the round (`ShipyardSession.Abort`) and when the game is closed with the editor open (`GameMain.OnExiting`);
- the campaign part is the single player save's name, or `mp-<server name>` in multiplayer;
- when the shipyard opens and a draft differs from the opened design, a box asks **Restore** or **Discard** (Discard keeps one backup, `.discarded`); a draft with nothing new (for example the server's plan already holds it) is removed silently;
- undoing every edit removes this session's draft.

## Results

| Check | Result |
|-------|--------|
| Cost panel shown in the editor | Pass: top right, "No materials needed", 0 changes at open. |
| Cost panel after an edit | Pass: deleting a back wall gives "1 removed", recomputed in 114 ms. Back walls have no recipe or area cost, so nothing refunded. |
| Draft on `shipyard close` | Pass: "changes kept in shipyard_drafts\sp-Save-5_Barsuk.draft.gz (editor closed)" (118 KB). |
| Restore after a game restart | Pass: the box appears on open; Restore brings the deleted wall back as deleted (structures 285 to 284). |
| Draft when the game is closed with the editor open | Fail, then pass after adding the `OnExiting` hook (draft rewritten at exit). |
| Costs and rules after a restore | **Fail**: the panel then shows "434 replaced, 290 modified, 318 issues" for a one-wall change. Fixed the same day, see below: now "1 removed", no issue. |
| Settings menu, voice | Tested before the merge (see HANDOFF); voice still needs a second player. |
| T52 terminal button | Not run: needs walking the character to the outpost terminal. |
| T51 plan transfer, presence labels | Not run: needs two clients. |

## Finding: entity IDs are not stable between sessions

The shipyard compares designs by entity ID (`ShipyardDiff`). Inside one session that works, because the editor's design and `InitialEditorDesign` come from the same load. A draft saved in one session and compared with a design loaded in another does not line up: same counts (375 items, 285 structures), but the IDs are given out again on every load and the order of entities changes between runs (crew and bots move items). The restore box also always says "the submarine changed since" for the same reason.

The draft itself is right (the restored design is the edited one). What is wrong is everything that compares it with the opened design: the cost panel, the rule check, and later the plan's diff and apply. The same problem was noted by T75 (round IDs against editor IDs) and is the "entity-ID mapping" follow-up of T71/T73. A fix: match entities between two designs by identifier and position (and container) before falling back to IDs, in `ShipyardDiff`, so every consumer gets it.

### Fix (same day): entities matched by content and position

`ShipyardEntityMatch` (`SharedSource/Shipyard/Diff/`) pairs the entities of two designs. Designs of the same session (90% of the shared IDs are the same kind at the same position, or fewer than 20 shared IDs) keep the old ID matching. Otherwise: same content (without IDs, references through already paired entities), propagation through ID references (a paired component pairs the wires it links to, a paired container its contents), same identifier and position, same ID and kind, same position (replaced). `ShipyardDiff` compares paired entities without their own ID and with ID references translated (`linked`, `<link w>`, `disconnectedwires`, `linkedtoN`, `ladders`, `gap`, `contained`, `originallinkedto`); the rule checks and the draft restore use the same matching, so the cost panel and the issue list are right after a restore.

Tests: the Power, Pipe, PathFinding and 10,000-light fixtures with every ID renumbered and the entities reordered give no change; one removed wall, one rewired wire and one new wrench give exactly that change or issue. The 10,000-entity design takes about 2 s; a real submarine (about 700 entities) well under that.

### Replay in game, and a second fix: restore replays the edits only

Replayed on `d46062a5` (one back wall deleted, `shipyard close`, game restarted, Restore). The matching worked: "0 replaced" instead of 434. But the panel showed "7 removed, 9 modified" and 6 issues (`Pump.IsOn` and `LightComponent.IsOn` changed on the engine, three small pumps, the docking hatch and a switch). These were real: the draft held the whole design of the earlier run, so restoring it also brought back that run's pump and light states and items the crew had since moved or used.

`ShipyardDraft.Rebase(opened)` now replays only the draft's own edits (its base to its design) on the design opened now. Removed entities are removed, modified ones take the draft's element under the opened entity's ID, added ones get free IDs, and ID references are rewritten (references to entities that are gone are dropped). An edit whose part is gone is skipped, and the box says how many. An added entity the opened design already has (same kind, identifier and place, not in the base) is not added twice. "Worth offering" is now "the replay changes the opened design". The box says "only your edits are replayed" instead of "replaces the design".

| Check (after the second fix) | Result |
|-------|--------|
| Draft written when the game closes with the editor open | Pass (`OnExiting`). |
| Restore after a restart | Pass: "0 added, 1 removed, 0 replaced, 0 modified", issues (0), structures 285 to 284, computed in 295 ms. |
| Discard | Pass: the draft is renamed `.discarded`. |

Tests: replaying on a later round (IDs renumbered, one item's state changed) gives only the removed wall and keeps the round's state; replaying on the same round gives the draft; added entities get unique IDs and their `linked` and `contained` references follow; an edit of a part that is gone is skipped. 342 tests pass.

## Smaller findings

- With the round's opening NPC conversation on screen, typing in the console after `shipyard close` did not reach the console (even after clicking its input box). Not investigated; autorun was used instead.
- The cost panel's open question from its report (refund for removing parts the submarine came with) is still open for the owner.
