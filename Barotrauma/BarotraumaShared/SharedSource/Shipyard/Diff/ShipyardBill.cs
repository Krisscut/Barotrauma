// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// An amount of one material. <paramref name="Key"/> is an item identifier ("copper") or, when a recipe accepts any item
    /// with a tag, "tag:" followed by the tag ("tag:wire"). Keys are compared case-insensitively.
    /// </summary>
    public sealed record ShipyardMaterial(string Key, int Amount);

    /// <summary>Materials used by <see cref="ShipyardBill"/>. The game implements it from the fabrication recipes.</summary>
    public interface IShipyardMaterialProvider
    {
        /// <summary>
        /// Materials needed to build one of this entity (an &lt;Item&gt; element of the new design), from the recipe the crew
        /// would use at a fabricator (rounded up when a recipe makes several items). Null when the entity has no recipe:
        /// it is then paid in money only (walls, hulls, machines that cannot be fabricated). Amounts are never negative.
        /// </summary>
        IReadOnlyList<ShipyardMaterial>? GetBuildMaterials(XElement entity);
    }

    /// <summary>The materials a plan costs: one line per built entity, and the totals.</summary>
    /// <param name="Change">The change (Added or Replaced) the materials are for.</param>
    /// <param name="Materials">Materials of one entity; empty when <see cref="HasRecipe"/> is false.</param>
    /// <param name="HasRecipe">False when the entity has no recipe and is paid in money only.</param>
    public sealed record ShipyardBillLine(ShipyardChange Change, IReadOnlyList<ShipyardMaterial> Materials, bool HasRecipe);

    /// <summary>
    /// What a plan costs in materials. Everything a crew could fabricate is paid with the materials of its recipe,
    /// even when it is placed with the editor (owner's decision, 2026-12-04): wires, wall-fixed devices, fabricable machines.
    /// Removed and modified entities cost nothing. Pure logic: no game state.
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
                var recipe = materials.GetBuildMaterials(change.After);
                if (recipe == null)
                {
                    lines.Add(new ShipyardBillLine(change, Array.Empty<ShipyardMaterial>(), HasRecipe: false));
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
                lines.Add(new ShipyardBillLine(change, recipe.Where(m => m.Amount > 0).ToList(), HasRecipe: true));
            }
            var totalList = totals.Values
                .OrderBy(t => t.Key, StringComparer.OrdinalIgnoreCase)
                .Select(t => new ShipyardMaterial(t.Key, (int)Math.Min(t.Amount, int.MaxValue)))
                .ToList();
            return new ShipyardBill(lines, totalList);
        }
    }
}
