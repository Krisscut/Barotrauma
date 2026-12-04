# Wave 2: common instructions (read before your task card)

Repository: Barotrauma source (C#, .NET 8), modified "two worlds" fork. Read first:
1. `docs/two-worlds/conventions.md`
2. `Barotrauma/BarotraumaShared/SharedSource/Map/WorldContext/WorldContext.cs` and the other `WorldContext.*.cs` partial files (shared, client, server)
3. Your task card `docs/two-worlds/tasks/<task>.md`

Wave 1 moved every static "world" field into `WorldContext` (static accessors such as `Item.ItemList` now redirect to `WorldContext.Current`). Wave 2 makes several contexts actually usable side by side, and starts the shipyard logic (pure, testable code with no game dependency).

## Strict rules

- **No behavior change for the running game.** Only `WorldContext.Default` is used by the game. New code may only be reached from new APIs and tests.
- Only touch the files allowed by your scope file `docs/two-worlds/scopes/<task>.txt`. If you need another file, stop and explain in your report.
- No reformatting, no renaming, no unrelated changes. Keep the existing line endings and BOM of files you edit (check with `file <path>`). New files: CRLF line endings.
- New files start with: `// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.`
- Do not touch DLC ownership checks or Steam/DRM code.
- Tests: xunit + FluentAssertions in `Barotrauma/BarotraumaTest/`. The test project references both the client and the server assemblies with extern aliases (`extern alias Client;` / `extern alias Server;`, see `StaticWorldStateTests.cs`). Shared code exists in both: use `Server::Barotrauma...` types unless you need client code (the server types avoid loading textures). Tests must not need the game's `Content/` folder (it is not in the repository).
- Tests must be deterministic and must not change `WorldContext.Default` state (use your own contexts via `using (WorldContext.Enter(ctx))`), because xunit runs test classes in parallel.

## Validation (mandatory before finishing)

```bash
cd <your worktree root>
scripts/two-worlds/verify.sh --base tw-wave2-base --scope docs/two-worlds/scopes/<task>.txt
```
It must end with every step `OK`. It builds the server, the client, the DLC and runs the tests: it takes 10 to 20 minutes, so run it in the foreground with a long timeout (up to 30 minutes) and do not run it more often than needed (use `--no-tests` while iterating on compile errors, and `dotnet test Barotrauma/BarotraumaTest/LinuxTest.csproj -c Release /p:Platform=x64 --no-build --filter "FullyQualifiedName~<YourTests>"` after one build to iterate on your tests). Then commit your work on your current branch with a message starting with `two-worlds <task>:` (do not push, do not merge, do not switch branch). Git identity is already configured: do not change it.

## Report

Write `docs/two-worlds/reports/<task>.md` (it is in your scope): what you did, design decisions, anything suspicious you noticed, and open questions. Commit it with your work. Your final reply must summarize the same in a few lines and state the verify.sh result.
