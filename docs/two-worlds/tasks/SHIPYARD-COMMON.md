# Shipyard (T70-T72): common design notes

Read `WAVE2-COMMON.md` first.

## The feature

In the campaign, the crew will edit their submarine with the real submarine editor, at an outpost, while the round goes on (that is what the "two worlds" work enables). An edit session produces a **new design** of the submarine (a `.sub` XML). Between the current design and the new design:
- the crew sees what the changes cost (T70);
- changes can be planned even when they are not affordable yet, then paid, built, applied to the campaign save, cancelled or rolled back (T71);
- the new design is checked for problems before it can be applied (T72).

Rules decided by the player community owner (non-negotiable):
- Refunds are **never punitive**: everything paid through the shipyard is refunded **100%** when a plan is cancelled or rolled back.
- Removing an **original** part of the submarine (one that was not paid through the shipyard) gives **no money** (anti-exploit: otherwise players could sell the hull they got for free).

## Code rules for T70-T72

- Pure C# logic, **no dependency on game state**: no prefabs, no `Entity`, no `GameMain`, no `WorldContext`, no content files, no static mutable state. Input is `System.Xml.Linq.XElement` (the root `<Submarine>` element of a .sub file) and small interfaces that the game will implement later (prices, wallet, power data).
- Namespace `Barotrauma.Shipyard`. Code in `Barotrauma/BarotraumaShared/SharedSource/Shipyard/<YourFolder>/`. `#nullable enable`. Public API documented with `<summary>` comments.
- Tests in `Barotrauma/BarotraumaTest/Shipyard/`, using `Server::Barotrauma.Shipyard...` types (`extern alias Server;` at the top of the test file). Sample submarines: `ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub)` (see `ShipyardFixtures.cs`, do not modify it; build modified designs with `ShipyardFixtures.Clone` and `XElement` edits in your tests).
- No UI, no localization lookups: return codes and data; the UI will come later.

## The .sub format (what you need)

Root `<Submarine name=".." price=".." dimensions=".." ...>`, then one child element per entity, each with a unique `ID` attribute (ushort):
- `<Item identifier="reactor1" ID="1" rect="x,y,w,h" ...>` with child elements for its components (`<Reactor .../>`, `<ConnectionPanel>` holding `<input name="..">`/`<output name="..">` with `<link w="<wire item ID>"/>` children, `<Wire nodes="x;y;x;y"/>` on wire items, `<DockingPort .../>`, `<Door .../>`...).
- `<Structure identifier="ff_x_wall" ID="2" rect=".." .../>` (walls, decorations).
- `<Hull ID="20" rect=".." .../>`, `<Gap ID="33" horizontal="true" rect=".." .../>`, `<WayPoint ID="27" x=".." y=".." spawn="Human|Path|Cargo|..." .../>`, possibly `<LinkedSubmarine .../>`.
- `rect` is `x,y,width,height` with y pointing **up** (top-left corner is (x, y), the rectangle extends down to y - height).
Open a fixture to look: `zcat "Barotrauma/BarotraumaShared/LocalMods/[DebugOnlyTest]PowerTestSub/PowerTestSub.sub" | head -c 4000`.
