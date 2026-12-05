# "Two worlds" fork: report, shipyard providers and prefab rules

> MODIFIED: this repository is a modified version of Barotrauma (© Undertow Games / FakeFish), for non-commercial use under the Barotrauma EULA. This file is not part of the original source.

Written 2026-12-05. Game-side implementations behind the pure shipyard logic, and the balance rules that need prefab data. Nothing is wired into the game yet: no caller creates these classes, so the game behaves as before.

## What changed

| File | Change |
|---|---|
| `SharedSource/Shipyard/Diff/ShipyardRecipes.cs` (new) | Pure: `ShipyardRecipe` record; `PerItem` (divide by output amount, round up, merge keys), `Cheapest`, `BuildMaterials` (recipe, else deconstruction output, else null). |
| `SharedSource/Shipyard/Game/PrefabMaterialProvider.cs` (new) | `IShipyardMaterialProvider` from `ItemPrefab` / `StructurePrefab`. Unlock predicate injected (`Func<Identifier, bool>`); `ForSessionCrew()` uses `GameSession.GetSessionCrewCharacters(Both)` and `Character.HasRecipeForItem`. `WallMaterial = "steel"`, `WallAreaPerMaterial = 8192`. |
| `SharedSource/Shipyard/Game/MaterialsOnlyPriceProvider.cs` (new) | `IShipyardPriceProvider` returning 0 everywhere. |
| `SharedSource/Shipyard/Rules/IShipyardPrefabPolicy.cs` (new) | `IsResourceOrCarried`, `IsLockedProperty`, `GetPrefabValue`. |
| `SharedSource/Shipyard/Game/PrefabRulesPolicy.cs` (new) | Game implementation of the policy (prefab XML + reflection on `[Serialize]`/`[Editable]`). Per-instance cache only, no static state. |
| `SharedSource/Shipyard/Rules/ShipyardRules.cs` | `Check(newDesign, currentDesign, IShipyardPrefabPolicy? prefabs = null)`; new `CheckItemSwaps` (always run), `CheckResources` and `CheckLockedProperties` (run only with a policy); public `ValuesEqual`. |
| `SharedSource/Shipyard/Validation/ShipyardIssue.cs` | Codes `ResourceAdded`, `LockedPropertyChanged`, `ItemSwapChanged` at the end of the enum. |
| `SharedSource/Serialization/Editable/ConditionallyEditable.cs` (original file) | Public read-only `OnlyInEditors` getter, marked `// MODIFIED (two worlds)`. No behaviour change. |
| `BarotraumaTest/Shipyard/ShipyardRecipesTests.cs`, `ShipyardPrefabRulesTests.cs` (new) | 42 tests: recipe choice with fakes, the three rules with a fake policy, and the game policy's reflection and XML parts (no game content needed). |
| `docs/two-worlds/design/balance-rules.md` | Status column and wall cost. |

No new static field (the static inventory is unchanged and `StaticWorldStateTests` passes).

## Choices

**Cheapest recipe.** Fewest total ingredient units per item, every material counted alike; ties go to fewer distinct ingredients, then to ordinal order of the ingredient list, so the result never depends on the prefab's recipe order. Material values are not compared: the shipyard has no material price list. Traitor-only recipes (`HideForNonTraitors`) are skipped. Skill requirements, fabricator type, `requiredmoney` and time are ignored.

**Locked recipes.** An item whose recipes all require an unlock nobody in the crew has is **unbuildable**, even if it has a deconstruction output: falling back to deconstruction would bypass the lock. The deconstruction output is only for items with no recipe at all.

**Deconstruction output.** All outputs are summed, even for `chooserandom` prefabs, so that building never costs less than what deconstructing can give back (no material conversion loop). Conditions and required deconstructors are ignored. An item with `<Deconstruct>` but no output is unbuildable.

**Walls.** Structures with a body cost one steel per 8192 px² (`ByArea`, rounded up, at least 1); structures with no body cost nothing (empty list). 8192 is a 256 px section of a 32 px thick wall. Measured on the vanilla .sub files (bodies from the structure prefabs): Dugong 41, Humpback 60, Typhon 112 bars, i.e. 1 100 to 3 100 mk at 28 mk a bar, 13 to 22% of the submarine's price. Unknown structure prefab: null.

**Resources from prefab data.** `Holdable attachable="true" reattachable="false"` (all ores, minerals and medical plants in vanilla: the game attaches them on spawn and they can never be re-attached) and an `ItemCatalogBlueprint` component (Home & Harbor `blueprint_*`, matched by XML element name: no DLC code referenced). Modded resources are covered without a list. The five carried items (`detonator`, `timeddetonator`, `ruinscanner`, `huskfigurine`, `partybanner`) have no distinguishing data (their prefabs look like a button; `traitormissionitem` is also on weapons), so they are a `switch` by identifier. `ResourceAdded` is only reported for new **attached** items not in a container: loose and contained ones are already `LooseItemAdded` / `ContentAdded`, so an item is reported once.

**Locked properties.** Locked = `[Serialize(..., IsPropertySaveable.Yes)]` + an `Editable` attribute, without `InGameEditable` and without `ConditionallyEditable(onlyInEditors: false)`, looked up by reflection on `Item` (element "Item") or on the `ItemComponent` type with the element's name (same lookup as `ItemComponent.Load`, without plugin types). Plus `healthmultiplier` on `<Item>` (saved by hand in `Item.Save`, prefab value 1). Examples now locked: `Reactor.MaxPowerOutput`, `Engine.MaxForce`, `PowerContainer.Capacity`, `Item.NonInteractable`, `Item.InvulnerableToDamage`, `Item.Tags`, `Item.SpriteColor`.
- Existing item: compared with the current design (component matched by name and position). A side missing the attribute counts as the prefab value.
- New item (or ID reused by another prefab): compared with the prefab value = the prefab config's attribute, else the `[Serialize]` default, formatted like `SerializeProperties` (float `G`, colours `r,g,b,a`...). `Item.Tags` uses the prefab's tags. Unknown prefab value (custom default, unsupported type): skipped for new items.
- Always allowed: `ID`, `identifier`, `name`, `rect`, `rotation`, `flippedx/y`, `linked`, `pendingswap`/`availableswaps` (own rule), `isoverride`, all `ItemLabel` attributes (labels; the properties exist on the client only), and `ShipyardDiff.IgnoredAttributes`. Wiring is in child elements of `ConnectionPanel`, which are not checked.
- Comparison (`ValuesEqual`): case-insensitive; lists of numbers with a 1e-4 relative tolerance ("10000" = "10000.0"); other lists as sets (tags are a hash set in `Item`).

**Item swaps.** `pendingswap` added, or changed to another prefab, is an error, on existing and new items. Cancelling a pending swap (attribute removed) is allowed. This check needs no prefab data, so it always runs in `Check`; existing call sites and tests are unaffected.

## Verification

- `dotnet build Barotrauma\BarotraumaServer\WindowsServer.csproj -c Release`: succeeds.
- `dotnet build Barotrauma\BarotraumaClient\WindowsClient.csproj -c Release -p:Platform=x64`: succeeds. Without `-p:Platform=x64` this worktree's client fails in `ClientSource/Sounds/OpenAL/Al.cs` (`OpenAlDll` undefined), a file this task does not touch: the same platform issue as the test build described in `AGENTS.md`.
- `dotnet test Barotrauma\BarotraumaTest\WindowsTest.csproj -c Release -p:Platform=x64 --filter "FullyQualifiedName!~TestLidgren"`: 174 passed, 0 failed (42 new).
- Not tested (needs game content, none in this worktree): `PrefabMaterialProvider` on real prefabs, `PrefabRulesPolicy.IsResourceOrCarried`/`GetPrefabValue` by identifier, and the locked-property rule on real vanilla saves.

## Open points

1. **False positives on real saves.** `LockedPropertyChanged` is an error and new items are compared with prefab values computed outside the game. Before wiring it in (T71/T73), run it over the vanilla .sub files (each item compared with its prefab: should give no issue) in a test with game content, or in game with a console command. Likely suspects: properties changed at load time by the item itself, `Item.Scale` (not a `[Serialize]` property, not checked), colours given as floats with rounding.
2. **Client-only properties.** Properties declared in client or server partial classes are only seen by that build (e.g. `ItemLabel.Text`, allowed explicitly). In multiplayer the server's view is the one that counts; a property locked only on the client would give different results. None found besides `ItemLabel`, not searched exhaustively.
3. **Cosmetic properties are locked** (`SpriteColor`, `Tags`, `NonInteractable`...). Strict but consistent with "only what a crew can change in game". `Tags` and `NonInteractable` must stay locked (they change game logic); `SpriteColor` could be allowed if the owner wants.
4. **Second component of the same type**: the prefab value of a new item's second `Reactor` (rare) is read from the first `Reactor` element of the prefab.
5. **Recipe unlock scope.** `ForSessionCrew` counts players and bots (like the fabricator in single player). In multiplayer the fabricator only counts bots plus the user; the shipyard has no single user, so any crew member's unlock counts. To confirm with the owner.
6. **Wall cost** 8192 px² per steel bar: to tune in a playtest (open question kept in the design doc).
7. **Catalogue (T74)** still has to hide resources, unbuildable items and `HideInMenus` prefabs from the editor's list; the rules only block the plan.
