// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>What the shipyard gives back for the parts a plan removes (or replaces by another prefab).</summary>
    public enum ShipyardRemovalRefund
    {
        /// <summary>Nothing: removing a part is free and gives nothing back.</summary>
        None,
        /// <summary>100% of the materials the part would cost to build now (<see cref="IShipyardMaterialProvider"/>).</summary>
        Materials
    }

    /// <summary>One material of a <see cref="ShipyardCostSummary"/>.</summary>
    /// <param name="Key">Item identifier or "tag:&lt;tag&gt;" (see <see cref="ShipyardMaterial"/>).</param>
    /// <param name="Needed">Needed by the added and replaced parts.</param>
    /// <param name="Refunded">Given back for the removed and replaced parts (0 with <see cref="ShipyardRemovalRefund.None"/>).</param>
    /// <param name="IsAvailable">Whether the storage holds <see cref="ToTake"/>; null when no storage is connected or nothing is taken.</param>
    public sealed record ShipyardCostLine(string Key, int Needed, int Refunded, bool? IsAvailable)
    {
        /// <summary>Needed minus refunded: negative when the plan gives this material back.</summary>
        public int Net => Needed - Refunded;
        /// <summary>What the storage must provide.</summary>
        public int ToTake => Math.Max(0, Net);
        /// <summary>What goes back to the storage.</summary>
        public int ToReturn => Math.Max(0, -Net);
    }

    /// <summary>
    /// Everything the editor's cost panel shows (T74), computed from two designs: the design when the session opened and the
    /// design now. Materials needed (<see cref="ShipyardBill"/>), materials given back for removed parts, the net per material,
    /// whether the storage holds them, the money price (<see cref="ShipyardDiff"/>, kept for playtests), the balance-rule issues
    /// (<see cref="ShipyardRules"/>) and the unbuildable parts. Pure logic: no game state.
    /// Materials of the same key are netted (a refunded "copper" pays for a needed "copper"); a tag ("tag:wire") and an item
    /// identifier are different keys.
    /// </summary>
    public sealed class ShipyardCostSummary
    {
        private ShipyardCostSummary(ShipyardDiff diff, ShipyardBill bill, IReadOnlyList<ShipyardCostLine> lines,
            IReadOnlyList<ShipyardIssue> ruleIssues, int unrefundedRemovals, bool storageConnected, bool? canTake)
        {
            Diff = diff;
            Bill = bill;
            Lines = lines;
            RuleIssues = ruleIssues;
            Issues = ruleIssues.Concat(bill.Issues).ToList();
            UnrefundedRemovals = unrefundedRemovals;
            StorageConnected = storageConnected;
            CanTake = canTake;
        }

        public ShipyardDiff Diff { get; }
        public ShipyardBill Bill { get; }

        /// <summary>One line per material key (needed or refunded), ordered by key (case-insensitive).</summary>
        public IReadOnlyList<ShipyardCostLine> Lines { get; }

        /// <summary>The materials the storage must provide (net, positive amounts only).</summary>
        public IReadOnlyList<ShipyardMaterial> ToTake => Lines.Where(l => l.ToTake > 0).Select(l => new ShipyardMaterial(l.Key, l.ToTake)).ToList();

        /// <summary>The materials that go back to the storage (net, positive amounts only).</summary>
        public IReadOnlyList<ShipyardMaterial> ToReturn => Lines.Where(l => l.ToReturn > 0).Select(l => new ShipyardMaterial(l.Key, l.ToReturn)).ToList();

        /// <summary>The money price of the plan (0 with the game's materials-only provider; kept for playtests and a possible mix).</summary>
        public int Money => Diff.TotalPrice;

        /// <summary>The balance-rule issues (<see cref="ShipyardRules.Check"/>).</summary>
        public IReadOnlyList<ShipyardIssue> RuleIssues { get; }

        /// <summary>The rule issues, then one <see cref="ShipyardIssueCode.Unbuildable"/> issue per unbuildable part.</summary>
        public IReadOnlyList<ShipyardIssue> Issues { get; }

        /// <summary>Removed or replaced parts the refund policy would pay back but that have no material cost (nothing is given for them).</summary>
        public int UnrefundedRemovals { get; }

        /// <summary>False when no storage was given: availability is unknown.</summary>
        public bool StorageConnected { get; }

        /// <summary>Whether the storage holds all of <see cref="ToTake"/> at once; null without a storage; true when nothing is taken.</summary>
        public bool? CanTake { get; }

        /// <summary>True if the plan has no blocking issue (rules, unbuildable parts). Says nothing about the storage.</summary>
        public bool IsValid => Issues.All(i => i.Severity != ShipyardIssueSeverity.Error);

        public int Count(ShipyardChangeKind kind) => Diff.Changes.Count(c => c.Kind == kind);

        /// <summary>
        /// Computes the summary of going from <paramref name="before"/> to <paramref name="after"/>.
        /// </summary>
        /// <param name="prefabs">Prefab data for the rules that need it; null skips them (see <see cref="ShipyardRules.Check"/>).</param>
        /// <param name="storage">Where the materials would be taken from; null when the game has none connected yet.</param>
        /// <exception cref="ArgumentException">A design has an entity with a missing or duplicate ID (see <see cref="ShipyardDiff.Compute"/>).</exception>
        public static ShipyardCostSummary Compute(XElement before, XElement after, IShipyardMaterialProvider materials, IShipyardPriceProvider prices,
            ShipyardRemovalRefund refund, IShipyardPrefabPolicy? prefabs = null, IShipyardStorage? storage = null)
        {
            if (before == null) { throw new ArgumentNullException(nameof(before)); }
            if (after == null) { throw new ArgumentNullException(nameof(after)); }
            if (materials == null) { throw new ArgumentNullException(nameof(materials)); }
            if (prices == null) { throw new ArgumentNullException(nameof(prices)); }

            var diff = ShipyardDiff.Compute(before, after, prices);
            var bill = ShipyardBill.Compute(diff, materials);

            var needed = new Dictionary<string, (string Key, long Amount)>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in bill.Totals) { Add(needed, m.Key, m.Amount); }

            var refunded = new Dictionary<string, (string Key, long Amount)>(StringComparer.OrdinalIgnoreCase);
            int unrefunded = 0;
            if (refund == ShipyardRemovalRefund.Materials)
            {
                foreach (var change in diff.Changes)
                {
                    if (change.Kind is not (ShipyardChangeKind.Removed or ShipyardChangeKind.Replaced) || change.Before == null) { continue; }
                    if (change.Before.Name.LocalName is not ("Item" or "Structure")) { continue; }
                    var parts = materials.GetBuildMaterials(change.Before);
                    if (parts == null) { unrefunded++; continue; }
                    foreach (var m in parts)
                    {
                        if (m.Amount < 0)
                        {
                            throw new InvalidOperationException($"The material provider returned a negative amount ({m.Amount} {m.Key}) for removed entity {change.Id} ({change.Identifier}).");
                        }
                        if (m.Amount > 0) { Add(refunded, m.Key, m.Amount); }
                    }
                }
            }

            var lines = new List<ShipyardCostLine>();
            foreach (string key in needed.Keys.Union(refunded.Keys, StringComparer.OrdinalIgnoreCase)
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                needed.TryGetValue(key, out var n);
                refunded.TryGetValue(key, out var r);
                string spelling = n.Key ?? r.Key ?? key;
                var line = new ShipyardCostLine(spelling, Clamp(n.Amount), Clamp(r.Amount), null);
                if (storage != null && line.ToTake > 0)
                {
                    line = line with { IsAvailable = storage.Has(new[] { new ShipyardMaterial(line.Key, line.ToTake) }) };
                }
                lines.Add(line);
            }

            var ruleIssues = ShipyardRules.Check(after, before, prefabs);
            bool? canTake = null;
            if (storage != null)
            {
                var toTake = lines.Where(l => l.ToTake > 0).Select(l => new ShipyardMaterial(l.Key, l.ToTake)).ToList();
                canTake = toTake.Count == 0 || storage.Has(toTake);
            }
            return new ShipyardCostSummary(diff, bill, lines, ruleIssues, unrefunded, storage != null, canTake);
        }

        /// <summary>
        /// The entities to delete to clear the issues that deleting fixes: new contents (<see cref="ShipyardIssueCode.ContentAdded"/>,
        /// the contained item only, never its container), new loose items and new resources. Upgrades, swaps and locked properties
        /// are not fixed by deleting. Distinct, in ascending order.
        /// </summary>
        public static IReadOnlyList<ushort> RemovableEntityIds(IEnumerable<ShipyardIssue> issues)
        {
            if (issues == null) { throw new ArgumentNullException(nameof(issues)); }
            return issues
                .Where(i => i.EntityIds.Count > 0 && i.Code is ShipyardIssueCode.ContentAdded or ShipyardIssueCode.LooseItemAdded or ShipyardIssueCode.ResourceAdded)
                .Select(i => i.EntityIds[0])
                .Distinct()
                .OrderBy(id => id)
                .ToList();
        }

        private static void Add(Dictionary<string, (string Key, long Amount)> totals, string key, long amount)
        {
            totals[key] = totals.TryGetValue(key, out var t) ? (t.Key, t.Amount + amount) : (key, amount);
        }

        private static int Clamp(long amount) => (int)Math.Min(amount, int.MaxValue);
    }
}
