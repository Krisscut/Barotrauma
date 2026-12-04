// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
extern alias Server;

using System;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using Server::Barotrauma.Shipyard;

namespace TestProject.Shipyard;

public class ShipyardLedgerTests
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

    private static XElement Design(string tag) => new XElement("Submarine", new XAttribute("name", tag));

    private static int Build(ShipyardLedger ledger, FakeWallet wallet, string name, int cost)
    {
        var plan = ledger.CreateDraft(name, cost, Design(name));
        ledger.Queue(plan.Id).Success.Should().BeTrue();
        ledger.StartConstruction(plan.Id, wallet).Success.Should().BeTrue();
        ledger.Complete(plan.Id, Design(name + "-before")).Success.Should().BeTrue();
        return plan.Id;
    }

    [Fact]
    public void HappyPath()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        var plan = ledger.CreateDraft("A", 300, Design("new"));
        plan.State.Should().Be(ShipyardPlanState.Draft);
        ledger.UpdateDraft(plan.Id, 400, Design("new2")).Success.Should().BeTrue();
        plan.Cost.Should().Be(400);
        ledger.Queue(plan.Id).Success.Should().BeTrue();
        var paid = ledger.StartConstruction(plan.Id, wallet);
        paid.Success.Should().BeTrue();
        paid.Charged.Should().Be(400);
        wallet.Balance.Should().Be(600);
        plan.PaidAmount.Should().Be(400);
        plan.State.Should().Be(ShipyardPlanState.UnderConstruction);
        ledger.Complete(plan.Id, Design("old")).Success.Should().BeTrue();
        plan.State.Should().Be(ShipyardPlanState.Applied);
        plan.PreviousDesign!.Attribute("name")!.Value.Should().Be("old");
        plan.Receipts.Should().Equal(new ShipyardReceipt(1, ShipyardReceiptKind.Charge, 400));
    }

    [Fact]
    public void QueueWhenUnaffordableThenPayLater()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(100);
        var plan = ledger.CreateDraft("A", 500, null);
        ledger.Queue(plan.Id).Success.Should().BeTrue();
        var fail = ledger.StartConstruction(plan.Id, wallet);
        fail.Success.Should().BeFalse();
        fail.Failure.Should().Be(ShipyardFailure.NotEnoughMoney);
        plan.State.Should().Be(ShipyardPlanState.Queued);
        plan.Receipts.Should().BeEmpty();
        wallet.Balance.Should().Be(100);
        wallet.Refund(400);
        ledger.StartConstruction(plan.Id, wallet).Success.Should().BeTrue();
        wallet.Balance.Should().Be(0);
    }

    [Fact]
    public void CancelAtEachStateRefundsExactly()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);

        var draft = ledger.CreateDraft("d", 100, null);
        var cancelDraft = ledger.Cancel(draft.Id, wallet);
        cancelDraft.Success.Should().BeTrue();
        cancelDraft.Refunded.Should().Be(0);

        var queued = ledger.CreateDraft("q", 100, null);
        ledger.Queue(queued.Id);
        ledger.Cancel(queued.Id, wallet).Refunded.Should().Be(0);
        wallet.Balance.Should().Be(1000);

        var building = ledger.CreateDraft("b", 250, null);
        ledger.Queue(building.Id);
        ledger.StartConstruction(building.Id, wallet);
        wallet.Balance.Should().Be(750);
        var r = ledger.Cancel(building.Id, wallet);
        r.Success.Should().BeTrue();
        r.Refunded.Should().Be(250);
        wallet.Balance.Should().Be(1000);
        building.State.Should().Be(ShipyardPlanState.Cancelled);
        building.PaidAmount.Should().Be(0);

        ledger.Cancel(building.Id, wallet).Failure.Should().Be(ShipyardFailure.InvalidState);
        var applied = ledger.Get(Build(ledger, wallet, "x", 10));
        ledger.Cancel(applied.Id, wallet).Failure.Should().Be(ShipyardFailure.InvalidState);
        wallet.Balance.Should().Be(990);
    }

    [Fact]
    public void RollbackRefundsAndReturnsPreviousDesign()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        int id = Build(ledger, wallet, "A", 300);
        var r = ledger.Rollback(id, wallet);
        r.Success.Should().BeTrue();
        r.Refunded.Should().Be(300);
        r.RestoredDesign!.Attribute("name")!.Value.Should().Be("A-before");
        wallet.Balance.Should().Be(1000);
        ledger.Get(id).State.Should().Be(ShipyardPlanState.RolledBack);
        ledger.Rollback(id, wallet).Failure.Should().Be(ShipyardFailure.InvalidState);
    }

    [Fact]
    public void RollbackOfNonLatestFails()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        int a = Build(ledger, wallet, "A", 100);
        int b = Build(ledger, wallet, "B", 200);
        var r = ledger.Rollback(a, wallet);
        r.Failure.Should().Be(ShipyardFailure.NotLatestApplied);
        wallet.Balance.Should().Be(700);
        ledger.Rollback(b, wallet).Success.Should().BeTrue();
        ledger.Rollback(a, wallet).Success.Should().BeTrue();
    }

    [Fact]
    public void RollbackBlockedWhileAnotherPlanIsUnderConstruction()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        int a = Build(ledger, wallet, "A", 100);
        var b = ledger.CreateDraft("B", 50, null);
        ledger.Queue(b.Id);
        ledger.StartConstruction(b.Id, wallet);
        ledger.Rollback(a, wallet).Failure.Should().Be(ShipyardFailure.ConstructionInProgress);
        ledger.Cancel(b.Id, wallet);
        ledger.Rollback(a, wallet).Success.Should().BeTrue();
        wallet.Balance.Should().Be(1000);
    }

    [Fact]
    public void ReverseOrderRollbackOfThreePlansRestoresBalance()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        int[] ids = { Build(ledger, wallet, "A", 111), Build(ledger, wallet, "B", 222), Build(ledger, wallet, "C", 333) };
        wallet.Balance.Should().Be(334);
        foreach (int id in ids.Reverse()) { ledger.Rollback(id, wallet).Success.Should().BeTrue(); }
        wallet.Balance.Should().Be(1000);
        ledger.Plans.Should().OnlyContain(p => p.State == ShipyardPlanState.RolledBack && p.PaidAmount == 0);
    }

    [Fact]
    public void LatestAppliedFollowsCompletionOrderNotCreationOrder()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        var a = ledger.CreateDraft("A", 10, null);
        var b = ledger.CreateDraft("B", 10, null);
        foreach (var p in new[] { a, b }) { ledger.Queue(p.Id); ledger.StartConstruction(p.Id, wallet); }
        ledger.Complete(b.Id, null);
        ledger.Complete(a.Id, null);
        ledger.LatestApplied.Should().BeSameAs(a);
        ledger.Rollback(b.Id, wallet).Failure.Should().Be(ShipyardFailure.NotLatestApplied);
    }

    [Fact]
    public void ForbiddenTransitionsFail()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(1000);
        var p = ledger.CreateDraft("A", 10, null);
        ledger.StartConstruction(p.Id, wallet).Failure.Should().Be(ShipyardFailure.InvalidState);
        ledger.Complete(p.Id, null).Failure.Should().Be(ShipyardFailure.InvalidState);
        ledger.Rollback(p.Id, wallet).Failure.Should().Be(ShipyardFailure.InvalidState);
        ledger.Queue(p.Id);
        ledger.Queue(p.Id).Failure.Should().Be(ShipyardFailure.InvalidState);
        ledger.UpdateDraft(p.Id, 5, null).Failure.Should().Be(ShipyardFailure.InvalidState);
        ledger.Complete(p.Id, null).Failure.Should().Be(ShipyardFailure.InvalidState);
        ledger.StartConstruction(p.Id, wallet);
        ledger.StartConstruction(p.Id, wallet).Failure.Should().Be(ShipyardFailure.InvalidState);
        wallet.Balance.Should().Be(990);
    }

    [Fact]
    public void ProgrammingErrorsThrow()
    {
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(10);
        Assert.Throws<ArgumentException>(() => ledger.Queue(99));
        Assert.Throws<ArgumentException>(() => ledger.Cancel(99, wallet));
        Assert.Throws<ArgumentException>(() => ledger.CreateDraft("x", -1, null));
        var p = ledger.CreateDraft("x", 1, null);
        Assert.Throws<ArgumentException>(() => ledger.UpdateDraft(p.Id, -5, null));
    }

    [Fact]
    public void SaveLoadRoundTripsAndKeepsWorking()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var ledger = new ShipyardLedger();
        var wallet = new FakeWallet(5000);
        int a = Build(ledger, wallet, "A & <b>", 700);
        var modified = ShipyardFixtures.Clone(sub);
        modified.SetAttributeValue("price", "12345");
        var b = ledger.CreateDraft("B", 900, modified);
        ledger.Queue(b.Id);
        var c = ledger.CreateDraft("C", 50, null);
        var d = ledger.CreateDraft("D", 60, sub);
        ledger.Queue(d.Id);
        ledger.StartConstruction(d.Id, wallet);
        ledger.Cancel(c.Id, wallet);
        ledger.Complete(d.Id, sub).Success.Should().BeTrue();
        ledger.Rollback(d.Id, wallet).Success.Should().BeTrue();

        var saved = ledger.Save();
        var loaded = ShipyardLedger.Load(XElement.Parse(saved.ToString(SaveOptions.DisableFormatting)));
        XNode.DeepEquals(loaded.Save(), saved).Should().BeTrue();
        loaded.Plans.Select(p => (p.Id, p.Name, p.Cost, p.State))
            .Should().Equal(ledger.Plans.Select(p => (p.Id, p.Name, p.Cost, p.State)));
        XNode.DeepEquals(loaded.Get(b.Id).Design, modified).Should().BeTrue();
        XNode.DeepEquals(loaded.Get(d.Id).PreviousDesign, sub).Should().BeTrue();
        loaded.Get(d.Id).Receipts.Should().Equal(ledger.Get(d.Id).Receipts);

        // keeps working: ids and sequences continue, latest applied is still known
        var wallet2 = new FakeWallet(5000);
        var e = loaded.CreateDraft("E", 10, null);
        e.Id.Should().Be(ledger.CreateDraft("E", 10, null).Id);
        loaded.Queue(e.Id);
        loaded.StartConstruction(e.Id, wallet2);
        e.Receipts.Single().Sequence.Should().Be(ledger.Plans.SelectMany(p => p.Receipts).Max(r => r.Sequence) + 1);
        loaded.Complete(e.Id, null);
        loaded.LatestApplied.Should().BeSameAs(e);
        loaded.Rollback(a, wallet2).Failure.Should().Be(ShipyardFailure.NotLatestApplied);
        loaded.Rollback(e.Id, wallet2).Success.Should().BeTrue();
        loaded.Rollback(a, wallet2).Success.Should().BeTrue();
        wallet2.Balance.Should().Be(5000 + 700);
    }

    [Fact]
    public void LoadRejectsMalformedData()
    {
        Assert.Throws<FormatException>(() => ShipyardLedger.Load(new XElement("Other")));
        var saved = new ShipyardLedger().Save();
        saved.SetAttributeValue("nextid", "abc");
        Assert.Throws<FormatException>(() => ShipyardLedger.Load(saved));
    }
}
