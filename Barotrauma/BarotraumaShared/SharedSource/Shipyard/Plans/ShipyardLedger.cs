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
    /// All shipyard plans of one submarine, in creation order. Pure logic: money goes through <see cref="IShipyardWallet"/>.
    /// Normal player mistakes return a failed <see cref="ShipyardResult"/>; <see cref="ArgumentException"/> is for programming errors
    /// (unknown plan id, negative cost, null wallet).
    /// </summary>
    public sealed class ShipyardLedger
    {
        private const int FormatVersion = 1;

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

        /// <summary>Creates a new plan in the Draft state. The design is copied.</summary>
        public ShipyardPlan CreateDraft(string name, int cost, XElement? design)
        {
            if (name == null) { throw new ArgumentNullException(nameof(name)); }
            CheckCost(cost);
            var plan = new ShipyardPlan(nextId++, name, cost, Copy(design));
            plans.Add(plan);
            return plan;
        }

        /// <summary>Changes cost and design of a Draft plan.</summary>
        public ShipyardResult UpdateDraft(int planId, int cost, XElement? design)
        {
            var plan = Get(planId);
            CheckCost(cost);
            if (plan.State != ShipyardPlanState.Draft) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            plan.Cost = cost;
            plan.Design = Copy(design);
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

        /// <summary>Queued to UnderConstruction: pays the full cost, or fails with <see cref="ShipyardFailure.NotEnoughMoney"/> and changes nothing.</summary>
        public ShipyardResult StartConstruction(int planId, IShipyardWallet wallet)
        {
            if (wallet == null) { throw new ArgumentNullException(nameof(wallet)); }
            var plan = Get(planId);
            if (plan.State != ShipyardPlanState.Queued) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            if (wallet.Balance < plan.Cost || !wallet.TryCharge(plan.Cost)) { return ShipyardResult.Fail(ShipyardFailure.NotEnoughMoney); }
            AddReceipt(plan, ShipyardReceiptKind.Charge, plan.Cost);
            plan.State = ShipyardPlanState.UnderConstruction;
            return ShipyardResult.Ok(charged: plan.Cost);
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

        /// <summary>Draft/Queued/UnderConstruction to Cancelled. Refunds 100% of what was paid (nothing before construction).</summary>
        public ShipyardResult Cancel(int planId, IShipyardWallet wallet)
        {
            if (wallet == null) { throw new ArgumentNullException(nameof(wallet)); }
            var plan = Get(planId);
            switch (plan.State)
            {
                case ShipyardPlanState.Draft:
                case ShipyardPlanState.Queued:
                case ShipyardPlanState.UnderConstruction:
                    int refunded = RefundAll(plan, wallet);
                    plan.State = ShipyardPlanState.Cancelled;
                    return ShipyardResult.Ok(refunded: refunded);
                default:
                    return ShipyardResult.Fail(ShipyardFailure.InvalidState);
            }
        }

        /// <summary>
        /// Applied to RolledBack. Only the most recently applied plan, and only when no plan is under construction.
        /// Refunds 100% of what was paid and returns the previous design in <see cref="ShipyardResult.RestoredDesign"/>.
        /// </summary>
        public ShipyardResult Rollback(int planId, IShipyardWallet wallet)
        {
            if (wallet == null) { throw new ArgumentNullException(nameof(wallet)); }
            var plan = Get(planId);
            if (plan.State != ShipyardPlanState.Applied) { return ShipyardResult.Fail(ShipyardFailure.InvalidState); }
            if (plans.Any(p => p.State == ShipyardPlanState.UnderConstruction)) { return ShipyardResult.Fail(ShipyardFailure.ConstructionInProgress); }
            if (LatestApplied != plan) { return ShipyardResult.Fail(ShipyardFailure.NotLatestApplied); }
            int refunded = RefundAll(plan, wallet);
            plan.State = ShipyardPlanState.RolledBack;
            return ShipyardResult.Ok(refunded: refunded, restored: plan.PreviousDesign == null ? null : new XElement(plan.PreviousDesign));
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
                if (plan.Design != null) { e.Add(new XElement("Design", new XElement(plan.Design))); }
                if (plan.PreviousDesign != null) { e.Add(new XElement("PreviousDesign", new XElement(plan.PreviousDesign))); }
                foreach (var r in plan.Receipts)
                {
                    e.Add(new XElement("Receipt",
                        new XAttribute("sequence", r.Sequence),
                        new XAttribute("kind", r.Kind.ToString()),
                        new XAttribute("amount", r.Amount)));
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
            if (Int(element, "version") != FormatVersion) { throw new FormatException("Unsupported ShipyardLedger version."); }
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
                    AppliedOrder = Int(e, "appliedorder")
                };
                foreach (var r in e.Elements("Receipt"))
                {
                    if (!Enum.TryParse(Str(r, "kind"), out ShipyardReceiptKind kind) || !Enum.IsDefined(typeof(ShipyardReceiptKind), kind))
                    {
                        throw new FormatException($"Invalid receipt kind in plan {id}.");
                    }
                    int sequence = Int(r, "sequence");
                    if (sequence <= 0 || sequence >= ledger.nextSequence) { throw new FormatException($"Invalid receipt sequence in plan {id}."); }
                    plan.ReceiptList.Add(new ShipyardReceipt(sequence, kind, Int(r, "amount")));
                }
                if (plan.PaidAmount < 0 || plan.AppliedOrder >= ledger.nextAppliedOrder) { throw new FormatException($"Inconsistent plan {id}."); }
                ledger.plans.Add(plan);
            }
            return ledger;
        }

        private int RefundAll(ShipyardPlan plan, IShipyardWallet wallet)
        {
            int amount = plan.PaidAmount;
            if (amount > 0)
            {
                wallet.Refund(amount);
                AddReceipt(plan, ShipyardReceiptKind.Refund, amount);
            }
            return amount;
        }

        private void AddReceipt(ShipyardPlan plan, ShipyardReceiptKind kind, int amount) =>
            plan.ReceiptList.Add(new ShipyardReceipt(nextSequence++, kind, amount));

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
