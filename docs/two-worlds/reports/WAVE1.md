# Wave 1 summary (orchestrator)

All 68 statics classified as `world` in `static-inventory.csv` now live in `WorldContext`
(one partial file per domain) and are reached through static properties with their original
name, type and accessibility. No call site was changed.

| Task | Domain | Statics | Notes |
|---|---|---|---|
| T10 | Entity ID registry | 4 | `creationCounterMutex` still usable in `lock` |
| T11 | Map entity lists | 8 | |
| T12 | Item lists | 11 | |
| T13 | Item component registries | 12 | |
| T14 | Characters | 7 | |
| T15 | Submarines, level | 8 | |
| T16 | Physics world, light/particle managers, physics bodies | 5 | `GameMain.World` lazy creation kept |
| T17 | Client rendering | 4 | light ray-cast thread may read `ConvexHull.HullLists`: see T21 |
| T18 | Per-round state | 9 | `AchievementManager.RoundData` made `internal` (was private) |

Validation of the integrated branch: Linux server, client, DLC server and client build;
53/53 tests pass, including `StaticWorldStateTests` (no unclassified static, no moved static
reintroduced). `ClientServerTests.TestLidgren` is excluded: it needs game content not in the repo.

Known points for wave 2:
- Background threads (light ray casts, `SubmarinePreview` tasks) see `WorldContext.Default`
  because `Current` is thread-static: correct while only one context exists (T21).
- `WorldContext.Current` is a thread-static read on every access: measure before optimizing.
