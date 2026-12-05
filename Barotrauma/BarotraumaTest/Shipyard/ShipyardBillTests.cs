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

public class ShipyardBillTests
{
    private sealed class ZeroPrices : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => 0;
        public int GetModificationPrice(XElement before, XElement after) => 0;
    }

    /// <summary>Recipes like the vanilla ones: a wire is 1 copper and 1 plastic... A wall has none.</summary>
    private sealed class FakeRecipes : IShipyardMaterialProvider
    {
        public IReadOnlyList<ShipyardMaterial>? GetBuildMaterials(XElement entity) => ((string?)entity.Attribute("identifier")) switch
        {
            "wire" => new[] { new ShipyardMaterial("copper", 1), new ShipyardMaterial("Plastic", 1) },
            "button" => new[] { new ShipyardMaterial("plastic", 1), new ShipyardMaterial("copper", 1), new ShipyardMaterial("tag:fuel", 0) },
            "junctionbox" => new[] { new ShipyardMaterial("steel", 2), new ShipyardMaterial("copper", 2) },
            "bad" => new[] { new ShipyardMaterial("steel", -1) },
            _ => null
        };
    }

    private static XElement Sub(params object[] children) => new XElement("Submarine", children);
    private static XElement Item(int id, string identifier, string rect = "0,0,1,1") =>
        new XElement("Item", new XAttribute("identifier", identifier), new XAttribute("ID", id), new XAttribute("rect", rect));

    private static ShipyardBill Bill(XElement before, XElement after) =>
        ShipyardBill.Compute(ShipyardDiff.Compute(before, after, new ZeroPrices()), new FakeRecipes());

    [Fact]
    public void AddedItems_ArePaidWithTheirRecipe_TotalsAreSummedCaseInsensitively()
    {
        var before = Sub(Item(1, "junctionbox"));
        var after = Sub(Item(1, "junctionbox"), Item(2, "wire"), Item(3, "wire"), Item(4, "button"), Item(5, "junctionbox"));

        var bill = Bill(before, after);

        bill.Lines.Select(l => l.Change.Id).Should().Equal((ushort)2, (ushort)3, (ushort)4, (ushort)5);
        bill.Totals.Should().Equal(
            new ShipyardMaterial("copper", 5), new ShipyardMaterial("Plastic", 3), new ShipyardMaterial("steel", 2));
        bill.Lines.Single(l => l.Change.Id == 4).Materials.Should().HaveCount(2, "zero amounts are dropped");
    }

    [Fact]
    public void EntitiesWithoutMaterials_AreUnbuildable_HullsGapsWaypointsAreNotBilled()
    {
        var after = Sub(new XElement("Structure", new XAttribute("identifier", "wall"), new XAttribute("ID", 1)), Item(2, "reactor1"),
            new XElement("Hull", new XAttribute("ID", 3), new XAttribute("rect", "0,0,100,100")),
            new XElement("Gap", new XAttribute("ID", 4)), new XElement("WayPoint", new XAttribute("ID", 5)));

        var bill = Bill(Sub(), after);

        bill.IsEmpty.Should().BeTrue();
        bill.Lines.Select(l => l.Change.Id).Should().Equal((ushort)1, (ushort)2);
        bill.Unbuildable.Should().HaveCount(2);
        bill.Issues.Select(i => (i.Code, i.Severity, i.EntityIds[0])).Should().Equal(
            (ShipyardIssueCode.Unbuildable, ShipyardIssueSeverity.Error, (ushort)1),
            (ShipyardIssueCode.Unbuildable, ShipyardIssueSeverity.Error, (ushort)2));
    }

    [Theory]
    [InlineData("0,0,128,64", 1024, 8)]
    [InlineData("10,-5,100,10", 1024, 1)]   // rounded up
    [InlineData("0,0,1,1", 1024, 1)]        // at least one
    [InlineData("0,0,1025,1", 1024, 2)]
    public void ByArea_RoundsUp(string rect, int units, int expected)
    {
        var wall = new XElement("Structure", new XAttribute("identifier", "wall"), new XAttribute("ID", 1), new XAttribute("rect", rect));

        ShipyardBill.ByArea(wall, "steel", units).Should().Equal(new ShipyardMaterial("steel", expected));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("0,0,10")]
    [InlineData("0,0,0,10")]
    [InlineData("0,0,a,10")]
    public void ByArea_MalformedRect_IsNull(string? rect)
    {
        var wall = new XElement("Structure", new XAttribute("ID", 1));
        if (rect != null) { wall.SetAttributeValue("rect", rect); }

        ShipyardBill.ByArea(wall, "steel", 1024).Should().BeNull();
    }

    [Fact]
    public void RemovedMovedAndReplacedItems()
    {
        var before = Sub(Item(1, "junctionbox"), Item(2, "button"), Item(3, "wire"));
        var after = Sub(Item(1, "junctionbox", rect: "50,50,1,1"), Item(2, "junctionbox"));

        var bill = Bill(before, after);

        bill.Lines.Should().ContainSingle().Which.Change.Kind.Should().Be(ShipyardChangeKind.Replaced);
        bill.Totals.Should().Equal(new ShipyardMaterial("copper", 2), new ShipyardMaterial("steel", 2));
    }

    [Fact]
    public void NegativeAmount_Throws()
    {
        var act = () => Bill(Sub(), Sub(Item(1, "bad")));
        act.Should().Throw<InvalidOperationException>();
    }
}
