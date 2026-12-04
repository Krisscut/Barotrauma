# Barotrauma: two simultaneous worlds for multiplayer editing

Feasibility study, 4 December 2026. Translated from the French original, which was written before the work started. For what was actually done, see `../HANDOFF.md` and `../reports/`.
Code studied: `FakeFishGames/Barotrauma`, commit `f2e2ea8` (2 Dec 2026, with the Home & Harbor DLC).

## Goal

During a multiplayer campaign round, one or more players open the game's submarine editor on a **plan** of the submarine and edit it together. Meanwhile the round goes on for everyone, including them: their character stays in the world and the network stays in sync. The changes are applied later, through the plan, queue and construction system described elsewhere.

## 1. The problem: the game assumes a single world

The editor and the game share the same global state (`static` fields):

| Global state | References | Files |
|---|---|---|
| `GameMain.GameSession` | 1085 | 207 |
| `Character.Controlled` | 764 | 131 |
| `Level.Loaded` | 574 | 121 |
| `Submarine.MainSub` | 394 | 98 |
| `Character.CharacterList` | 200 | 93 |
| `Item.ItemList` | 150 | 75 |
| `GameMain.LightManager` | 114 | 23 |
| `GameMain.World` (Farseer physics) | 91 | 23 |
| `Entity.FindEntityByID` (ID directory) | 79 | 52 |
| `Submarine.Loaded` | 77 | 47 |
| `MapEntity.MapEntityList` | 64 | 18 |
| `Hull.HullList` | 58 | 35 |
| `WayPoint.WayPointList` | 56 | 29 |

There are also about **60 other world-related static collections**, among them `Gap.GapList`, `Structure.WallList`, `Powered.Grids`, `PhysicsBody.List`, `Ragdoll.list`, `AITarget.List`, `Sonar.SonarList`, `Door.doorList`, `DockingPort.list`, `Ladder.List`, `WifiComponent.list`, `ConvexHull.HullLists`, `RoundSound`, the sub-lists of `Item` (`_repairableItems`, `_containerItems`, etc.) and `Hull.EntityGrids`.

The raw inventory of static collections in the Map, Items, Characters, Physics, Networking and GameSession folders has 129 lines. Some are caches or prefabs, unrelated to the world.

There are also **184 checks of the active screen, in 57 files**, for example `Screen.Selected == GameMain.SubEditorScreen`, `IsSubEditor()` or `Screen.Selected == GameMain.GameScreen`. Entity code and the network client behave differently depending on the screen shown.

## 2. The chosen approach: a swappable "world context"

Rewriting more than 1,000 call sites to pass the world as a parameter is not realistic. Instead:

1. Create a `WorldContext` class that **holds all world-related state**: ID directory, entity lists, physics world, `MainSub`, `Level`, `Controlled`, light manager, power grids, etc.
2. **Turn each static field into a property** that returns the matching part of the current context:
   ```csharp
   // before
   public static readonly List<Item> ItemList = new List<Item>();
   // after
   public static List<Item> ItemList => WorldContext.Current.Items;
   ```
   In C#, `Item.ItemList` is written the same way for a field and for a property. **The 1,000+ call sites stay unchanged.** I checked that none of them passes these lists as `ref` or `out`, and none assigns them a new value. Either case would have blocked the conversion.
3. The main loop **switches context** around each piece of work:
   ```text
   Frame:
     WorldContext.Current = gameWorld   → GameScreen.Update(), Client.Update() (network)
     WorldContext.Current = editorWorld → SubEditorScreen.Update(), sync of editing commands
     Drawing: the context of the screen shown (the editor, for the player who edits)
   ```
4. Checks of the active screen become **checks of the context**: `IsSubEditor()` checks `WorldContext.Current.IsEditor`, and the network client checks "I am in the round" instead of "the game screen is shown".

What this gives directly:
- **No more ID conflicts.** Each world has its own directory.
- **No more physics collisions, and no interference with AI, water or lights.** Each world has its own physics and its own lists, so bots never see the objects of the plan.
- **The editor stays the game's own.** It runs in its context as in single player.

### What stays shared or is still to decide

| Element | Proposed decision |
|---|---|
| `GameMain.GameSession` (1085 refs) | **Shared**: it is the campaign. Much entity code behaves differently when the session is null, and the editor runs without a session today. To check: return `null` in the editor context, or add an explicit check. |
| Prefabs, content, settings | Shared, they do not depend on the world. |
| GUI, input, camera | Shared, but only the screen shown receives input. The character of the player who edits no longer receives input in the game world. |
| `Character.Controlled` | One per context: `null` in the editor's world. |
| Round sounds, particles | One set per context, or muted in the editor. |
| Static scratch caches (`Explosion.damages`, `tempOverlappingItems`, etc.) | Can stay shared, since they are only used during one call. To check case by case. |

## 3. Hard points found

1. **Background threads.**
   - `LightManager` starts a raycast thread (`rayCastThread`, `LightManager.cs:96`). This thread reads the global lists. If the current context changes on the main thread, it would read the wrong world. It needs a reference to its own context, or `Current` must be per thread (`[ThreadStatic]` / `AsyncLocal`), with the thread bound to its context when created.
   - Physics can run in a separate thread (`RUN_PHYSICS_IN_SEPARATE_THREAD`, `GameScreen.cs:79`). It is a compile-time option, off by default: leave it off.
   - Preview generation (`SubmarinePreview`) in a background task: to check.
2. **References that cross from one world to the other.** Objects that keep a static list in memory, and callbacks (events, coroutines) set up in one context but run in the other. **Coroutines** (`CoroutineManager`) will have to remember the context they were created in.
3. **The network.** Messages from the server concern the game world. `Client.Update()` and message reading must always run in the game context. The screen checks of `GameClient.cs` must also be fixed (line 568 `SendIngameUpdate`, line 2053, etc.).
4. **The server side.** For the server to be authoritative, it also needs a "plan" context and a way to apply commands. But the editing commands (`SubEditorCommands.cs`) only exist in client code, mixed with UI. They would have to move to shared code.
5. **The editor's test mode.** It creates a `GameSession`, then sets it back to `null` (`SubEditorScreen.cs:1232-1257`). It must run in a **third context**, local, without touching the campaign session.
6. **`Submarine.Unload()`.** It clears the global lists. With contexts, it must only clear the current context. That is good news, since it is exactly what we want.

## 4. Editing together in this model

- **Every action already goes through `SubEditorScreen.StoreCommand(Command)`** (line 5827, 25 calls on the client). We intercept it and send a **serialized version** of the command.
- **IDs are assigned deterministically.** The code always takes the first free ID (`Entity.FindFreeId`). If every client applies **the same commands in the same order**, set by the server, they get the same IDs. So the server numbers the commands, and each client applies them in that order (lockstep replication).
- **Serializing commands.** Today they hold direct references to entities. These must be translated into IDs. For additions and deletions, the entities' XML can be sent: `AddOrDeleteCommand` already clones and serializes to XML, wiring included.
- **Undo (Ctrl+Z) with several players.** An undo becomes a new inverse command, broadcast like the others, and each player only undoes their own actions.
- **Actions that do not go through `StoreCommand`** (some wiring or hull-drawing gestures): to be listed.

## 5. Non-technical constraints

- **Licence (`EULA.txt`).** Modifying the game is allowed, for non-commercial use and as a mod. It may only be distributed to people who already own the game, with a clear notice that it is modified. **Bypassing Steam or the protections is forbidden**: the DLC ownership check must be kept.
- **It is a fork, not a plugin.** Harmony cannot turn a static field into a property. Rewriting the bytecode of every affected method would be possible but very fragile. Consequence: every player and the server must install the modified build; no automatic download through the Workshop.
- **Game updates.** The conversion mostly touches **declarations**, about 80 fields in a few dozen files, plus the main loop, the network client and the screen checks. Call sites do not change, which reduces conflicts at each update. But any new static field added by the developers must be spotted and moved into the context. An **automatic test** that lists the static fields of world types and fails when a new one appears makes this manageable.
- **Contributing the change upstream.** The repository accepts contributions (`CONTRIBUTING.md`). Isolating the editor's world is worth having on its own: the editor's test mode would benefit too. If it were merged into the official game, the maintenance would disappear.

## 6. Proposed work plan

> The detailed split into tasks for subagent sessions is in **`task-plan.md`**. The table below sums it up.

| Step | Content | Success criterion |
|---|---|---|
| **0. Environment** | Fork, branch, .NET SDK install, build of the Linux server and Linux client | The unmodified game builds |
| **1. ID directory and main lists** | `WorldContext` holding `Entity.dictionary`, `MapEntityList`, `ItemList`, `HullList`, `GapList`, `WallList`, `WayPointList`, `Submarine.loaded` and `MainSub`. One context only, no behaviour change. | Builds, the game works as before |
| **2. The rest of the world state** | Physics (`GameMain.World`), `Level.Loaded`, `Controlled`, lights, power grids, other collections. Automatic test that detects static fields. | Builds, the test passes |
| **3. Two contexts in single player** | Open the editor in a second context during a single player game. The loop updates both. | The game goes on in the background while editing |
| **4. Multiplayer, one editor** | Fix the screen checks of the network client, and handle network messages in the game context | One client edits while the others play, with no desync |
| **5. Editing together** | Command serialization, order set by the server, per-player Ctrl+Z | Two clients edit the same plan |
| **6. Shipyard integration** | Plan, costs, queue, full refunds, test mode in a third context | Full loop in a campaign |

Steps 1 and 2 are **refactorings with no behaviour change**. They can be checked by building and with the existing tests (`BarotraumaTest`). Steps 3 and later need in-game tests by humans.
