# Classifying the static fields (task T03)

Goal: the game will support several simultaneous "worlds" (a running round and a submarine-editor world, each with its own entities, physics, level...). All world state will move into a `WorldContext` object, and static accessors will redirect to `WorldContext.Current`. This inventory tells us which static fields are world state and which are not.

Input: `raw-partNN.csv`, one static field (or auto-property backing field) per line, extracted by reflection from the compiled client (`Barotrauma.dll`) and server (`DedicatedServer.dll`). The `side` column says where it exists: client, server or both.

Source code: `/home/user/barotrauma/Barotrauma/BarotraumaShared/SharedSource`, `.../BarotraumaClient/ClientSource`, `.../BarotraumaServer/ServerSource`. Grep the declaring type and member to read the declaration and how it is used.

## Output

Write `classified-partNN.csv` next to the input, with the same columns plus three more:

`namespace;declaringType;member;fieldType;readonly;kind;visibility;side;category;owner;note`

Keep every input line, in the same order. Use `;` as separator and never put `;` inside the note.

## Categories

| category | Meaning | Examples |
|---|---|---|
| `world` | State that belongs to ONE world and must exist once per world: entity lists/registries, physics, loaded level, loaded submarines, per-world managers, grids, caches whose content refers to entities of a world and survives between calls. | `Item.ItemList`, `Hull.HullList`, `Entity.dictionary`, `GameMain.World`, `Level.Loaded`, `Powered.Grids`, `Submarine.MainSub` |
| `scratch` | Temporary buffer reused inside a single method call and cleared/overwritten before each use. Safe to share between worlds as long as the code is single-threaded. | `Explosion.damages`, `Holdable.tempOverlappingItems` |
| `content` | Prefabs, loaded content, constants, lookup tables built from content or code, identifiers, reflection caches. Same for every world. | `Tags.*`, `ItemPrefab.Prefabs`, `INetSerializableStruct.CachedVariables` |
| `ui` | Client user interface, input, HUD, GUI styles, menus, screens' own UI state that is not world state. | `GUIStyle.*`, `PlayerInput.*`, `HUDLayoutSettings.*` |
| `editor` | State of the submarine editor itself (selection, clipboard, undo stack, editing HUD). Belongs to whoever edits, not to the game round. | `MapEntity.SelectedList`, `MapEntity.CopiedList`, `SubEditorScreen.Commands` |
| `process` | Process-wide services and configuration: settings, networking, Steam, logging, debug console, game session/campaign, plugin loader, file system, timing, random. Same for every world. | `GameMain.GameSession`, `GameSettings.*`, `SteamManager.*`, `NetConfig.*` |
| `unsure` | You cannot decide with confidence. Explain why in the note. | |

Guidance for borderline cases:
- A list that entities add themselves to in their constructor and remove themselves from in `Remove()` is `world`.
- A per-entity-type registry (e.g. `Door.doorList`, `Ladder.List`) is `world`.
- A static "currently controlled/selected/focused" pointer to a world entity: `world` if it refers to an entity of the round (`Character.Controlled`), `editor` if it is editor selection.
- `GameMain.GameSession` (the campaign) is `process`: it is shared between worlds by design.
- Rendering managers holding world objects (lights, particles, convex hulls, round sounds) are `world`.
- A cache keyed by entities (e.g. `Dictionary<Hull, float>`) is `world` if it survives between calls, `scratch` if it is cleared at the start of the method that uses it.
- Prefer `unsure` to a guess.

## Owner (who will move it into the context)

For `world` lines only, set `owner` to one of these task IDs (leave it empty otherwise):

| owner | Scope |
|---|---|
| `T10` | `Entity` ID registry (`Entity.dictionary`, ID allocation) |
| `T11` | `MapEntity`, `Structure`, `Hull`, `Gap`, `WayPoint` lists and grids |
| `T12` | `Item` lists and item sub-lists, item update lists |
| `T13` | Item component registries (`Items.Components.*`: doors, ladders, docking ports, sonar, wifi, power grids...) |
| `T14` | Characters, ragdolls, AI targets, ballast flora, `Character.Controlled` |
| `T15` | `Submarine` (loaded subs, main sub, visible entities...), `Level` |
| `T16` | `GameMain` singletons (physics world, light manager, particle manager), `PhysicsBody` lists |
| `T17` | Client rendering internals: `Lights.*`, `ConvexHull`, `RoundSound` (not `GameMain`) |
| `TX` | World state that fits none of the above: explain in the note |

## Note

One short sentence: why this category (e.g. "entities add themselves in ctor, removed in Remove()", "cleared at start of ApplyExplosionForces"). Mandatory for `world`, `scratch` and `unsure`. Optional otherwise.

## Rules

- Do not modify any source file. Only write your output CSV and, at the end, a short summary.
- Do not run builds.
- Final summary: counts per category, the list of `world` lines, and the list of `unsure` lines with their reason.
