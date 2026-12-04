// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
extern alias Server;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardDiffTests
{
    private sealed class FakePrices : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => 100;
        public int GetModificationPrice(XElement before, XElement after) => 7;
    }

    private static readonly IShipyardPriceProvider Prices = new FakePrices();

    private static XElement Sub() => ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);

    private static XElement EntityById(XElement root, string id) => root.Elements().First(e => (string?)e.Attribute("ID") == id);

    private static XElement FirstItem(XElement root) => root.Elements("Item").First();

    private static ShipyardDiff Diff(XElement a, XElement b) => ShipyardDiff.Compute(a, b, Prices);

    [Fact]
    public void IdenticalDesignsGiveEmptyDiff()
    {
        var sub = Sub();
        var diff = Diff(sub, ShipyardFixtures.Clone(sub));
        diff.IsEmpty.Should().BeTrue();
        diff.Changes.Should().BeEmpty();
        diff.TotalPrice.Should().Be(0);
    }

    [Fact]
    public void SameFixtureLoadedTwiceGivesEmptyDiff()
    {
        Diff(Sub(), Sub()).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void AddedItemIsPriced()
    {
        var before = Sub();
        var after = ShipyardFixtures.Clone(before);
        ushort newId = (ushort)(before.Elements().Max(e => (int)(ushort)(int)e.Attribute("ID")!) + 1);
        after.Add(new XElement("Item", new XAttribute("identifier", "battery"), new XAttribute("ID", newId), new XAttribute("rect", "0,0,10,10")));

        var diff = Diff(before, after);
        diff.Changes.Should().ContainSingle();
        var c = diff.Changes[0];
        c.Kind.Should().Be(ShipyardChangeKind.Added);
        c.Id.Should().Be(newId);
        c.ElementName.Should().Be("Item");
        c.Identifier.Should().Be("battery");
        c.Before.Should().BeNull();
        c.After.Should().NotBeNull();
        diff.TotalPrice.Should().Be(100);
        diff.Removed.Should().BeEmpty();
    }

    [Fact]
    public void RemovedItemIsListedButNeverPriced()
    {
        var before = Sub();
        var after = ShipyardFixtures.Clone(before);
        var victim = FirstItem(after);
        ushort id = (ushort)(int)victim.Attribute("ID")!;
        victim.Remove();

        var diff = Diff(before, after);
        diff.Changes.Should().ContainSingle();
        diff.Changes[0].Kind.Should().Be(ShipyardChangeKind.Removed);
        diff.Changes[0].Id.Should().Be(id);
        diff.Changes[0].Price.Should().Be(0);
        diff.Removed.Should().ContainSingle().Which.Id.Should().Be(id);
        diff.TotalPrice.Should().Be(0);
    }

    [Fact]
    public void MovedItemIsModified()
    {
        var before = Sub();
        var after = ShipyardFixtures.Clone(before);
        var item = FirstItem(after);
        var rect = ((string)item.Attribute("rect")!).Split(',');
        rect[0] = (int.Parse(rect[0]) + 16).ToString();
        item.SetAttributeValue("rect", string.Join(",", rect));

        var diff = Diff(before, after);
        diff.Changes.Should().ContainSingle();
        diff.Changes[0].Kind.Should().Be(ShipyardChangeKind.Modified);
        diff.Changes[0].Id.Should().Be((ushort)(int)item.Attribute("ID")!);
        diff.Changes[0].Before.Should().NotBeNull();
        diff.Changes[0].After.Should().NotBeNull();
        diff.TotalPrice.Should().Be(7);
    }

    [Fact]
    public void RewiringALinkIsModified()
    {
        var before = Sub();
        var after = ShipyardFixtures.Clone(before);
        var link = after.Descendants("link").First(l => l.Attribute("w") != null);
        var owner = link.Ancestors("Item").First();
        string old = (string)link.Attribute("w")!;
        link.SetAttributeValue("w", old == "1" ? "2" : "1");

        var diff = Diff(before, after);
        diff.Changes.Should().ContainSingle();
        diff.Changes[0].Kind.Should().Be(ShipyardChangeKind.Modified);
        diff.Changes[0].Id.Should().Be((ushort)(int)owner.Attribute("ID")!);
    }

    [Fact]
    public void ChangedIdentifierIsReplacedAndPricedAsBuild()
    {
        var before = Sub();
        var after = ShipyardFixtures.Clone(before);
        var item = FirstItem(after);
        item.SetAttributeValue("identifier", "somethingelse_" + (string)item.Attribute("identifier")!);

        var diff = Diff(before, after);
        diff.Changes.Should().ContainSingle();
        diff.Changes[0].Kind.Should().Be(ShipyardChangeKind.Replaced);
        diff.Changes[0].Identifier.Should().StartWith("somethingelse_");
        diff.TotalPrice.Should().Be(100);
    }

    [Fact]
    public void ChangedElementNameIsReplaced()
    {
        var before = new XElement("Submarine", new XElement("Hull", new XAttribute("ID", 5)));
        var after = new XElement("Submarine", new XElement("Gap", new XAttribute("ID", 5)));
        var diff = Diff(before, after);
        diff.Changes.Should().ContainSingle().Which.Kind.Should().Be(ShipyardChangeKind.Replaced);
    }

    [Fact]
    public void IgnoredAttributesAndRootAttributesDoNotCount()
    {
        var before = Sub();
        var after = ShipyardFixtures.Clone(before);
        after.SetAttributeValue("checkval", "123");
        after.SetAttributeValue("name", "Renamed");
        after.SetAttributeValue("price", "99999");
        var item = FirstItem(after);
        item.SetAttributeValue("conditionpercentage", "13");
        item.SetAttributeValue("HasBeenInstantiatedOnce", "True");
        item.SetAttributeValue("markedfordeconstruction", "true");
        foreach (var hull in after.Elements("Hull")) { hull.SetAttributeValue("water", "1234"); hull.SetAttributeValue("Oxygen", "5"); }

        Diff(before, after).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void IgnoredAttributesAlsoApplyToComponents()
    {
        var before = new XElement("Submarine",
            new XElement("Item", new XAttribute("ID", 1), new XAttribute("identifier", "reactor1"),
                new XElement("Reactor", new XAttribute("FissionRate", "10"), new XAttribute("MaxPowerOutput", "5000"))));
        var after = new XElement(before);
        after.Descendants("Reactor").First().SetAttributeValue("FissionRate", "90");
        Diff(before, after).IsEmpty.Should().BeTrue();

        after.Descendants("Reactor").First().SetAttributeValue("MaxPowerOutput", "6000");
        Diff(before, after).Changes.Should().ContainSingle().Which.Kind.Should().Be(ShipyardChangeKind.Modified);
    }

    [Fact]
    public void RealAttributeChangeIsModified()
    {
        var before = new XElement("Submarine", new XElement("Hull", new XAttribute("ID", 1), new XAttribute("rect", "0,0,1,1"), new XAttribute("water", "0")));
        var after = new XElement(before);
        after.Element("Hull")!.SetAttributeValue("RoomName", "x");
        Diff(before, after).Changes.Should().ContainSingle().Which.Kind.Should().Be(ShipyardChangeKind.Modified);
    }

    [Fact]
    public void AttributeOrderDoesNotMatter()
    {
        var before = new XElement("Submarine",
            new XElement("Item", new XAttribute("ID", 1), new XAttribute("identifier", "a"), new XAttribute("rect", "1,2,3,4"), new XAttribute("Tags", "x")));
        var after = new XElement("Submarine",
            new XElement("Item", new XAttribute("Tags", "x"), new XAttribute("rect", "1,2,3,4"), new XAttribute("identifier", "a"), new XAttribute("ID", 1)));
        Diff(before, after).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void ChangesAreOrderedById()
    {
        var before = new XElement("Submarine");
        var after = new XElement("Submarine",
            new XElement("Hull", new XAttribute("ID", 30)),
            new XElement("Hull", new XAttribute("ID", 4)),
            new XElement("Hull", new XAttribute("ID", 17)));
        Diff(before, after).Changes.Select(c => (int)c.Id).Should().Equal(4, 17, 30);
        Diff(before, after).TotalPrice.Should().Be(300);
    }

    [Fact]
    public void MixedChangesTotalOnlyCountsPaidChanges()
    {
        var before = new XElement("Submarine",
            new XElement("Hull", new XAttribute("ID", 1), new XAttribute("rect", "0,0,1,1")),
            new XElement("Hull", new XAttribute("ID", 2)));
        var after = new XElement("Submarine",
            new XElement("Hull", new XAttribute("ID", 1), new XAttribute("rect", "5,0,1,1")),
            new XElement("Gap", new XAttribute("ID", 3)));
        var diff = Diff(before, after);
        diff.Changes.Select(c => c.Kind).Should().Equal(ShipyardChangeKind.Modified, ShipyardChangeKind.Removed, ShipyardChangeKind.Added);
        diff.TotalPrice.Should().Be(107);
    }

    [Fact]
    public void DuplicateIdsThrow()
    {
        var ok = new XElement("Submarine", new XElement("Hull", new XAttribute("ID", 1)));
        var dup = new XElement("Submarine", new XElement("Hull", new XAttribute("ID", 1)), new XElement("Gap", new XAttribute("ID", 1)));
        Action a = () => Diff(ok, dup);
        a.Should().Throw<ArgumentException>().WithMessage("*duplicate*1*");
        Action b = () => Diff(dup, ok);
        b.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void MissingIdThrows()
    {
        var ok = new XElement("Submarine");
        var bad = new XElement("Submarine", new XElement("Hull"));
        Action a = () => Diff(ok, bad);
        a.Should().Throw<ArgumentException>().WithMessage("*ID*");
    }

    [Fact]
    public void NegativePriceThrows()
    {
        var before = new XElement("Submarine");
        var after = new XElement("Submarine", new XElement("Hull", new XAttribute("ID", 1)));
        Action a = () => ShipyardDiff.Compute(before, after, new NegativePrices());
        a.Should().Throw<InvalidOperationException>();
    }

    private sealed class NegativePrices : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => -1;
        public int GetModificationPrice(XElement before, XElement after) => -1;
    }
}
