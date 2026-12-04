# Wave 4: common instructions (read before your task card)

Repository: Barotrauma source (C#, .NET 8), modified "two worlds" fork. Read first:
1. `docs/two-worlds/conventions.md`
2. `docs/two-worlds/reports/T40.md`: **how the in-round editor works** (mandatory)
3. `Barotrauma/BarotraumaClient/ClientSource/Shipyard/ShipyardSession.cs`, and `Barotrauma/BarotraumaShared/SharedSource/Map/WorldContext/WorldContext*.cs` (especially `WorldContext.Mode.cs`)
4. Your task card `docs/two-worlds/tasks/<task>.md`

Since wave 4, the console command `shipyard` opens the submarine editor during a single player round. The round keeps running in its own world (the default world, `ShipyardSession.Active.GameContext`) while the editor runs in another world (`EditorContext`). Each frame, the round's world is updated and not drawn, then the editor's world is updated and drawn.

## Strict rules

- **No behavior change when no shipyard session is open.** Everything you add must only have an effect while `ShipyardSession.Active != null`, or in worlds other than the default one. The original game, the main-menu submarine editor and multiplayer must behave exactly as before.
- Only touch the files allowed by your scope file `docs/two-worlds/scopes/<task>.txt`. If you need another file, stop and explain in your report.
- No reformatting, no renaming, no unrelated changes. Keep line endings and BOM (`file <path>`). New files: CRLF, starting with `// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.` Mark changed lines with `// MODIFIED (two worlds): <why>`.
- New static fields: the guard test `StaticWorldStateTests` requires every static field to be classified. Append a line to `docs/two-worlds/static-inventory.csv` for each new static field (same format as the last lines of that file), and avoid new statics when an instance member works.
- Do not touch DLC ownership checks or Steam/DRM code.
- Do not run the game (there is no display or content here). You validate by building and by reasoning; the user plays the checklist at the end of the wave.

## Validation (mandatory before finishing)

Several agents build on this machine at the same time and memory is limited: **always** set `VERIFY_MAXCPU=1`.
```bash
VERIFY_MAXCPU=1 scripts/two-worlds/verify.sh --base tw-wave4-base --scope docs/two-worlds/scopes/<task>.txt
```
All steps must be `OK` (run in the foreground with a 40-minute timeout). If a compiler process is killed (exit code 137, out of memory), wait a minute and rerun. Then commit on your branch with a message starting `two-worlds <task>:` (do not push, merge, switch branch or change git config).

## Report `docs/two-worlds/reports/<task>.md`

What you changed and why, what the user must check in the game (it will go into the playtest checklist), risks and open questions. Your final reply: the same in a few lines, plus the verify.sh summary lines.
