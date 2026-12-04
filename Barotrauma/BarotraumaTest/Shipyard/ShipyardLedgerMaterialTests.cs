// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardLedgerMaterialTests
{
    private sealed class FakeWallet : IShipyardWallet
    {
        public FakeWallet(int balance) { Balance = balance; }
        public int Balance { get; private set; }
        public bool TryCharge(int amount)
        {
            if (amount > Balance) { return false; }
            Balance -= amount;
            return true;
        }
        public void Refund(int amount) { Balance += amount; }
    }

    /// <summary>The outpost storage (or a dedicated cabinet): amounts per key, case-insensitive.</summary>
    private sealed class FakeStorage : IShipyardStorage
    {
        public readonly Dictionary<string, int> Stock = new(StringComparer.OrdinalIgnoreCase);
        public FakeStorage(params (string Key, int Amount)[] stock) { foreach (var (k, a) in stock) { Stock[k] = a; } }
        public bool Has(IReadOnlyList<ShipyardMaterial> materials) => materials.All(m => Stock.GetValueOrDefault(m.Key) >= m.Amount);
        public bool TryTake(IReadOnlyList<ShipyardMaterial> materials)
        {
            if (!Has(materials)) { return false; }
            foreach (var m in materials) { Stock[m.Key] -= m.Amount; }
            return true;
        }
        public void Return(IReadOnlyList<ShipyardMaterial> materials)
        {
            foreach (var m in materials) { Stock[m.Key] = Stock.GetValueOrDefault(m.Key) + m.Amount; }
        }
    }

    private static XElement Design() => new XElement("Submarine");

    private static readonly ShipyardMaterial[] Recipe = { new("copper", 4), new("Steel", 2), new("COPPER", 1), new("plastic", 0) };

    [Fact]
    public void Draft_NormalizesMaterials()
    {
        var plan = new ShipyardLedger().CreateDraft("A", 0, Design(), Recipe);

        plan.Materials.Should().Equal(new ShipyardMaterial("copper", 5), new ShipyardMaterial("Steel", 2));
    }

    [Fact]
    public void Construction_TakesMaterials_CancelGivesThemAllBack()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(100);
        var storage = new FakeStorage(("copper", 10), ("steel", 2));
        var plan = ledger.CreateDraft("A", 30, Design(), Recipe);
        ledger.Queue(plan.Id);

        var start = ledger.StartConstruction(plan.Id, wallet, storage);

        start.Success.Should().BeTrue();
        start.MaterialsTaken.Should().Equal(plan.Materials);
        storage.Stock["copper"].Should().Be(5);
        storage.Stock["steel"].Should().Be(0);
        wallet.Balance.Should().Be(70);

        var cancel = ledger.Cancel(plan.Id, wallet, storage);

        cancel.Success.Should().BeTrue();
        cancel.MaterialsReturned.Should().Equal(new ShipyardMaterial("copper", 5), new ShipyardMaterial("Steel", 2));
        storage.Stock["copper"].Should().Be(10);
        storage.Stock["steel"].Should().Be(2);
        wallet.Balance.Should().Be(100);
        plan.PaidMaterials.Should().BeEmpty();
    }

    [Fact]
    public void MissingMaterials_Fail_AndChangeNothing()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(100);
        var storage = new FakeStorage(("copper", 5), ("steel", 1));
        var plan = ledger.CreateDraft("A", 30, Design(), Recipe);
        ledger.Queue(plan.Id);

        var result = ledger.StartConstruction(plan.Id, wallet, storage);

        result.Failure.Should().Be(ShipyardFailure.NotEnoughMaterials);
        storage.Stock["copper"].Should().Be(5);
        wallet.Balance.Should().Be(100);
        plan.State.Should().Be(ShipyardPlanState.Queued);
        plan.Receipts.Should().BeEmpty();
    }

    [Fact]
    public void MissingMoney_Fails_BeforeTakingMaterials()
    {
        var ledger = new ShipyardLedger();
        var storage = new FakeStorage(("copper", 10), ("steel", 10));
        var plan = ledger.CreateDraft("A", 30, Design(), Recipe);
        ledger.Queue(plan.Id);

        ledger.StartConstruction(plan.Id, new FakeWallet(10), storage).Failure.Should().Be(ShipyardFailure.NotEnoughMoney);
        storage.Stock["copper"].Should().Be(10);
    }

    [Fact]
    public void Rollback_GivesMaterialsBack()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(0);
        var storage = new FakeStorage(("copper", 5), ("steel", 2));
        var plan = ledger.CreateDraft("A", 0, Design(), Recipe);
        ledger.Queue(plan.Id);
        ledger.StartConstruction(plan.Id, wallet, storage).Success.Should().BeTrue();
        ledger.Complete(plan.Id, Design()).Success.Should().BeTrue();

        var rollback = ledger.Rollback(plan.Id, wallet, storage);

        rollback.Success.Should().BeTrue();
        rollback.Refunded.Should().Be(0);
        storage.Stock["copper"].Should().Be(5);
        plan.Receipts.Should().HaveCount(2);
    }

    [Fact]
    public void StorageIsRequired_WhenMaterialsAreInvolved()
    {
        var ledger = new ShipyardLedger();
        var plan = ledger.CreateDraft("A", 0, Design(), Recipe);
        ledger.Queue(plan.Id);

        var act = () => ledger.StartConstruction(plan.Id, new FakeWallet(0));

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void NegativeAmount_Throws()
    {
        var act = () => new ShipyardLedger().CreateDraft("B", 0, Design(), new[] { new ShipyardMaterial("copper", -1) });
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void SaveLoad_KeepsMaterials_AndVersion1StillLoads()
    {
        var ledger = new ShipyardLedger();
        var storage = new FakeStorage(("copper", 5), ("steel", 2));
        var plan = ledger.CreateDraft("A", 0, Design(), Recipe);
        ledger.Queue(plan.Id);
        ledger.StartConstruction(plan.Id, new FakeWallet(0), storage);

        var loaded = ShipyardLedger.Load(ledger.Save());

        var p = loaded.Get(plan.Id);
        p.Materials.Should().Equal(plan.Materials);
        p.PaidMaterials.Should().Equal(plan.Materials);
        loaded.Save().ToString().Should().Be(ledger.Save().ToString());

        var v1 = new XElement("ShipyardLedger", new XAttribute("version", 1), new XAttribute("nextid", 2),
            new XAttribute("nextsequence", 2), new XAttribute("nextappliedorder", 1),
            new XElement("Plan", new XAttribute("id", 1), new XAttribute("name", "old"), new XAttribute("cost", 5),
                new XAttribute("state", "UnderConstruction"), new XAttribute("appliedorder", 0),
                new XElement("Receipt", new XAttribute("sequence", 1), new XAttribute("kind", "Charge"), new XAttribute("amount", 5))));
        var old = ShipyardLedger.Load(v1).Get(1);
        old.Materials.Should().BeEmpty();
        old.PaidAmount.Should().Be(5);
    }
}
