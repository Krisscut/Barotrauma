# Barotrauma "two worlds": task plan

Translated from the French original, written on 4 December 2026 before the work started. It completes `feasibility-and-plan.md`. For what was actually done (tasks added along the way, such as T25, T29 and T44, and decisions taken), see `../HANDOFF.md` and `../reports/`.

This document splits the project into **independent, checkable tasks** for Sonnet subagent sessions. The orchestrating session runs them and validates each delivery.

---

## 1. Splitting rules

1. **One task = one set of files.** Two tasks running in parallel never touch the same file. If that cannot be avoided, they run one after the other.
2. **`WorldContext` is a `partial` class.** Each task adds **its own file** (`WorldContext.Items.cs`, `WorldContext.Characters.cs`…). No more conflicts on the central file.
3. **Waves 1 to 3 change no behaviour.** They can be checked without playing: build, tests, automatic analysis. In-game tests only start at wave 4.
4. **Design tasks stay with the orchestrator.** Context API, threads, network protocol: the orchestrator does them or writes their specification. Tasks given to Sonnet are **mechanical or well specified**.
5. **Each task delivers a branch and a report**: what was done, each ambiguous case and the decision taken, open questions. **When in doubt, the session stops and says so** instead of guessing.
6. **Pure functions start early.** Cost computation, plan state machine, automatic checks: they do not depend on the fork and can progress in parallel from the start.

## 2. Repository layout and validation

- **Repository:** fork of `FakeFishGames/Barotrauma` on the owner's GitHub.
- **Integration branch:** `two-worlds/main`. Only the orchestrator merges into it.
- **One branch per task:** `two-worlds/T13-item-lists`, etc., created from the current state of `two-worlds/main`.
- **Launch:** one session per task (Sonnet model), on the integration branch, with the **task card** as instructions.
- **Validation by the orchestrator**, in this order:
  1. **Scope check** (script): `git diff --name-only` only contains the files the card allows.
  2. **Build** of the Linux server, the Linux client and the DLC (Linux).
  3. **Tests**: the existing tests (`BarotraumaTest`), plus the global-variables test (T02).
  4. **Diff review**: no behaviour change, no reformatting, no renaming outside the card.
  5. **Task-specific checks**, listed in its card.
  6. **Merge** into `two-worlds/main`, then launch of the tasks that depended on it.
- **If validation fails:** back to the same session with the list of problems, or direct fix if it is minor.
- **Human checkpoints:** after waves 4, 5 and 6, the owner runs an in-game test session with a checklist provided by the orchestrator.

### Task card template

```
ID / Title
Goal             : one sentence
Context          : sections of feasibility-and-plan.md to read, decisions already taken
Depends on       : IDs merged before starting
Allowed files    : list or patterns; everything else is forbidden
Forbidden        : changing behaviour, reformatting, renaming, touching files outside the list
Steps            : precise list
Criteria         : builds (scripts/two-worlds/verify.sh), tests pass, + task-specific criteria
Deliverable      : branch two-worlds/<ID>-<slug> + section in docs/two-worlds/reports/<ID>.md
When in doubt    : stop, write the question in the report, push what is done
```

---

## 3. The tasks

Sizes: **S** small, **M** medium, **L** large. **Orch.** = done by the orchestrator. **Sonnet** = can be given to a session.

### Wave 0: foundation (in series, Orch. except T03)

| ID | Task | Who | Size | Deliverable / criterion |
|---|---|---|---|---|
| **T00** | Environment: .NET SDK install script, `scripts/verify.sh` (build of Linux server, client and DLC + tests + scope check), baseline measurement (build time, warnings) | Orch. | S | The unmodified game builds and the tests pass with a single script |
| **T01** | `WorldContext` skeleton: `partial` class, `Current`, `Default`, `using (WorldContext.Enter(ctx))`, `Kind` (Game / Editor / Test). For now, `Kind` is **derived from the active screen**, which guarantees no change. Plus `docs/two-worlds/conventions.md`. | Orch. | S | Builds, nothing changes |
| **T02** | "World global variables" test: it lists by reflection the static fields of the relevant types and fails on any field **not classified** in `docs/two-worlds/static-inventory.csv` | Orch. | S | The test passes on the current code |
| **T03** | **Inventory and classification** of all static variables in the Map, Items, Characters, Physics, Networking, GameSession, Screens and GameMain folders. Categories: world / scratch cache / prefab-content / global UI / settings. One justification per line, and the task that will handle it. **No code changed.** | Sonnet | M | Complete `static-inventory.csv`; the orchestrator checks a sample |

T03 can run **at the same time** as T00 to T02. T02 uses its result.

### Wave 1: move the world state into the context (in parallel, Sonnet)

For all these tasks: **only one context exists**, no call site is changed. Each static field becomes a property that returns `WorldContext.Current.X`, and the fields are added in the task's `WorldContext.<Domain>.cs` file. Common criterion: builds, tests pass, the fields handled go from "world, not handled" to "in the context" in the inventory.

| ID | Scope | Main files | Size |
|---|---|---|---|
| **T10** | ID directory: `Entity.dictionary`, `FindFreeId`, `FindFreeIdBlock` | `Map/Entity.cs` | S |
| **T11** | Map entities: `MapEntity.MapEntityList`, `Structure.WallList`, `Hull.HullList`, `Hull.EntityGrids`, `Gap.GapList`, `WayPoint.WayPointList` | `Map/MapEntity.cs`, `Structure.cs`, `Hull.cs`, `Gap.cs`, `WayPoint.cs` (shared) | M |
| **T12** | Items: `Item.ItemList` and its sub-lists (`_repairableItems`, `_containerItems`, `_sonarVisibleItems`…), `itemsWithPendingConditionUpdates` | `Items/Item.cs` (shared) | M |
| **T13** | Item component lists: `Ladder.List`, `Door.doorList`, `DockingPort.list`, `Sonar.SonarList`, `WifiComponent.list`, `ElectricalDischarger.list`, `Powered.poweredList`/`Grids`/`ChangedConnections`, `PowerTransfer.recipientsToRefresh`, `LightComponent.ActivePlantLightSources`, `Turret.projectiles` | `Items/Components/**` | M |
| **T14** | Characters: `Character.CharacterList`, `Ragdoll.list`, `AITarget.List`, `BallastFloraBehavior._entityList`, `Character.Controlled` (client) | `Characters/**`, `Map/Creatures/BallastFloraBehavior.cs` | M |
| **T15** | Submarines and level: `Submarine.loaded`, `MainSub`, `MainSubs`, `visibleEntities`, `visibleSubs`, `checkSubmarineBorders`, `Level.Loaded` | `Map/Submarine.cs` (shared and client), `Map/Levels/Level.cs` | M |
| **T16** | Physics and `GameMain` singletons: `GameMain.World`, `LightManager`, `ParticleManager` (client and server), `PhysicsBody.list`/`activeBodyList` | `GameMain.cs` (client, server), `Physics/PhysicsBody.cs` | M |
| **T17** | Client-side rendering: `ConvexHull.HullLists`, `RoundSound` (`roundSounds`, `roundSoundByPath`), internal state of `LightManager` **without touching `GameMain.cs`** | `Map/Lights/**`, `Map/RoundSound.cs` | M |

Note: `Submarine.MainSub` is used 394 times, but T15 only changes its declaration. The amount of work does not depend on the number of uses.

### Wave 2: make several contexts live (in series or with little parallelism)

| ID | Task | Who | Size | Criterion |
|---|---|---|---|---|
| **T20** | Per-context unloading: `Submarine.Unload`, `Entity.RemoveAll` and the like only clear the current context. `WorldContext.Dispose` releases everything, physics included. | Sonnet (spec by Orch.) | M | Unit test: create two contexts, load a submarine in each, unload one, the other stays intact |
| **T21** | Threads: `Current` per thread, falling back to `Default`. The `LightManager` raycast thread is bound to its context. Review of the `SubmarinePreview` background tasks. | Orch. | M | Review + test: the thread reads the right context |
| **T22** | Coroutines: `CoroutineHandle` remembers the context it was created in and runs in it | Sonnet | S | Unit test with two contexts |
| **T23** | Audit of static scratch caches (`Explosion.damages`, `tempOverlappingItems`, `Holdable`, `RepairTool`…): confirm they do not outlive the call. Fix the ones that are a problem. | Sonnet | S | Line-by-line report + updated inventory |
| **T24** | End-to-end test **without UI**: load two submarines in two contexts, step the simulation of one, check the other did not move (IDs, positions, water) | Sonnet | M | Passing test in `BarotraumaTest` |

### Wave 3: replace "which screen?" checks with "which context?" checks (in parallel, Sonnet)

There are 184 checks in 57 files. **Each check is classified first**:
- (a) it is about **the UI shown**: kept;
- (b) it is about **the mode of the world** (editing or playing): replaced by `WorldContext.Current.Kind`.

Each task's report contains the classification table. Since `Kind` is still derived from the screen (T01), **behaviour does not change**.

| ID | Group of files | Checks |
|---|---|---|
| **T30** | Client-side items: `Inventory.cs`, `Item.cs`, `CharacterInventory.cs`, `Connection.cs`, `Wire.cs`, `Turret.cs`, `ItemContainer.cs`, `ConnectionPanel.cs`, `CustomInterface.cs`, `ItemLabel.cs`, `PowerDistributor.cs` | ~45 |
| **T31** | Shared items and map: `Item.cs`, `ItemComponent.cs`, `Holdable.cs`, `Pickable.cs`, `ItemContainer.cs`, `ConnectionPanel.cs`, `Wire.cs`, `Controller.cs`, `Terminal.cs`, `Hull.cs`, `Gap.cs`, `WayPoint.cs`, `Submarine.cs`, `LinkedSubmarine.cs`, `ItemAssemblyPrefab.cs` | ~33 |
| **T32** | Characters, UI and sound: `Character.cs` (shared and client), `CharacterHUD.cs`, `GUI.cs`, `GUITextBox.cs`, `ChatBox.cs`, `SoundPlayer.cs`, `Camera.cs`, `CameraTransition.cs`, `HintManager.cs`, `EventManager.cs`, `LightSource.cs`, and on the client `MapEntity.cs`, `Hull.cs`, `Gap.cs`, `Structure.cs`, `WayPoint.cs`, `SerializableEntityEditor.cs` | ~50 |
| **T33** | Debug consoles: `DebugConsole.cs` (client, server, shared) | 25 |
| **T34** | Network and campaign: `GameClient.cs`, `ChatMessage.cs`, `P2PClientPeer.cs`, `MultiPlayerCampaign.cs` (client), `MultiPlayerCampaignSetupUI.cs`, `VoipServer.cs`, `GameSession.cs`, `AchievementManager.cs`. **This is the most sensitive group:** here, "game screen" often means "I am in the round". Classification by Sonnet, decisions validated by the orchestrator. | ~20 |

The 5 checks in `SubEditorScreen.cs` and the 2 in `GameMain.cs` stay with the orchestrator (wave 4).

### Wave 4: two contexts in single player (first human checkpoint)

| ID | Task | Who | Size |
|---|---|---|---|
| **T40** | Main loop: update the game context, then the editor's. Only draw the active screen. `Kind` becomes a **real property of the context**, no longer derived from the screen. Debug command `shipyard` to open the editor during a single player game. | Orch. | L |
| **T41** | Input and camera: the character no longer receives input while editing, each context has its camera, clean return to the game | Sonnet | M |
| **T42** | Editor test mode in a temporary **third context**, without touching `GameMain.GameSession` (`SubEditorScreen.TestSubmarine`) | Sonnet | M |
| **T43** | In-game single player test checklist + diagnostic log (active context, number of entities per context) | Sonnet | S |

**Checkpoint:** the owner plays single player, opens the editor in the middle of a game, edits, tests, comes back. The game went on normally.

### Wave 5: multiplayer with a single editor (second human checkpoint)

| ID | Task | Who | Size |
|---|---|---|---|
| **T50** | Network client: reading messages and sending updates **always in the game context**. "Send game updates" depends on "I am in the round", no longer on the screen. | Orch. | M |
| **T51** | The server stores the plan in the campaign save and transfers it: sends the XML to the editing client, receives the saves, checks permissions | Sonnet (spec by Orch.) | M |
| **T52** | "Shipyard" terminal: an in-game interaction that opens the editor on the plan. ManageCampaign permission to validate. | Sonnet | M |

**Checkpoint:** with two or three players, one edits, the others play, and nobody desyncs.

### Wave 6: editing together (third human checkpoint)

**Architecture decision (Orch.):** at first, the server **numbers and relays** the commands without applying them itself. Each client applies them in the order received, which gives the same IDs everywhere. A designated client sends a snapshot of the plan at each save. The server becomes authoritative later, only if needed.

| ID | Task | Who | Size |
|---|---|---|---|
| **T60** | Split `SubEditorCommands.cs` into **one file per command**. Purely mechanical: it allows T61 to run in parallel. | Sonnet | S |
| **T61a** | Serialization of `TransformCommand` and `TransformToolCommand` (references → IDs) | Sonnet | M |
| **T61b** | Serialization of `PropertyCommand` | Sonnet | M |
| **T61c** | Serialization of `AddOrDeleteCommand`, `InventoryPlaceCommand` and `InventoryMoveCommand` (through XML, wiring included) | Sonnet | L |
| **T62** | Protocol: numbering by the server, application queue on the client, **state hash** every N commands to detect a desync and resend a full snapshot | Orch. | L |
| **T63** | Inventory of the editing actions that **do not** go through `StoreCommand` (wiring, hull drawing…) and their conversion into commands | Sonnet | M |
| **T64** | Per-player undo (Ctrl+Z): an undo becomes a broadcast inverse command | Sonnet | M |
| **T65** | Presence: other players' cursors and selections, lock on the object being changed | Sonnet | M |

### Wave 7: shipyard integration

| ID | Task | Who | Size | Can start |
|---|---|---|---|---|
| **T70** | **Cost** of the difference between two submarine XMLs (items added or removed, wall and hull area). Pure function + tests. Full refund of what was paid at the shipyard. | Sonnet | M | **From wave 0** |
| **T71** | **Plan state machine** (draft → validated → under construction → applied, plus cancellation), storage in the save, receipts for the full refund. Pure function + tests. | Sonnet | M | **From wave 0** |
| **T72** | **Automatic checks** on the XML: buoyancy and ballast, power balance, unconnected wires, doors and airlocks, hull holes, docking port alignment. Pure functions + tests. | Sonnet | L | **From wave 0** |
| **T73** | Applying the plan: replacement in `OwnedSubmarines`, transfer of items, keeping the old version and rollback with a 100% refund | Sonnet (spec by Orch.) | M | After wave 5 |
| **T74** | UI: cost panel in the editor, queue, catalogue limited to the items unlocked by the DLC research. Lists `ShipyardRules` issues with a "remove the forbidden items" button. Price provider: build price ≥ sell price and deconstruction value (see `balance-rules.md`) | Sonnet | L | After waves 4 and 7 (T70, T71) |
| **T75** | Balance rules in the editor during a shipyard session: hide loose pick-up items from the entity list, refuse new items in containers, copy/paste without contents or upgrades, read-only editor-only properties; `LockedPropertyChanged` and item-swap checks with a game-side property policy. Spec: `design/balance-rules.md` | Sonnet (spec by Orch.) | M | After wave 4 |

---

## 4. Possible parallelism

```
Wave 0: T00 → T01 → T02            (Orch., in series)
        T03                        (Sonnet, in parallel)
        T70, T71, T72              (Sonnet, in parallel, independent of the fork)
Wave 1: T10…T17                    (up to 8 sessions in parallel)
Wave 2: T20, T22, T23 in parallel; T21 (Orch.); T24 after T20
Wave 3: T30…T34                    (5 sessions in parallel)
Wave 4: T40 (Orch.) → T41, T42, T43 in parallel      → human test
Wave 5: T50 (Orch.) → T51, T52 in parallel           → human test
Wave 6: T60 → T61a/b/c in parallel; T62 (Orch.); T63, T64, T65 → human test
Wave 7: T73, T74, T75
```

At the peak, **8 sessions run in parallel** (wave 1). There are **6 orchestrator tasks**: T00 to T02, T21, T40, T50 and T62, plus the specifications of T20, T51 and T73.

## 5. Prerequisites

1. **A fork on the owner's GitHub**, writable from the sessions.
2. **An environment** with the .NET SDK and NuGet access to build.
3. **The owner's agreement to run Sonnet sessions in parallel.** Each session has a cost, and wave 1 uses up to 8.

## 6. Limits of the orchestration

- A session that finishes without error **does not always report back**. Check their state regularly.
- The orchestrator builds and tests, but **cannot play**. The human checkpoints of waves 4 to 6 are essential.
- A green automatic validation does not guarantee there is no subtle bug. That is why waves 1 to 3 are **strictly behaviour-preserving**: any difference there is a bug, easy to spot in review.
