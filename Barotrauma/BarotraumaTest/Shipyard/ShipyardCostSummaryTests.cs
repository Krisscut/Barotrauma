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

public class ShipyardCostSummaryTests
{
    private sealed class FlatPrices : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => 10;
        public int GetModificationPrice(XElement before, XElement after) => 1;
    }

    private sealed class FakeRecipes : IShipyardMaterialProvider
    {
        public IReadOnlyList<ShipyardMaterial>? GetBuildMaterials(XElement entity) => ((string?)entity.Attribute("identifier")) switch
        {
            "wire" => new[] { new ShipyardMaterial("copper", 1), new ShipyardMaterial("plastic", 1) },
            "junctionbox" => new[] { new ShipyardMaterial("Steel", 2), new ShipyardMaterial("copper", 2) },
            "pump" => new[] { new ShipyardMaterial("steel", 3) },
            "bad" => new[] { new ShipyardMaterial("steel", -1) },
            "cabinet" => new[] { new ShipyardMaterial("steel", 1) },
            "wrench" => new[] { new ShipyardMaterial("steel", 1) },
            _ => null
        };
    }

    /// <summary>A storage holding fixed amounts; never changes.</summary>
    private sealed class FakeStorage : IShipyardStorage
    {
        private readonly Dictionary<string, int> stock = new(StringComparer.OrdinalIgnoreCase);
        public int HasCalls;
        public FakeStorage(params (string Key, int Amount)[] items) { foreach (var (k, a) in items) { stock[k] = a; } }
        public bool Has(IReadOnlyList<ShipyardMaterial> materials)
        {
            HasCalls++;
            return materials.All(m => stock.TryGetValue(m.Key, out int a) && a >= m.Amount);
        }
        public bool TryTake(IReadOnlyList<ShipyardMaterial> materials) => throw new InvalidOperationException("The summary must not take anything.");
        public void Return(IReadOnlyList<ShipyardMaterial> materials) => throw new InvalidOperationException("The summary must not return anything.");
    }

    private static XElement Sub(params object[] children) => new XElement("Submarine", children);
    private static XElement Item(int id, string identifier, params object[] content) =>
        new XElement("Item", new XAttribute("identifier", identifier), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"), content);

    private static ShipyardCostSummary Summary(XElement before, XElement after, ShipyardRemovalRefund refund = ShipyardRemovalRefund.Materials, IShipyardStorage? storage = null) =>
        ShipyardCostSummary.Compute(before, after, new FakeRecipes(), new FlatPrices(), refund, prefabs: null, storage: storage);

    [Fact]
    public void NoChange_IsEmptyAndValid()
    {
        var design = Sub(Item(1, "pump"));
        var summary = Summary(design, new XElement(design));

        summary.Lines.Should().BeEmpty();
        summary.ToTake.Should().BeEmpty();
        summary.ToReturn.Should().BeEmpty();
        summary.Money.Should().Be(0);
        summary.Issues.Should().BeEmpty();
        summary.IsValid.Should().BeTrue();
        summary.StorageConnected.Should().BeFalse();
        summary.CanTake.Should().BeNull();
    }

    [Fact]
    public void AddedParts_AreNeeded_RemovedParts_AreRefunded_AndNettedPerKeyCaseInsensitively()
    {
        var before = Sub(Item(1, "pump"), Item(2, "wire"));
        var after = Sub(Item(3, "junctionbox"), Item(4, "wire"));

        var summary = Summary(before, after);

        summary.Lines.Should().Equal(
            new ShipyardCostLine("copper", 3, 1, null),
            new ShipyardCostLine("plastic", 1, 1, null),
            new ShipyardCostLine("Steel", 2, 3, null));
        summary.ToTake.Should().Equal(new ShipyardMaterial("copper", 2));
        summary.ToReturn.Should().Equal(new ShipyardMaterial("Steel", 1));
        summary.Count(ShipyardChangeKind.Added).Should().Be(2);
        summary.Count(ShipyardChangeKind.Removed).Should().Be(2);
        summary.Money.Should().Be(20, "the money price of the diff is kept as secondary information");
    }

    [Fact]
    public void RefundNone_GivesNothingBack()
    {
        var summary = Summary(Sub(Item(1, "pump")), Sub(Item(2, "wire")), ShipyardRemovalRefund.None);

        summary.Lines.Should().OnlyContain(l => l.Refunded == 0);
        summary.ToReturn.Should().BeEmpty();
        summary.ToTake.Should().Equal(new ShipyardMaterial("copper", 1), new ShipyardMaterial("plastic", 1));
    }

    [Fact]
    public void ReplacedPart_IsBilledAndItsOldPartRefunded()
    {
        var summary = Summary(Sub(Item(1, "pump")), Sub(Item(1, "junctionbox")));

        summary.Count(ShipyardChangeKind.Replaced).Should().Be(1);
        summary.Lines.Should().Equal(
            new ShipyardCostLine("copper", 2, 0, null),
            new ShipyardCostLine("Steel", 2, 3, null));
    }

    [Fact]
    public void RemovedPartsWithoutMaterialCost_AreCounted_HullsAreIgnored()
    {
        var before = Sub(Item(1, "reactor"), new XElement("Hull", new XAttribute("ID", 2)));
        var summary = Summary(before, Sub());

        summary.UnrefundedRemovals.Should().Be(1);
        summary.Lines.Should().BeEmpty();
    }

    [Fact]
    public void UnbuildableParts_AreIssues_AndMakeThePlanInvalid()
    {
        var summary = Summary(Sub(), Sub(Item(1, "reactor")));

        summary.Bill.Unbuildable.Should().HaveCount(1);
        summary.Issues.Select(i => i.Code).Should().Equal(ShipyardIssueCode.Unbuildable);
        summary.IsValid.Should().BeFalse();
    }

    [Fact]
    public void RuleIssues_ComeFirst_ThenUnbuildable()
    {
        var after = Sub(
            Item(1, "cabinet", new XElement("ItemContainer", new XAttribute("contained", "2"))),
            Item(2, "wrench"),
            Item(3, "reactor"));

        var summary = Summary(Sub(), after);

        summary.RuleIssues.Select(i => i.Code).Should().Contain(ShipyardIssueCode.ContentAdded);
        summary.Issues.Last().Code.Should().Be(ShipyardIssueCode.Unbuildable);
        summary.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Storage_GivesAvailabilityPerLineAndForTheWholePlan_WithoutTakingAnything()
    {
        var storage = new FakeStorage(("copper", 5), ("steel", 1));
        var summary = Summary(Sub(), Sub(Item(1, "junctionbox")), storage: storage);

        summary.StorageConnected.Should().BeTrue();
        summary.Lines.Should().Equal(
            new ShipyardCostLine("copper", 2, 0, true),
            new ShipyardCostLine("Steel", 2, 0, false));
        summary.CanTake.Should().BeFalse();
    }

    [Fact]
    public void Storage_NothingToTake_CanTake_AndRefundLinesHaveNoAvailability()
    {
        var storage = new FakeStorage();
        var summary = Summary(Sub(Item(1, "pump")), Sub(), storage: storage);

        summary.Lines.Should().Equal(new ShipyardCostLine("steel", 0, 3, null));
        summary.CanTake.Should().BeTrue();
    }

    [Fact]
    public void NegativeRefundAmount_Throws()
    {
        Action act = () => Summary(Sub(Item(1, "bad")), Sub());
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void DuplicateIds_Throw()
    {
        Action act = () => Summary(Sub(), Sub(Item(1, "wire"), Item(1, "pump")));
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CostLine_NetToTakeToReturn()
    {
        var line = new ShipyardCostLine("steel", 2, 5, null);
        line.Net.Should().Be(-3);
        line.ToTake.Should().Be(0);
        line.ToReturn.Should().Be(3);
    }

    [Fact]
    public void RemovableEntityIds_AreTheNewContentsLooseItemsAndResources_NotTheContainers()
    {
        var issues = new[]
        {
            new ShipyardIssue(ShipyardIssueCode.ContentAdded, ShipyardIssueSeverity.Error, new ushort[] { 7, 1 }, ""),
            new ShipyardIssue(ShipyardIssueCode.LooseItemAdded, ShipyardIssueSeverity.Error, new ushort[] { 3 }, ""),
            new ShipyardIssue(ShipyardIssueCode.ResourceAdded, ShipyardIssueSeverity.Error, new ushort[] { 5 }, ""),
            new ShipyardIssue(ShipyardIssueCode.LooseItemAdded, ShipyardIssueSeverity.Error, new ushort[] { 3 }, "twice"),
            new ShipyardIssue(ShipyardIssueCode.UpgradeAdded, ShipyardIssueSeverity.Error, new ushort[] { 9 }, ""),
            new ShipyardIssue(ShipyardIssueCode.LockedPropertyChanged, ShipyardIssueSeverity.Error, new ushort[] { 10 }, ""),
            new ShipyardIssue(ShipyardIssueCode.ItemSwapChanged, ShipyardIssueSeverity.Error, new ushort[] { 11 }, ""),
            new ShipyardIssue(ShipyardIssueCode.Unbuildable, ShipyardIssueSeverity.Error, new ushort[] { 12 }, ""),
            new ShipyardIssue(ShipyardIssueCode.NoHull, ShipyardIssueSeverity.Error, Array.Empty<ushort>(), ""),
        };

        ShipyardCostSummary.RemovableEntityIds(issues).Should().Equal((ushort)3, (ushort)5, (ushort)7);
    }
}
