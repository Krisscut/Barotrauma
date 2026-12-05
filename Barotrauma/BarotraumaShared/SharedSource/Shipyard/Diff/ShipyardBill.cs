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
    /// An amount of one material. <paramref name="Key"/> is an item identifier ("copper") or, when a recipe accepts any item
    /// with a tag, "tag:" followed by the tag ("tag:wire"). Keys are compared case-insensitively.
    /// </summary>
    public sealed record ShipyardMaterial(string Key, int Amount);

    /// <summary>Materials used by <see cref="ShipyardBill"/>. The game implements it from the prefabs.</summary>
    public interface IShipyardMaterialProvider
    {
        /// <summary>
        /// Materials needed to build one of this entity (an &lt;Item&gt; or &lt;Structure&gt; element of the new design):
        /// for an item, the recipe the crew would use at a fabricator (the cheapest unlocked one, rounded up when a recipe makes
        /// several items), else its deconstruction output; for a wall, <see cref="ShipyardBill.ByArea"/>.
        /// Empty when building it costs nothing (decorative structures with no body, if so decided).
        /// Null when the shipyard cannot build it: there is no way to pay for it. Amounts are never negative.
        /// </summary>
        IReadOnlyList<ShipyardMaterial>? GetBuildMaterials(XElement entity);
    }

    /// <summary>The materials a plan costs: one line per built entity, and the totals.</summary>
    /// <param name="Change">The change (Added or Replaced) the materials are for.</param>
    /// <param name="Materials">Materials of one entity; empty when <see cref="IsBuildable"/> is false.</param>
    /// <param name="IsBuildable">False when the shipyard cannot build the entity (no recipe, no deconstruction output): the plan cannot be validated.</param>
    public sealed record ShipyardBillLine(ShipyardChange Change, IReadOnlyList<ShipyardMaterial> Materials, bool IsBuildable);

    /// <summary>
    /// What a plan costs. The shipyard is paid in materials only, never in money (owner's decision, 2026-12-04): items with the
    /// materials of their recipe (or of their deconstruction output), walls by area. Only &lt;Item&gt; and &lt;Structure&gt;
    /// elements are billed; hulls, gaps and waypoints are not physical and cost nothing.
    /// Removed and modified (moved, rewired) entities cost nothing. Pure logic: no game state.
    /// </summary>
    public sealed class ShipyardBill
    {
        private ShipyardBill(IReadOnlyList<ShipyardBillLine> lines, IReadOnlyList<ShipyardMaterial> totals)
        {
            Lines = lines;
            Totals = totals;
        }

        /// <summary>One line per Added or Replaced change, in the order of the diff.</summary>
        public IReadOnlyList<ShipyardBillLine> Lines { get; }

        /// <summary>The sum per material key (first spelling kept), ordered by key.</summary>
        public IReadOnlyList<ShipyardMaterial> Totals { get; }

        /// <summary>True if the plan needs no materials.</summary>
        public bool IsEmpty => Totals.Count == 0;

        /// <summary>The entities the shipyard cannot build. The plan cannot be validated while this is not empty.</summary>
        public IReadOnlyList<ShipyardBillLine> Unbuildable => Lines.Where(l => !l.IsBuildable).ToList();

        /// <summary>One <see cref="ShipyardIssueCode.Unbuildable"/> error per entity in <see cref="Unbuildable"/>, to show with the rule issues.</summary>
        public IReadOnlyList<ShipyardIssue> Issues => Unbuildable
            .Select(l => new ShipyardIssue(ShipyardIssueCode.Unbuildable, ShipyardIssueSeverity.Error, new[] { l.Change.Id },
                $"The shipyard cannot build {l.Change.ElementName} {l.Change.Id} ({l.Change.Identifier}): it has no material cost."))
            .ToList();

        /// <summary>
        /// Materials of a wall: <paramref name="unitsPerMaterial"/> square pixels of its rect (width × height) cost one
        /// <paramref name="key"/>, rounded up, at least one. Null when the rect is missing or malformed.
        /// </summary>
        public static IReadOnlyList<ShipyardMaterial>? ByArea(XElement structure, string key, int unitsPerMaterial)
        {
            if (structure == null) { throw new ArgumentNullException(nameof(structure)); }
            if (string.IsNullOrWhiteSpace(key)) { throw new ArgumentException("A material needs a key.", nameof(key)); }
            if (unitsPerMaterial <= 0) { throw new ArgumentOutOfRangeException(nameof(unitsPerMaterial)); }
            string[] parts = ((string?)structure.Attribute("rect") ?? "").Split(',');
            if (parts.Length != 4
                || !int.TryParse(parts[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int width)
                || !int.TryParse(parts[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int height)
                || width <= 0 || height <= 0)
            {
                return null;
            }
            long area = (long)width * height;
            long amount = Math.Max(1, (area + unitsPerMaterial - 1) / unitsPerMaterial);
            return new[] { new ShipyardMaterial(key, (int)Math.Min(amount, int.MaxValue)) };
        }

        /// <exception cref="InvalidOperationException">The provider returned a negative amount.</exception>
        public static ShipyardBill Compute(ShipyardDiff diff, IShipyardMaterialProvider materials)
        {
            if (diff == null) { throw new ArgumentNullException(nameof(diff)); }
            if (materials == null) { throw new ArgumentNullException(nameof(materials)); }

            var lines = new List<ShipyardBillLine>();
            var totals = new Dictionary<string, (string Key, long Amount)>(StringComparer.OrdinalIgnoreCase);
            foreach (var change in diff.Changes)
            {
                if (change.Kind is not (ShipyardChangeKind.Added or ShipyardChangeKind.Replaced) || change.After == null) { continue; }
                if (change.ElementName is not ("Item" or "Structure")) { continue; }
                var recipe = materials.GetBuildMaterials(change.After);
                if (recipe == null)
                {
                    lines.Add(new ShipyardBillLine(change, Array.Empty<ShipyardMaterial>(), IsBuildable: false));
                    continue;
                }
                foreach (var m in recipe)
                {
                    if (m.Amount < 0)
                    {
                        throw new InvalidOperationException($"The material provider returned a negative amount ({m.Amount} {m.Key}) for entity {change.Id} ({change.Identifier}).");
                    }
                    if (m.Amount == 0) { continue; }
                    totals[m.Key] = totals.TryGetValue(m.Key, out var t) ? (t.Key, t.Amount + m.Amount) : (m.Key, m.Amount);
                }
                lines.Add(new ShipyardBillLine(change, recipe.Where(m => m.Amount > 0).ToList(), IsBuildable: true));
            }
            var totalList = totals.Values
                .OrderBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
                .Select(t => new ShipyardMaterial(t.Key, (int)Math.Min(t.Amount, int.MaxValue)))
                .ToList();
            return new ShipyardBill(lines, totalList);
        }
    }
}
