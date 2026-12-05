# "Two worlds" fork: shipyard balance rules

> MODIFIED: this repository is a modified version of Barotrauma (© Undertow Games / FakeFish), for non-commercial use under the Barotrauma EULA. This file is not part of the original source.

Written 2026-12-04. Status of each rule: **done** (pure check in `SharedSource/Shipyard/Rules/ShipyardRules.cs`, tested in `BarotraumaTest/Shipyard/ShipyardRulesTests.cs`) or **planned** (task named).

## Principle

The shipyard builds the **backbone** of the submarine: what a crew cannot do in a normal session. It never builds the **supplies**: what a crew makes at the fabricator, buys at a store or carries.

| Backbone: the shipyard may build it (priced by `ShipyardDiff`) | Supplies: the crew makes or buys them |
|---|---|
| Walls, hulls, gaps, doors, hatches, ladders, decorations | Contents of cabinets, lockers, crates, toolboxes |
| Installed machines: pumps, engines, reactors, junction boxes, fabricators, turrets, loaders, cabinets themselves | Reactor fuel, batteries in chargers, ammunition in loaders, oxygen tanks in shelves |
| Items attached to a wall (lamps, buttons, signal components) | Tools, weapons, diving suits, ID cards, medicine lying on the floor |
| Wiring between installed items | Spare wire in a container |
| Moving existing items, contents included | Upgrades (bought from the upgrade store) |

A plan whose design breaks a rule cannot be validated: every rule issue is an **error**, unlike the design warnings of `ShipyardValidator`.

"Existing" means: the current design has an entity with the same ID, the same element name and the same identifier. An ID reused for another prefab counts as new.

## Rules

| Code | Rule | Status |
|---|---|---|
| `ContentAdded` | A new item is inside a container (any item listed in an `ItemContainer`'s `contained` attribute, at any depth). Existing items moved from one container to another are allowed. `StripAddedContents` removes the new ones (nested ones too) and cleans the `contained` attributes. | done |
| `LooseItemAdded` | A new item (an existing loose item may be moved: owner's decision, 2026-12-04) has a pick-up component (`Pickable`, `Holdable`, `Wearable`, `IdCard`, `Throwable`, `MeleeWeapon`, `RangedWeapon`, `RepairTool`, `Sprayer`), is not attached (`Holdable attached="true"`) and is not contained. Wires and doors (`Door` derives from `Pickable` but saves as `<Door>`) are not reported. | done |
| `UpgradeAdded` | An `<Upgrade>` of an entity has a higher level than in the current design, or a new entity has one (a copy of an upgraded pump). The game's own `UpgradeManager.SanityCheckUpgrades` only corrects categories the campaign has bought (level 0 is skipped), so it is not enough. | done |
| Spawn flags | The editor clears `AlwaysContainedItemsSpawned` on load (`ItemContainer.Load`, "nothing can have spawned in the editor"). Applied as is, every `SpawnWithIdOnce` container would spawn its items again. `RestoreSpawnFlags` copies the flag back from the current design. Must be called by T73. | done (function), T73 calls it |
| Contents at apply time | The plan never carries contents. The design is a snapshot taken when the editor opened; the crew keeps using the real cabinets afterwards. When a plan is applied (T73), contents are taken from the **live** submarine, never from the plan. An item whose container was removed is dropped where the container stood (or put in a crate), never deleted. | planned, T73 |
| Editor-only properties | The editor's property panel shows `[Editable]` properties that cannot be changed in game: a reactor's `MaxPowerOutput`, an engine's `MaxForce`, a battery's `Capacity` (all saved in the .sub), and the item attribute `healthmultiplier`. Properties not saved (`IsPropertySaveable.No`, e.g. a pump's `MaxFlow`) reload from the prefab and need no rule. A plan may only change, on an existing item, the properties a crew can change in game (`InGameEditable`, connection panel, labels) plus position, rotation and flip. New items must keep their prefab values. Game-side policy `IShipyardPrefabPolicy` (`IsLockedProperty`, `GetPrefabValue`), implemented by `PrefabRulesPolicy` from the `[Serialize]`/`[Editable]` attributes (locked = saved, `Editable`, not `InGameEditable`, not `ConditionallyEditable(onlyInEditors: false)`; plus `healthmultiplier`). Rotation, flip, links, `ItemLabel` and runtime state are always allowed. Issue code `LockedPropertyChanged`. | done (rule, policy), T75 (read-only panel) |
| Item swaps | The editor can swap an item for another (`pendingswap`, `availableswaps`). Turret and machine swaps are sold by the upgrade store. A plan must not add or change `pendingswap`; replacing an item by another prefab is a `Replaced` change priced at full build price by `ShipyardDiff`. Cancelling a pending swap is allowed. Issue code `ItemSwapChanged`. | done |
| Detach and sell, deconstruct | An attached item built by the shipyard can be detached with a wrench, then sold or deconstructed. Items paid with their recipe are as safe as fabricated ones. For items paid in money, the price must be at least the best store sell price and the value of the deconstruction output, or the shipyard becomes a money printer. Constraint on the price provider (T74), checked by a test over all prefabs. | planned, T74 |
| Catalogue | Only prefabs the crew could otherwise get: no `HideInMenus`, no outpost-only or wreck-only items, no items locked behind DLC research the campaign has not done. | planned, T74 |
| Attached resources | Minerals, ores and medical plants (`diamond`, `uraniumore`, `fiberplant`...: 40+ prefabs) are attachable with `Reattachable="false"`: the game grows them on cave walls. Placed "attached" in the editor, they pass `LooseItemAdded` and the crew picks them. Same for the Home & Harbor `blueprint_*` catalogue items and items the crew carries more than installs (`detonator`, `timeddetonator`, `ruinscanner`, `huskfigurine`, `partybanner`). Attached new items are allowed only if the prefab is an installable device (allow list from the prefab: `Holdable Attachable="true"` and `Reattachable` not false, minus the carried ones above). `reattachable` is not saved in the .sub, so this needs the prefab: issue code `ResourceAdded`, through the same game-side policy as `LockedPropertyChanged` (`IsResourceOrCarried`). `PrefabRulesPolicy` reads it from prefab data (`Holdable attachable="true" reattachable="false"`, or an `ItemCatalogBlueprint` component); only the five carried items are listed by identifier. | done (rule, policy), T74 (catalogue hides them) |
| Materials | Everything a crew could fabricate is paid with the materials of its recipe, even when placed with the editor: wires, wall-fixed devices, fabricable machines (owner's decision, 2026-12-04). `ShipyardBill.Compute(diff, materials)` sums them per material for the Added and Replaced `<Item>` and `<Structure>` changes. Items with no recipe are paid with their deconstruction output, walls by area (`ShipyardBill.ByArea`: one steel per N square pixels, N to tune in playtests). An entity with no material cost at all is `Unbuildable` (error). Hulls, gaps and waypoints are not billed. Moving and rewiring cost nothing. The game-side `IShipyardMaterialProvider` picks the recipe (the cheapest one the crew has **unlocked**; skill requirements are ignored, the shipyard does the work), divides by the recipe's output amount, and gives tag ingredients as `tag:<tag>`. Spare wire in a container is still `ContentAdded`. Provider: `PrefabMaterialProvider` (cheapest = fewest ingredient units per item; only locked recipes = `Unbuildable`; deconstruction output in full, even `chooserandom`; walls one steel per 8192 px²). | done (bill, provider), T74 (panel) |
| Paying and refunds | `ShipyardLedger` stores the plan's materials. `StartConstruction` takes them all from an `IShipyardStorage`, or nothing (`NotEnoughMaterials`); `Cancel` and `Rollback` give 100% of them back, like money. Receipts record materials; save format version 2 (version 1 saves still load). The game's storage is the outpost's storage, or a dedicated cabinet if the crew configured one (owner's decision). | done (ledger), T73/T74 (storage, configuration) |
| First ammo box | A new turret loader built by the shipyard gets its first ammo box, as when the turret is bought (owner's decision, 2026-12-04). In vanilla that box comes from the purchase path only (`SwappableItem spawnwithid`, set on the loader's container when a swap is bought, `Item.cs` ~4700), not from the editor; T73 must spawn it once for each new item whose prefab has a `SwappableItem spawnwithid`. Containers with their own `SpawnWithId` already spawn their items on first load. | planned, T73 |
| Removing original parts | Gives no money (already in `ShipyardDiff`: `Removed` is never priced). Contents of a removed container go back to the crew (see "Contents at apply time"). | done (price), T73 (contents) |

## Where the rules are enforced

1. **In the editor, while a shipyard session is open** (T75, needs a playtest because it changes the editor):
   - the entity list hides items that would be `LooseItemAdded` (pick-up items that cannot be attached);
   - dragging a new item into a container is refused, with a message ("contents are made or bought by the crew");
   - existing contents can be moved, not duplicated: copy/paste of a container copies the container only;
   - upgrades are not copied with copy/paste;
   - locked properties are read-only in the property panel.
   Nothing of this changes without a shipyard session (the main-menu editor keeps every vanilla feature).
2. **When the plan is validated** (T71's draft → validated step): `ShipyardRules.Check(newDesign, currentDesign)`; any issue blocks. The cost panel (T74) lists them with a "Remove the forbidden items" button that calls `StripAddedContents`.
3. **When the plan is applied** (T73): `RestoreSpawnFlags`, contents from the live submarine, then the checks again on the final design (the live submarine may have changed since the plan was validated).

The editor layer is for comfort; the validation and apply layers are what count (in multiplayer the server runs them, a modified client cannot skip them).

## Playtest settings (temporary)

To find and fix list issues in game, what the editor's entity list offers can be tuned while a shipyard session is open (`ClientSource/Shipyard/ShipyardSettingsMenu.cs`, pure logic and tests in `SharedSource/Shipyard/Settings/ShipyardSettings.cs`):

- `shipyard settings` in the console, or "Shipyard settings..." in the editor's right-click menu, opens a window: hide loose items (on by default), hidden categories, always-hidden and always-shown items (with Remove).
- Right-click an entry of the entity list, or placed entities, for "Shipyard: hide ... from the list", "always show ..." and "reset ...".
- Saved in `shipyard_settings.xml` next to the game (per machine, not per campaign or server). Always shown wins, then always hidden, then hidden categories, then the loose-item setting.
- Only the list changes: `ShipyardRules` still reports a loose item placed through "always show". Once the lists are settled, the result should move into the prefab policy (T74) and this tool can go.

## Items fixed to a wall

Items with `Holdable Attachable="true"` in their prefab: a crew fabricates them, then attaches them with a screwdriver or wrench. 124 prefabs in vanilla plus Home & Harbor, in four groups:

| Group | Examples | Shipyard |
|---|---|---|
| Controls and displays | `button`, `switch`, `lever`, `terminal`, `textdisplay`, `emergencysiren`, `alarmbuzzer`, H&H `turretcontrolpanel` | build, paid with the recipe's materials |
| Signal components and sensors | `andcomponent`, `relaycomponent`, `memorycomponent`, `delaycomponent`, `oscillator`, `wificomponent`, `lightcomponent`, `circuitbox`, `motiondetector`, `waterdetector`, `oxygendetector`, `smokedetector` | build, paid with the recipe's materials |
| Fittings | `smallplanter`, `largeplanter`, `growlight`, `makeshiftshelf`, `portablepump`, H&H `hydroponicplanter`, `oxygendispenser`, `ranchingfence`, `foodtrough` | build, paid with the recipe's materials |
| Resources and carried items | ores and minerals, medical plants, H&H `blueprint_*`, `detonator`, `ruinscanner`, `huskfigurine`, `partybanner` | never (see "Attached resources") |

Lamps, junction boxes, pumps, cabinets and the like are not in this list: they are machines with no pick-up component, always built by the shipyard.

The editor is there to make placing them easier; the crew still pays what fabricating them would cost.

## Money

Materials only for now (owner's decision, 2026-12-04). The money code stays, for playtests and a possible mix later: `ShipyardDiff` and its `IShipyardPriceProvider` still compute a money price, and the ledger still charges and refunds money. The game's price provider (`MaterialsOnlyPriceProvider`) returns 0 until a mix is decided (for example a labour fee, or money for what has no material cost instead of `Unbuildable`).

## Open questions for the owner

- **Wall cost**: how many square pixels per steel bar (`ByArea`)? Set to 8192 (`PrefabMaterialProvider.WallAreaPerMaterial`: 3 bars for a 512×48 wall piece, 40 to 110 bars for the walls of a vanilla submarine); to tune in a playtest against vanilla prices.

## Owner's decisions (2026-12-04)

- Wiring and everything else a crew can fabricate is paid with its recipe's materials, even when placed with the editor (revised the same day: wiring was first said to be free).
- Wall-fixed devices may be placed with the editor, to make placing them easier, and are paid with their recipe's materials.
- Existing loose items may be moved in the editor.
- A new turret loader gets its first ammo box.
- Materials come from the outpost's storage, or from a dedicated cabinet if the crew configured one. Refunds give the materials back.
- Recipes: only the ones the crew has unlocked; skill requirements are ignored for the shipyard.
- Materials only: walls by area, items with no recipe by their deconstruction output, money price 0. The money code is kept for playtests and a possible mix.
