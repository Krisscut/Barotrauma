# "Two worlds" fork: handoff

Where the work stands and how to pick it up from another machine or session. Written 2026-12-04, when the work moved from a cloud session to the owner's computer.

## Goal

A fork of Barotrauma in which the campaign submarine can be edited with the real submarine editor **during a live round**, while the round (and, later, other players) keeps running. This is the "shipyard" for the Home & Harbor outpost:
- plans can be queued even when they are not affordable yet;
- changes can be tested before they are applied;
- applied changes go into the campaign save;
- refunds are never punitive: 100% of what was paid through the shipyard;
- removing original parts of the submarine gives no money (no buy-and-strip exploit).

How it works: all static "world" state (entities, hulls, characters, submarines, lights, sessions...) is read through `WorldContext.Current`, so several worlds can live in the same process: the round, the editor, a submarine test.

## Documents

| What | Where |
|---|---|
| Feasibility study and design | `docs/two-worlds/design/feasibility-and-plan.md` |
| Plan of all waves and tasks | `docs/two-worlds/design/task-plan.md` |
| Prior art: upstream PR #16938 and Workshop mod 3761719468 | `docs/two-worlds/design/prior-art.md` |
| Conventions (comments, licence notice, rules) | `docs/two-worlds/conventions.md` |
| Task cards given to the subagents | `docs/two-worlds/tasks/` (`WAVEn-COMMON.md` + `Tnn.md`) |
| Allowed files per task | `docs/two-worlds/scopes/` |
| Report of each task (what changed, open points) | `docs/two-worlds/reports/` |
| Inventory of every static field (required by a test) | `docs/two-worlds/static-inventory.csv` (raw dumps and guide in `inventory/`) |
| Tool that dumped the static fields from the built assemblies | `scripts/two-worlds/staticdump/` (`dotnet run -- <assembly.dll> <label>`) |
| Wave 4 playtest checklist | `docs/two-worlds/playtest/WAVE4-CHECKLIST.md` |
| Balance rules: the shipyard builds the backbone, never the supplies | `docs/two-worlds/design/balance-rules.md` |

## Status

Branch `two-worlds/main` on `origin` (Krisscut/Barotrauma). Waves 0 to 4 are done, build (client, server, both DLC projects) and pass the tests (105).

- **Waves 0-1**: `WorldContext`, static world state moved into it, static inventory and the guard test `StaticWorldStateTests`.
- **Wave 2**: threads, coroutines and deferred tasks keep the world they were created in; `WorldContext.Unload/Dispose`; isolation tests. Shipyard logic as pure, tested code: `SharedSource/Shipyard/Diff` (cost of a change), `Plans` (plan state machine and ledger, 100% refunds), `Validation` (design checks).
- **Wave 3**: "which screen?" checks replaced by "which world?" checks (`IsBeingEdited`, `IsBeingPlayed`), marked `// MODIFIED (two worlds): world check`.
- **Wave 4** (single player): console command `shipyard` opens the editor in its own world while the round keeps running in the background (`ClientSource/Shipyard/ShipyardSession.cs`); round input is blocked while editing; "Test" runs in a third world (`ShipyardTest.cs`); `shipyard status` diagnostics; `IsInEditorScreen` checks.

**Wave 4 playtest, first run (2026-12-04, Windows, computer use):** four bugs found and fixed (crash on open, light errors on close, dead editor toolbar, coroutine errors after a test), most of the checklist passes. Still to run: 7.6 (main menu from a test), 8.2-8.3 (normal round, multiplayer), afflictions and sounds, movement of the test crew. Details: `playtest/WAVE4-RESULTS.md`. Windows workflow and playtest shortcuts: `AGENTS.md` at the root.

**Combined playtest after the T75/T50 merge (2026-12-05):** one bug fixed (text input ran outside the editor world, so the entity filter ignored the T75 rules). T75 steps pass except 5 (not verified). Wave 4 7.6 and test crew movement pass. T50 with one hosting client: opening, no timeout after 2.5 min, round world untouched, editor closes itself on round end. Still to run: T50 steps that need a second client, Test in multiplayer. Details: `playtest/T75-T50-RESULTS.md`.

**Wave 5 merged, drafts (2026-12-05):** T51 (server plan, presence labels "In the shipyard" / "Testing a submarine" in the live round), T52 (terminal button) and the T74 cost panel are merged. Shipyard edits are kept as local drafts (`ClientSource/Shipyard/ShipyardDrafts.cs`, `SharedSource/Shipyard/Plans/ShipyardDraft.cs`) and offered for restore when the shipyard opens again; a restore replays only the draft's edits on the design opened now (`ShipyardDraft.Rebase`), so what the round changed since is kept. Entity IDs differ between sessions: `ShipyardEntityMatch` pairs entities by content, references and position when two designs do not share their ID space, and `ShipyardDiff`, the rules and the restore use it. Details: `playtest/WAVE5-MERGE-RESULTS.md`. Wave 7 started 2026-12-05: T73 (apply the plan, game-side storage) and the rest of T74 (catalogue, price check, issue list) run in their own sessions (branches `claude/tw-t73-apply-*`, `claude/tw-t74-catalogue-*`); wave 6 (T62 onwards) continues from the T52 session.

**Voice and playtest settings (2026-12-05):** while the editor is shown, the sound listener stays on the round's controlled character (`ShipyardSession.KeepsRoundListener`, `Camera.UpdateListener`), so voice chat and the round's sounds are heard as if the editor were closed; sending voice was already independent of the screen. Not verified with a second client; during a submarine test the test camera still moves the listener. A temporary settings window tunes what the entity list offers (`shipyard settings`, right-click hide/show in the editor, `shipyard_settings.xml`): see `design/balance-rules.md`, "Playtest settings". In parallel sessions: T51 (server stores the plan, "in the shipyard" label over the editing player), T52 (shipyard terminal), cost panel (part of T74).

**Balance rules (2026-12-04):** the shipyard builds the backbone (walls, machines, attached items, wiring), never the supplies (cabinet contents, loose tools, upgrades). `SharedSource/Shipyard/Rules/ShipyardRules.cs`: checks `ContentAdded`, `LooseItemAdded`, `UpgradeAdded` (errors), `StripAddedContents`, `RestoreSpawnFlags` (the editor clears `AlwaysContainedItemsSpawned`, which would respawn `SpawnWithIdOnce` contents). Anything a crew can fabricate (wires, wall-fixed devices...) may be placed with the editor but is paid with its recipe's materials: `Shipyard/Diff/ShipyardBill.cs`; the ledger takes them from a storage (outpost, or a dedicated cabinet) and refunds them 100% (`IShipyardStorage`, save format v2). Materials only for now (walls by area, no-recipe items by deconstruction output, `Unbuildable` otherwise); the money code stays for playtests and a possible mix. Pure, tested, not wired into the game yet. Remaining rules and where each is enforced: `design/balance-rules.md` (T73, T74, T75), with open questions for the owner.

## Next steps

1. **Playtest**: finish the steps not run yet (see `playtest/T75-T50-RESULTS.md`: T50 with two clients, Test in multiplayer, T75 step 5; `playtest/WAVE4-RESULTS.md`: 8.2, sounds, afflictions).
2. **Wave 5**, multiplayer with one editor:
   - T50: network client reads and sends always in the round's world (the (o) items of `reports/T34.md`);
   - T51: the server stores the plan in the campaign save and transfers it, with permissions;
   - T52: an in-game shipyard terminal that opens the editor on the plan (ManageCampaign to validate).
3. **Wave 6**, several editors: command replication (server numbers and relays, clients apply in order, state hash and full resync). Ideas worth borrowing from upstream PR #16938 and Workshop mod 3761719468: entity locks, cursors, permissions, full-resync fallback.
4. **Wave 7**: T73 (apply the plan to `OwnedSubmarines`, keep the old version, rollback with 100% refund; contents come from the live submarine, `RestoreSpawnFlags`), T74 (cost panel, queue, catalogue limited to DLC research, rule issues, price ≥ sell and deconstruction value) and T75 (balance rules inside the editor during a session, editor-only property lock). See `design/balance-rules.md`.

## Open points (details in the reports)

- Editor save writes a `.sub` file; nothing is applied to the campaign yet (wave 7).
- Sounds are muted while editing (original editor behaviour), so the round is silent.
- A campaign event that changes screen (end of round, death) while the editor or a test is open is not handled.
- GUI state shared between the round and a test: HintManager, ObjectiveManager, TabMenu, some message boxes.
- `GameScreen.GameTime` advances twice per frame during a test.
- `AfflictionPrefab` effects are reloaded from outside after a test (`GameSession.cs` was out of scope).
- `TaskPool` callback context, `async`/`await` scopes: only the known cases are handled.
- Performance cost of `WorldContext.Current` not measured.
- T24 (headless end-to-end test: step one of two worlds, check the other did not move) was not done. T20's isolation tests only cover loading and unloading.

## Rules

- **No behaviour change without a shipyard session.** Every new path must be identical to the original game when no session is open.
- Mark changed lines `// MODIFIED (two worlds): ...`; new files carry the "MODIFIED: two worlds fork" header (see `conventions.md`).
- Every new static field must be listed in `static-inventory.csv`, or `StaticWorldStateTests` fails.
- Do not touch DLC ownership checks, Steam or DRM (EULA).
- Never push to `upstream` (FakeFishGames). Its push URL is set to `no-push-to-upstream`; set the same on a new clone:
  `git remote set-url --push upstream no-push-to-upstream`.
- Commits use the identity `Krisscut <8125922+Krisscut@users.noreply.github.com>`.

## How the work was run

- One orchestrating session wrote the task cards, then gave each task to a subagent in its own worktree (`git worktree add ../wt/Tnn -b two-worlds/Tnn <base>`), reviewed the result and cherry-picked it onto `two-worlds/main`.
- Each wave started from a base commit. The local tags were not pushed; they are:
  `tw-wave2-base` 9f8c8fa7, `tw-wave3-base` 41ca6103, `tw-wave4-base` 9f3b3404.
  Recreate them with `git tag tw-wave4-base 9f3b3404` if needed.
- Validation: `scripts/two-worlds/verify.sh --base <ref> [--scope docs/two-worlds/scopes/Tnn.txt] [--no-tests] [--no-dlc]`. It checks the files changed against the scope, builds server, client and DLC, then runs the tests. `VERIFY_MAXCPU=N` limits MSBuild parallelism.
  - It uses the Linux project files (`LinuxClient.csproj`...). On Windows, run it from WSL or Git Bash, or build the `Windows*.csproj` files directly.
  - `ClientServerTests.TestLidgren` is excluded: it needs the game content from Steam.
- Pitfalls seen on a 4-CPU, 15 GB machine:
  - several builds in parallel ran out of memory (`csc` exit 137): build one at a time;
  - `dotnet test` sometimes hung inside MSBuild with no CPU use. What worked: kill the `dotnet`/`MSBuild`/`VBCSCompiler` processes, then
    `MSBUILDDISABLENODEREUSE=1 dotnet build Barotrauma/BarotraumaTest/LinuxTest.csproj -c Release /p:Platform=x64 --disable-build-servers`
    followed by `dotnet test ... --no-build`.

## Running the fork

1. Clone `Krisscut/Barotrauma`, check out `two-worlds/main`.
2. Build the client for your system, for example
   `dotnet build Barotrauma/BarotraumaClient/WindowsClient.csproj -c Release`.
3. Copy the `Content` folder of your Steam install of Barotrauma next to the built executable (the repository has no game content).
4. Start a single player round, open the console (F3), type `shipyard`.
