# Wave 1: common instructions (read before your task card)

Repository: Barotrauma source (C#, .NET 8), modified "two worlds" fork. Read first:
1. `docs/two-worlds/conventions.md` (how to move a static into `WorldContext`: mandatory)
2. `Barotrauma/BarotraumaShared/SharedSource/Map/WorldContext/WorldContext.cs` (the context class)
3. `docs/two-worlds/static-inventory.csv` (lines whose `owner` column is your task ID)

## What to do

For every inventory line with `category=world` and `owner=<your task>`:
1. Add an instance member holding that state to `WorldContext`, in your own partial file:
   - shared state: `Barotrauma/BarotraumaShared/SharedSource/Map/WorldContext/WorldContext.<Domain>.cs`
   - client-only state (`side=client`): `Barotrauma/BarotraumaClient/ClientSource/Map/WorldContext/WorldContext.<Domain>.cs`
   - server-only state: `Barotrauma/BarotraumaServer/ServerSource/Map/WorldContext/WorldContext.<Domain>.cs`
   Name the members clearly (e.g. `Items`, `RepairableItems`). Keep the original initializer (type, capacity, comparer). Keep lazy initialization lazy.
   The member must be at least `internal` so the original class can reach it.
2. Replace the original static field with a static property of **the same name, type and accessibility**, redirecting to `WorldContext.Current.<Member>`. A non-readonly field gets a setter. A field that was only assigned inside its class may get a `private set`/setter with the original accessibility rules respected.
3. Add `// MODIFIED (two worlds): moved to WorldContext.<Domain>` on the line above.
4. Do **not** edit `docs/two-worlds/static-inventory.csv`: the orchestrator updates it when merging. List the moved members in your report instead.

## Strict rules

- **No behavior change.** Only one context exists; the game must behave exactly as before.
- **Do not edit call sites.** If something no longer compiles because of the change (`ref`/`out`/`Interlocked`/`lock` on a value type, struct mutation through a property, field initializer order...), find the smallest change inside the declaring file, and explain it in your report. If it requires touching another file, stop and report.
- Only touch the files listed in your scope file `docs/two-worlds/scopes/<task>.txt`.
- No reformatting, no renaming, no unrelated changes. Keep existing line endings (files use CRLF: check with `file <path>` and preserve them).
- New files start with: `// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.` and use `#nullable enable` only if the code you write is null-safe; otherwise match the original file's nullability context.
- Do not touch DLC ownership checks or Steam/DRM code.

## Validation (mandatory before finishing)

```bash
cd <repo root>
scripts/two-worlds/verify.sh --base two-worlds/main --scope docs/two-worlds/scopes/<task>.txt --no-tests
```
It must end with every step `OK`. A build takes several minutes; run it in the foreground with a long timeout (up to 20 minutes). If the build fails, fix and rerun. Then commit your work on your current branch with a message starting with `two-worlds <task>:` (do not push, do not merge, do not switch branch).

## Report

Write `docs/two-worlds/reports/<task>.md` (it is in your scope): members moved (old -> new), any non-trivial change and why, anything suspicious you noticed (e.g. code that caches one of these lists in another static, or threads reading them), and open questions. Commit it with your work. Your final reply must summarize the same in a few lines and state the verify.sh result.
