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
    /// All shipyard plans of one submarine, in creation order. Pure logic: money goes through <see cref="IShipyardWallet"/>,
    /// materials through <see cref="IShipyardStorage"/>.
    /// Normal player mistakes return a failed <see cref="ShipyardResult"/>; <see cref="ArgumentException"/> is for programming errors
    /// (unknown plan id, negative cost, null wallet).
    /// </summary>
    public sealed class ShipyardLedger
    {
        /// <summary>2 adds materials (plan and receipts); version 1 saves still load.</summary>
        private const int FormatVersion = 2;

        private readonly List<ShipyardPlan> plans = new List<ShipyardPlan>();
        private int nextId = 1;
        private int nextSequence = 1;
        private int nextAppliedOrder = 1;

        /// <summary>The plans in creation order.</summary>
        public IReadOnlyList<ShipyardPlan> Plans => plans;

        /// <summary>Returns the plan with this id, or null.</summary>
        public ShipyardPlan? Find(int planId) => plans.FirstOrDefault(p => p.Id == planId);

        /// <summary>Returns the plan with this id; throws <see cref="ArgumentException"/> if unknown.</summary>
        public ShipyardPlan Get(int planId) =>
            Find(planId) ?? throw new ArgumentException($"Unknown shipyard plan {planId}.", nameof(planId));

        /// <summary>The applied plan that was applied last and not rolled back, or null. Only this one can be rolled back.</summary>
        public ShipyardPlan? LatestApplied =>
            plans.Where(p => p.State == ShipyardPlanState.Applied).OrderByDescending(p => p.AppliedOrder).FirstOrDefault();

        /// <summary>Creates a new plan in the Draft state. The design is copied. <paramref name="materials"/>: see <see cref="ShipyardPlan.Materials"/>.</summary>
        public ShipyardPlan CreateDraft(string name, int cost, XElement? design, IReadOnlyList<ShipyardMaterial>? materials = null)
        {
            if (name == null) { throw new ArgumentNullException(nameof(name)); }
            CheckCost(cost);
            var normalized = Normalize(materials);
            var plan = new ShipyardPlan(nextId++, name, cost, Copy(design)) { Materials = normalized };
            plans.Add(plan);
            return plan;
        }

        /// <summary>Changes cost, design and materials (null: none) of a Draft plan.</summary>
        public ShipyardResult UpdateDraft(int planId, int cost, XElement? design, IReadOnlyList<ShipyardMaterial>? materials = null)
        {
            var plan = Get(planId);
            CheckCost(cost);
            var normalized = Normalize(materials);
            if (plan.State != ShipyardPlanState.Draft) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            plan.Cost = cost;
            plan.Design = Copy(design);
            plan.Materials = normalized;
            return ShipyardResult.Ok();
        }

        /// <summary>Draft to Queued. Allowed even if the crew cannot afford the plan.</summary>
        public ShipyardResult Queue(int planId)
        {
            var plan = Get(planId);
            if (plan.State != ShipyardPlanState.Draft) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            plan.State = ShipyardPlanState.Queued;
            return ShipyardResult.Ok();
        }

        /// <summary>
        /// Queued to UnderConstruction: pays the full cost and takes all the materials, or fails with <see cref="ShipyardFailure.NotEnoughMoney"/>
        /// or <see cref="ShipyardFailure.NotEnoughMaterials"/> and changes nothing. <paramref name="storage"/> is required when the plan has materials.
        /// </summary>
        public ShipyardResult StartConstruction(int planId, IShipyardWallet wallet, IShipyardStorage? storage = null)
        {
            if (wallet == null) { throw new ArgumentNullException(nameof(wallet)); }
            var plan = Get(planId);
            if (plan.State != ShipyardPlanState.Queued) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            bool hasMaterials = plan.Materials.Count > 0;
            if (hasMaterials && storage == null) { throw new ArgumentNullException(nameof(storage), $"Plan {planId} costs materials."); }
            if (wallet.Balance < plan.Cost) { return ShipyardResult.Fail(ShipyardFailure.NotEnoughMoney); }
            if (hasMaterials && (!storage!.Has(plan.Materials) || !storage.TryTake(plan.Materials))) { return ShipyardResult.Fail(ShipyardFailure.NotEnoughMaterials); }
            if (!wallet.TryCharge(plan.Cost))
            {
                if (hasMaterials) { storage!.Return(plan.Materials); }
                return ShipyardResult.Fail(ShipyardFailure.NotEnoughMoney);
            }
            AddReceipt(plan, ShipyardReceiptKind.Charge, plan.Cost, hasMaterials ? plan.Materials : null);
            plan.State = ShipyardPlanState.UnderConstruction;
            return ShipyardResult.Ok(charged: plan.Cost, taken: hasMaterials ? plan.Materials : null);
        }

        /// <summary>UnderConstruction to Applied. <paramref name="previousDesign"/> is the design being replaced, kept for rollback.</summary>
        public ShipyardResult Complete(int planId, XElement? previousDesign)
        {
            var plan = Get(planId);
            if (plan.State != ShipyardPlanState.UnderConstruction) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            plan.PreviousDesign = Copy(previousDesign);
            plan.AppliedOrder = nextAppliedOrder++;
            plan.State = ShipyardPlanState.Applied;
            return ShipyardResult.Ok();
        }

        /// <summary>
        /// Draft/Queued/UnderConstruction to Cancelled. Refunds 100% of what was paid, money and materials (nothing before construction).
        /// <paramref name="storage"/> is required when materials were paid.
        /// </summary>
        public ShipyardResult Cancel(int planId, IShipyardWallet wallet, IShipyardStorage? storage = null)
        {
            if (wallet == null) { throw new ArgumentNullException(nameof(wallet)); }
            var plan = Get(planId);
            CheckStorageForRefund(plan, storage);
            switch (plan.State)
            {
                case ShipyardPlanState.Draft:
                case ShipyardPlanState.Queued:
                case ShipyardPlanState.UnderConstruction:
                    var (refunded, returned) = RefundAll(plan, wallet, storage);
                    plan.State = ShipyardPlanState.Cancelled;
                    return ShipyardResult.Ok(refunded: refunded, returned: returned);
                default:
                    return ShipyardResult.Fail(ShipyardFailure.InvalidState);
            }
        }

        /// <summary>
        /// Applied to RolledBack. Only the most recently applied plan, and only when no plan is under construction.
        /// Refunds 100% of what was paid, money and materials, and returns the previous design in <see cref="ShipyardResult.RestoredDesign"/>.
        /// <paramref name="storage"/> is required when materials were paid.
        /// </summary>
        public ShipyardResult Rollback(int planId, IShipyardWallet wallet, IShipyardStorage? storage = null)
        {
            if (wallet == null) { throw new ArgumentNullException(nameof(wallet)); }
            var plan = Get(planId);
            CheckStorageForRefund(plan, storage);
            if (plan.State != ShipyardPlanState.Applied) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            if (plans.Any(p => p.State == ShipyardPlanState.UnderConstruction)) { return ShipyardResult.Fail(ShipyardFailure.ConstructionInProgress); }
            if (LatestApplied != plan) { return ShipyardResult.Fail(ShipyardFailure.NotLatestApplied); }
            var (refunded, returned) = RefundAll(plan, wallet, storage);
            plan.State = ShipyardPlanState.RolledBack;
            return ShipyardResult.Ok(refunded: refunded, restored: plan.PreviousDesign == null ? null : new XElement(plan.PreviousDesign), returned: returned);
        }

        /// <summary>Serializes the ledger (to store in the campaign save).</summary>
        public XElement Save()
        {
            var root = new XElement("ShipyardLedger",
                new XAttribute("version", FormatVersion),
                new XAttribute("nextid", nextId),
                new XAttribute("nextsequence", nextSequence),
                new XAttribute("nextappliedorder", nextAppliedOrder));
            foreach (var plan in plans)
            {
                var e = new XElement("Plan",
                    new XAttribute("id", plan.Id),
                    new XAttribute("name", plan.Name),
                    new XAttribute("cost", plan.Cost),
                    new XAttribute("state", plan.State.ToString()),
                    new XAttribute("appliedorder", plan.AppliedOrder));
                AddMaterials(e, plan.Materials);
                if (plan.Design != null) { e.Add(new XElement("Design", new XElement(plan.Design))); }
                if (plan.PreviousDesign != null) { e.Add(new XElement("PreviousDesign", new XElement(plan.PreviousDesign))); }
                foreach (var r in plan.Receipts)
                {
                    var receipt = new XElement("Receipt",
                        new XAttribute("sequence", r.Sequence),
                        new XAttribute("kind", r.Kind.ToString()),
                        new XAttribute("amount", r.Amount));
                    AddMaterials(receipt, r.MaterialList);
                    e.Add(receipt);
                }
                root.Add(e);
            }
            return root;
        }

        /// <summary>Restores a ledger saved by <see cref="Save"/>. Throws <see cref="FormatException"/> on malformed data.</summary>
        public static ShipyardLedger Load(XElement element)
        {
            if (element == null) { throw new ArgumentNullException(nameof(element)); }
            if (element.Name.LocalName != "ShipyardLedger") { throw new FormatException("Not a ShipyardLedger element."); }
            int version = Int(element, "version");
            if (version < 1 || version > FormatVersion) { throw new FormatException("Unsupported ShipyardLedger version."); }
            var ledger = new ShipyardLedger
            {
                nextId = Int(element, "nextid"),
                nextSequence = Int(element, "nextsequence"),
                nextAppliedOrder = Int(element, "nextappliedorder")
            };
            foreach (var e in element.Elements("Plan"))
            {
                int id = Int(e, "id");
                int cost = Int(e, "cost");
                if (id <= 0 || id >= ledger.nextId || cost < 0 || ledger.Find(id) != null) { throw new FormatException($"Invalid plan {id}."); }
                if (!Enum.TryParse(Str(e, "state"), out ShipyardPlanState state) || !Enum.IsDefined(typeof(ShipyardPlanState), state))
                {
                    throw new FormatException($"Invalid state of plan {id}.");
                }
                var plan = new ShipyardPlan(id, Str(e, "name"), cost, Copy(e.Element("Design")?.Elements().FirstOrDefault()))
                {
                    State = state,
                    PreviousDesign = Copy(e.Element("PreviousDesign")?.Elements().FirstOrDefault()),
                    AppliedOrder = Int(e, "appliedorder"),
                    Materials = LoadMaterials(e, id)
                };
                foreach (var r in e.Elements("Receipt"))
                {
                    if (!Enum.TryParse(Str(r, "kind"), out ShipyardReceiptKind kind) || !Enum.IsDefined(typeof(ShipyardReceiptKind), kind))
                    {
                        throw new FormatException($"Invalid receipt kind in plan {id}.");
                    }
                    int sequence = Int(r, "sequence");
                    if (sequence <= 0 || sequence >= ledger.nextSequence) { throw new FormatException($"Invalid receipt sequence in plan {id}."); }
                    var materials = LoadMaterials(r, id);
                    plan.ReceiptList.Add(new ShipyardReceipt(sequence, kind, Int(r, "amount"), materials.Count > 0 ? materials : null));
                }
                if (plan.PaidAmount < 0 || plan.PaidMaterials.Any(m => m.Amount < 0) || plan.AppliedOrder >= ledger.nextAppliedOrder) { throw new FormatException($"Inconsistent plan {id}."); }
                ledger.plans.Add(plan);
            }
            return ledger;
        }

        private static void CheckStorageForRefund(ShipyardPlan plan, IShipyardStorage? storage)
        {
            if (storage == null && plan.PaidMaterials.Count > 0)
            {
                throw new ArgumentNullException(nameof(storage), $"Plan {plan.Id} has materials to give back.");
            }
        }

        private (int Money, IReadOnlyList<ShipyardMaterial>? Materials) RefundAll(ShipyardPlan plan, IShipyardWallet wallet, IShipyardStorage? storage)
        {
            int amount = plan.PaidAmount;
            var materials = plan.PaidMaterials;
            if (amount > 0) { wallet.Refund(amount); }
            if (materials.Count > 0) { storage!.Return(materials); }
            if (amount > 0 || materials.Count > 0)
            {
                AddReceipt(plan, ShipyardReceiptKind.Refund, amount, materials.Count > 0 ? materials : null);
            }
            return (amount, materials.Count > 0 ? materials : null);
        }

        private void AddReceipt(ShipyardPlan plan, ShipyardReceiptKind kind, int amount, IReadOnlyList<ShipyardMaterial>? materials = null) =>
            plan.ReceiptList.Add(new ShipyardReceipt(nextSequence++, kind, amount, materials));

        /// <summary>Merges keys case-insensitively (first spelling kept), drops zero amounts, orders by key. Throws on a negative amount or empty key.</summary>
        private static IReadOnlyList<ShipyardMaterial> Normalize(IReadOnlyList<ShipyardMaterial>? materials)
        {
            if (materials == null || materials.Count == 0) { return Array.Empty<ShipyardMaterial>(); }
            foreach (var m in materials)
            {
                if (m == null || string.IsNullOrWhiteSpace(m.Key)) { throw new ArgumentException("A material needs a key.", nameof(materials)); }
                if (m.Amount < 0) { throw new ArgumentException($"A material amount cannot be negative ({m.Key}).", nameof(materials)); }
            }
            return materials
                .GroupBy(m => m.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => new ShipyardMaterial(g.First().Key, (int)Math.Min(g.Sum(m => (long)m.Amount), int.MaxValue)))
                .Where(m => m.Amount > 0)
                .OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void AddMaterials(XElement parent, IReadOnlyList<ShipyardMaterial> materials)
        {
            foreach (var m in materials)
            {
                parent.Add(new XElement("Material", new XAttribute("key", m.Key), new XAttribute("amount", m.Amount)));
            }
        }

        private static IReadOnlyList<ShipyardMaterial> LoadMaterials(XElement parent, int planId)
        {
            var result = new List<ShipyardMaterial>();
            foreach (var m in parent.Elements("Material"))
            {
                string key = Str(m, "key");
                int amount = Int(m, "amount");
                if (string.IsNullOrWhiteSpace(key) || amount <= 0) { throw new FormatException($"Invalid material in plan {planId}."); }
                result.Add(new ShipyardMaterial(key, amount));
            }
            return result;
        }

        private static void CheckCost(int cost)
        {
            if (cost < 0) { throw new ArgumentException("A plan cost cannot be negative.", nameof(cost)); }
        }

        private static XElement? Copy(XElement? e) => e == null ? null : new XElement(e);

        private static string Str(XElement e, string name) =>
            e.Attribute(name)?.Value ?? throw new FormatException($"Missing attribute '{name}' on <{e.Name.LocalName}>.");

        private static int Int(XElement e, string name) =>
            int.TryParse(Str(e, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                ? v : throw new FormatException($"Invalid number in attribute '{name}' on <{e.Name.LocalName}>.");
    }
}
