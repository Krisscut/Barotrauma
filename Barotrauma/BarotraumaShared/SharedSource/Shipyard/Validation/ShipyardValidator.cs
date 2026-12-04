// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// Checks a new submarine design (root element of a .sub file) before it can be applied to the campaign submarine.
    /// Pure XML logic: no prefab, entity or world dependency. Never throws on malformed data.
    /// </summary>
    public static class ShipyardValidator
    {
        /// <summary>A rectangle as saved in .sub files: top-left corner (y up) and size.</summary>
        private readonly record struct SubRect(int X, int Y, int Width, int Height)
        {
            /// <summary>Inclusive containment, like <c>Submarine.RectContains(rect, point, inclusive: true)</c>.</summary>
            public bool Contains(int x, int y) => x >= X && x <= X + Width && y <= Y && y >= Y - Height;
            public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{X},{Y},{Width},{Height}");
        }

        /// <summary>
        /// Runs all checks. <paramref name="currentDesign"/> enables the docking port checks,
        /// <paramref name="power"/> enables the power check. Result is ordered by code, then first entity ID, then detail.
        /// </summary>
        public static IReadOnlyList<ShipyardIssue> Validate(XElement newDesign, XElement? currentDesign, IShipyardPowerData? power)
        {
            var issues = new List<ShipyardIssue>();
            if (newDesign == null) { return issues; }
            issues.AddRange(CheckHulls(newDesign));
            issues.AddRange(CheckHumanSpawnPoint(newDesign));
            issues.AddRange(CheckDanglingWires(newDesign));
            if (currentDesign != null) { issues.AddRange(CheckDockingPorts(newDesign, currentDesign)); }
            issues.AddRange(CheckLeaks(newDesign));
            if (power != null) { issues.AddRange(CheckPower(newDesign, power)); }

            return issues
                .OrderBy(i => i.Code)
                .ThenBy(i => i.EntityIds.Count > 0 ? (int)i.EntityIds[0] : -1)
                .ThenBy(i => i.Detail, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary><see cref="ShipyardIssueCode.NoHull"/> (error): no Hull element.</summary>
        public static IEnumerable<ShipyardIssue> CheckHulls(XElement design)
        {
            if (!design.Elements().Any(e => e.Name.LocalName == "Hull"))
            {
                yield return new ShipyardIssue(ShipyardIssueCode.NoHull, ShipyardIssueSeverity.Error, Array.Empty<ushort>(), "The design has no hull.");
            }
        }

        /// <summary><see cref="ShipyardIssueCode.NoHumanSpawnPoint"/> (error): no WayPoint with spawn="Human".</summary>
        public static IEnumerable<ShipyardIssue> CheckHumanSpawnPoint(XElement design)
        {
            bool found = design.Elements().Any(e => e.Name.LocalName == "WayPoint" && HasSpawnType(e, "Human"));
            if (!found)
            {
                yield return new ShipyardIssue(ShipyardIssueCode.NoHumanSpawnPoint, ShipyardIssueSeverity.Error, Array.Empty<ushort>(), "The design has no human spawn point.");
            }
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.DanglingWire"/> (warning): a wire item referenced by fewer than 2 connection links
        /// (each link is one end), or a link to an ID that does not exist. A wire with no link and no nodes
        /// (a spare wire lying in a container) is not reported.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckDanglingWires(XElement design)
        {
            var allIds = new HashSet<ushort>();
            var wires = new Dictionary<ushort, XElement>();
            foreach (var e in design.Elements())
            {
                if (!TryGetId(e, out ushort id)) { continue; }
                allIds.Add(id);
                if (e.Name.LocalName == "Item" && e.Elements().Any(c => c.Name.LocalName == "Wire")) { wires[id] = e; }
            }

            var endCount = new Dictionary<ushort, int>();
            var issues = new List<ShipyardIssue>();
            foreach (var item in design.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                TryGetId(item, out ushort ownerId);
                foreach (var panel in item.Elements().Where(c => c.Name.LocalName == "ConnectionPanel"))
                {
                    foreach (var link in panel.Descendants().Where(d => d.Name.LocalName == "link"))
                    {
                        if (!TryParseUShort(link.Attribute("w")?.Value, out ushort wireId))
                        {
                            issues.Add(new ShipyardIssue(ShipyardIssueCode.DanglingWire, ShipyardIssueSeverity.Warning, new[] { ownerId },
                                $"A connection of item {ownerId} has a link without a valid wire ID."));
                            continue;
                        }
                        if (!allIds.Contains(wireId))
                        {
                            issues.Add(new ShipyardIssue(ShipyardIssueCode.DanglingWire, ShipyardIssueSeverity.Warning, new[] { ownerId, wireId },
                                $"A connection of item {ownerId} links to wire {wireId}, which does not exist."));
                            continue;
                        }
                        endCount[wireId] = endCount.GetValueOrDefault(wireId) + 1;
                    }
                }
            }

            foreach (var (wireId, wire) in wires)
            {
                int ends = endCount.GetValueOrDefault(wireId);
                if (ends >= 2) { continue; }
                bool hasNodes = wire.Elements().Where(c => c.Name.LocalName == "Wire")
                    .Any(w => !string.IsNullOrWhiteSpace((string?)w.Attribute("nodes")));
                if (ends == 0 && !hasNodes) { continue; }
                issues.Add(new ShipyardIssue(ShipyardIssueCode.DanglingWire, ShipyardIssueSeverity.Warning, new[] { wireId },
                    $"Wire {wireId} is connected at {ends} end(s) instead of 2."));
            }
            return issues;
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.DockingPortMoved"/> / <see cref="ShipyardIssueCode.DockingPortRemoved"/> (errors):
        /// an item with a DockingPort component in <paramref name="current"/> has another rect, or is missing, in <paramref name="newDesign"/>.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckDockingPorts(XElement newDesign, XElement current)
        {
            var newItems = new Dictionary<ushort, XElement>();
            foreach (var e in newDesign.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (TryGetId(e, out ushort id)) { newItems[id] = e; }
            }
            foreach (var port in current.Elements().Where(IsDockingPortItem))
            {
                if (!TryGetId(port, out ushort id)) { continue; }
                if (!newItems.TryGetValue(id, out var replacement) || !IsDockingPortItem(replacement))
                {
                    yield return new ShipyardIssue(ShipyardIssueCode.DockingPortRemoved, ShipyardIssueSeverity.Error, new[] { id },
                        $"Docking port {id} of the current design is missing in the new design.");
                    continue;
                }
                string oldRect = (string?)port.Attribute("rect") ?? "";
                string newRect = (string?)replacement.Attribute("rect") ?? "";
                bool same = TryParseRect(oldRect, out var a) && TryParseRect(newRect, out var b)
                    ? a == b
                    : string.Equals(oldRect.Trim(), newRect.Trim(), StringComparison.Ordinal);
                if (!same)
                {
                    yield return new ShipyardIssue(ShipyardIssueCode.DockingPortMoved, ShipyardIssueSeverity.Error, new[] { id },
                        $"Docking port {id} moved or was resized: rect '{oldRect}' became '{newRect}'.");
                }
            }
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.PossibleLeak"/> (warning). Approximation of <c>Gap.FindHulls</c>: the game probes one point
        /// on each side of the gap (1 unit outside the rect: left/right of the vertical middle for a horizontal gap, above/below
        /// the horizontal middle for a vertical one) and takes the hull whose rect contains it (inclusive). A gap whose probes
        /// find a hull on exactly one side opens to the outside. It is not reported when the gap is disabled, or belongs to a door:
        /// a door item lists the gap in its <c>linked</c> attribute, or (the door builds its own gap when none is linked)
        /// has the same rect as the gap. Hulls are taken from the XML only (no hidden or linked hull handling), and gaps that the game
        /// creates at runtime (broken walls) are not in the file. Open holes to the outside that are intended (a ladder shaft,
        /// an open-air hangar) are therefore warnings only.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckLeaks(XElement design)
        {
            var issues = new List<ShipyardIssue>();
            var hulls = new List<SubRect>();
            foreach (var h in design.Elements().Where(e => e.Name.LocalName == "Hull"))
            {
                if (TryParseRect((string?)h.Attribute("rect"), out var r)) { hulls.Add(r); }
                else { issues.Add(Malformed(h, "Hull has no valid rect")); }
            }

            var doorLinked = new HashSet<ushort>();
            var doorRects = new HashSet<SubRect>();
            foreach (var item in design.Elements().Where(e => e.Name.LocalName == "Item" && e.Elements().Any(c => c.Name.LocalName == "Door")))
            {
                foreach (var part in ((string?)item.Attribute("linked") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (TryParseUShort(part, out ushort linkedId)) { doorLinked.Add(linkedId); }
                }
                if (TryParseRect((string?)item.Attribute("rect"), out var dr)) { doorRects.Add(dr); }
            }

            foreach (var gap in design.Elements().Where(e => e.Name.LocalName == "Gap"))
            {
                if (string.Equals((string?)gap.Attribute("IsDisabled"), "true", StringComparison.OrdinalIgnoreCase)) { continue; }
                if (!TryParseRect((string?)gap.Attribute("rect"), out var r))
                {
                    issues.Add(Malformed(gap, "Gap has no valid rect"));
                    continue;
                }
                bool hasId = TryGetId(gap, out ushort id);
                if (hasId && doorLinked.Contains(id)) { continue; }
                if (doorRects.Contains(r)) { continue; }

                bool horizontal = r.Height > r.Width; // default of Gap.Load, overridden by the attribute
                string? hAttr = (string?)gap.Attribute("horizontal");
                if (hAttr != null) { horizontal = hAttr == "true"; }

                int ax, ay, bx, by;
                if (horizontal)
                {
                    ay = by = r.Y - r.Height / 2;
                    ax = r.X - 1;
                    bx = r.X + r.Width + 1;
                }
                else
                {
                    ax = bx = r.X + r.Width / 2;
                    ay = r.Y + 1;
                    by = r.Y - r.Height - 1;
                }
                bool sideA = hulls.Any(h => h.Contains(ax, ay));
                bool sideB = hulls.Any(h => h.Contains(bx, by));
                if (sideA != sideB)
                {
                    issues.Add(new ShipyardIssue(ShipyardIssueCode.PossibleLeak, ShipyardIssueSeverity.Warning,
                        hasId ? new[] { id } : Array.Empty<ushort>(),
                        $"Gap {(hasId ? id.ToString(CultureInfo.InvariantCulture) : "?")} (rect {r}) touches a hull on one side only and has no door."));
                }
            }
            return issues;
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.PowerDeficit"/> (warning): the sum of the consumption of all items
        /// is greater than the sum of their max output. Every Item element counts once, by identifier.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckPower(XElement design, IShipyardPowerData power)
        {
            double output = 0, consumption = 0;
            foreach (var item in design.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                string? identifier = (string?)item.Attribute("identifier");
                if (string.IsNullOrEmpty(identifier)) { continue; }
                float? o = power.GetMaxPowerOutput(identifier);
                float? c = power.GetPowerConsumption(identifier);
                if (o is float of && IsFinite(of)) { output += of; }
                if (c is float cf && IsFinite(cf)) { consumption += cf; }
            }
            if (consumption > output)
            {
                yield return new ShipyardIssue(ShipyardIssueCode.PowerDeficit, ShipyardIssueSeverity.Warning, Array.Empty<ushort>(),
                    string.Create(CultureInfo.InvariantCulture, $"Power consumption {consumption:0.##} is greater than max output {output:0.##}."));
            }
        }

        private static bool IsFinite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        private static ShipyardIssue Malformed(XElement e, string detail) =>
            new ShipyardIssue(ShipyardIssueCode.MalformedData, ShipyardIssueSeverity.Warning,
                TryGetId(e, out ushort id) ? new[] { id } : Array.Empty<ushort>(), detail + ".");

        private static bool HasSpawnType(XElement waypoint, string type)
        {
            // spawn can be a flag list in some versions ("Human|Path"), compare tokens.
            string value = (string?)waypoint.Attribute("spawn") ?? "";
            return value.Split(new[] { '|', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Any(t => string.Equals(t, type, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsDockingPortItem(XElement e) =>
            e.Name.LocalName == "Item" && e.Elements().Any(c => c.Name.LocalName == "DockingPort");

        private static bool TryGetId(XElement e, out ushort id) => TryParseUShort((string?)e.Attribute("ID"), out id);

        private static bool TryParseUShort(string? s, out ushort value) =>
            ushort.TryParse(s?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);

        private static bool TryParseRect(string? s, out SubRect rect)
        {
            rect = default;
            if (string.IsNullOrWhiteSpace(s)) { return false; }
            var parts = s.Split(',');
            if (parts.Length != 4) { return false; }
            var v = new int[4];
            for (int i = 0; i < 4; i++)
            {
                if (!int.TryParse(parts[i].Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v[i]))
                {
                    // the game writes ints, but tolerate decimals
                    if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || Math.Abs(d) > int.MaxValue) { return false; }
                    v[i] = (int)d;
                }
            }
            rect = new SubRect(v[0], v[1], v[2], v[3]);
            return true;
        }
    }
}
