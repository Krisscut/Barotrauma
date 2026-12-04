// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>The wallet the shipyard pays from and refunds to (implemented by the game later).</summary>
    public interface IShipyardWallet
    {
        /// <summary>Money currently available.</summary>
        int Balance { get; }
        /// <summary>Takes <paramref name="amount"/> if the balance allows it; otherwise changes nothing and returns false.</summary>
        bool TryCharge(int amount);
        /// <summary>Gives <paramref name="amount"/> back.</summary>
        void Refund(int amount);
    }

    /// <summary>
    /// Where the shipyard takes materials from and gives them back to (implemented by the game: the outpost's storage,
    /// or a dedicated cabinet if the crew configured one).
    /// </summary>
    public interface IShipyardStorage
    {
        /// <summary>True if every material is available in the listed amounts. Changes nothing.</summary>
        bool Has(IReadOnlyList<ShipyardMaterial> materials);
        /// <summary>Takes all the materials, or nothing and returns false.</summary>
        bool TryTake(IReadOnlyList<ShipyardMaterial> materials);
        /// <summary>Gives the materials back.</summary>
        void Return(IReadOnlyList<ShipyardMaterial> materials);
    }

    /// <summary>Lifecycle state of a <see cref="ShipyardPlan"/>.</summary>
    public enum ShipyardPlanState
    {
        Draft,
        Queued,
        UnderConstruction,
        Applied,
        Cancelled,
        RolledBack
    }

    /// <summary>Kind of a <see cref="ShipyardReceipt"/>.</summary>
    public enum ShipyardReceiptKind
    {
        Charge,
        Refund
    }

    /// <summary>
    /// One movement of money and materials of a plan. <paramref name="Sequence"/> is unique per ledger (deterministic, no timestamps).
    /// <paramref name="Materials"/> is null or empty when no material moved.
    /// </summary>
    public sealed record ShipyardReceipt(int Sequence, ShipyardReceiptKind Kind, int Amount, IReadOnlyList<ShipyardMaterial>? Materials = null)
    {
        /// <summary>The materials moved, never null.</summary>
        public IReadOnlyList<ShipyardMaterial> MaterialList => Materials ?? System.Array.Empty<ShipyardMaterial>();
    }

    /// <summary>Why a shipyard operation was refused.</summary>
    public enum ShipyardFailure
    {
        None,
        /// <summary>The wallet balance is too low to pay the plan.</summary>
        NotEnoughMoney,
        /// <summary>The storage does not hold all the materials of the plan.</summary>
        NotEnoughMaterials,
        /// <summary>The plan is not in a state that allows this operation.</summary>
        InvalidState,
        /// <summary>Rollback: a plan applied after this one has not been rolled back yet.</summary>
        NotLatestApplied,
        /// <summary>Rollback: another plan is under construction (it was designed on top of this one).</summary>
        ConstructionInProgress
    }

    /// <summary>Outcome of a ledger operation. Failures never change anything.</summary>
    /// <param name="Success">Whether the operation was done.</param>
    /// <param name="Failure">Reason code when it was not.</param>
    /// <param name="Charged">Money taken from the wallet by this operation.</param>
    /// <param name="Refunded">Money given back to the wallet by this operation.</param>
    /// <param name="RestoredDesign">Rollback only: the previous design to put back (may be null if none was stored).</param>
    /// <param name="MaterialsTaken">Materials taken from the storage by this operation (null if none).</param>
    /// <param name="MaterialsReturned">Materials given back to the storage by this operation (null if none).</param>
    public sealed record ShipyardResult(bool Success, ShipyardFailure Failure, int Charged = 0, int Refunded = 0, XElement? RestoredDesign = null,
                                        IReadOnlyList<ShipyardMaterial>? MaterialsTaken = null, IReadOnlyList<ShipyardMaterial>? MaterialsReturned = null)
    {
        internal static ShipyardResult Ok(int charged = 0, int refunded = 0, XElement? restored = null,
                                          IReadOnlyList<ShipyardMaterial>? taken = null, IReadOnlyList<ShipyardMaterial>? returned = null) =>
            new ShipyardResult(true, ShipyardFailure.None, charged, refunded, restored, taken, returned);

        internal static ShipyardResult Fail(ShipyardFailure failure) => new ShipyardResult(false, failure);
    }

    /// <summary>
    /// A set of changes to the submarine decided in the editor. Only <see cref="ShipyardLedger"/> changes it.
    /// </summary>
    public sealed class ShipyardPlan
    {
        private readonly List<ShipyardReceipt> receipts = new List<ShipyardReceipt>();

        internal ShipyardPlan(int id, string name, int cost, XElement? design)
        {
            Id = id;
            Name = name;
            Cost = cost;
            Design = design;
        }

        /// <summary>Unique within the ledger, never reused.</summary>
        public int Id { get; }
        /// <summary>Display name given by the crew.</summary>
        public string Name { get; internal set; }
        /// <summary>Price of the plan; can only change while Draft.</summary>
        public int Cost { get; internal set; }
        /// <summary>Materials the plan costs (<see cref="ShipyardBill.Totals"/>); can only change while Draft. Never null.</summary>
        public IReadOnlyList<ShipyardMaterial> Materials { get; internal set; } = System.Array.Empty<ShipyardMaterial>();
        public ShipyardPlanState State { get; internal set; }
        /// <summary>The new design (root &lt;Submarine&gt; element), if any.</summary>
        public XElement? Design { get; internal set; }
        /// <summary>The design replaced when the plan was completed; kept for rollback.</summary>
        public XElement? PreviousDesign { get; internal set; }
        /// <summary>Order in which plans were applied (0 = never applied); used to find the latest applied plan.</summary>
        internal int AppliedOrder { get; set; }

        /// <summary>All money movements of this plan, oldest first.</summary>
        public IReadOnlyList<ShipyardReceipt> Receipts => receipts;
        internal List<ShipyardReceipt> ReceiptList => receipts;

        /// <summary>Charges minus refunds: what the shipyard currently holds for this plan (exactly what a cancel or rollback gives back).</summary>
        public int PaidAmount => receipts.Sum(r => r.Kind == ShipyardReceiptKind.Charge ? r.Amount : -r.Amount);

        /// <summary>Materials taken minus materials returned, per key (positive amounts only, ordered by key): exactly what a cancel or rollback gives back.</summary>
        public IReadOnlyList<ShipyardMaterial> PaidMaterials =>
            receipts
                .SelectMany(r => r.MaterialList.Select(m => (m.Key, Amount: r.Kind == ShipyardReceiptKind.Charge ? (long)m.Amount : -(long)m.Amount)))
                .GroupBy(m => m.Key, System.StringComparer.OrdinalIgnoreCase)
                .Select(g => new ShipyardMaterial(g.First().Key, (int)g.Sum(m => m.Amount)))
                .Where(m => m.Amount != 0)
                .OrderBy(m => m.Key, System.StringComparer.OrdinalIgnoreCase)
                .ToList();
    }
}
