// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardRulesTests
{
    private static XElement Sub(params object[] children) => new XElement("Submarine", children);

    private static XElement Cabinet(int id, string contained, bool? spawnedFlag = null)
    {
        var container = new XElement("ItemContainer", new XAttribute("contained", contained));
        if (spawnedFlag.HasValue) { container.Add(new XAttribute("AlwaysContainedItemsSpawned", spawnedFlag.Value)); }
        return new XElement("Item", new XAttribute("identifier", "mediumsteelcabinet"), new XAttribute("ID", id), new XAttribute("rect", "0,0,10,10"), container);
    }

    private static XElement Tool(int id, string identifier = "wrench", bool attached = false) =>
        new XElement("Item", new XAttribute("identifier", identifier), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"),
            new XElement("Holdable", new XAttribute("attached", attached)));

    private static XElement Machine(int id, string identifier = "pump", params XElement[] children) =>
        new XElement("Item", new XAttribute("identifier", identifier), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"), children);

    private static XElement Upgrade(string identifier, int level) =>
        new XElement("Upgrade", new XAttribute("identifier", identifier), new XAttribute("level", level));

    [Fact]
    public void NewItemInCabinet_IsContentAdded()
    {
        var current = Sub(Cabinet(1, ","));
        var design = Sub(Cabinet(1, "2,"), Tool(2));

        var issues = ShipyardRules.Check(design, current);

        issues.Should().ContainSingle(i => i.Code == ShipyardIssueCode.ContentAdded)
            .Which.EntityIds.Should().Equal((ushort)2, (ushort)1);
        issues.Single().Severity.Should().Be(ShipyardIssueSeverity.Error);
        issues.Should().NotContain(i => i.Code == ShipyardIssueCode.LooseItemAdded, "a contained item is reported once, as content");
    }

    [Fact]
    public void ExistingContents_MovedToAnotherCabinet_AreAllowed()
    {
        var current = Sub(Cabinet(1, "3,"), Cabinet(2, ","), Tool(3));
        var design = Sub(Cabinet(1, ","), Cabinet(2, "3,"), Tool(3));

        ShipyardRules.Check(design, current).Should().BeEmpty();
    }

    [Fact]
    public void NewCabinetWithNewContents_ReportsTheContentsOnly()
    {
        var design = Sub(Cabinet(5, "6;7,8"), Tool(6), Tool(7), Tool(8, "fuelrod"));

        var issues = ShipyardRules.Check(design, Sub());

        issues.Select(i => (i.Code, i.EntityIds[0])).Should().Equal(
            (ShipyardIssueCode.ContentAdded, (ushort)6), (ShipyardIssueCode.ContentAdded, (ushort)7), (ShipyardIssueCode.ContentAdded, (ushort)8));
    }

    [Fact]
    public void ReusedIdWithAnotherIdentifier_IsNew()
    {
        var current = Sub(Cabinet(1, "2,"), Tool(2, "wrench"));
        var design = Sub(Cabinet(1, "2,"), Tool(2, "plasmacutter"));

        ShipyardRules.Check(design, current).Should().ContainSingle(i => i.Code == ShipyardIssueCode.ContentAdded);
    }

    [Fact]
    public void LooseNewTool_IsReported_AttachedOrWireOrMachineIsNot()
    {
        var wire = new XElement("Item", new XAttribute("identifier", "wire"), new XAttribute("ID", 13), new XAttribute("rect", "0,0,1,1"),
            new XElement("Holdable"), new XElement("Wire", new XAttribute("nodes", "0;0;1;1")));
        var door = Machine(14, "door", new XElement("Door")); // Door derives from Pickable in code, but saves as <Door>
        var design = Sub(Tool(10), Tool(11, "walllamp", attached: true), Machine(12), wire, door,
            Machine(15, "divingsuit", new XElement("Wearable")));

        var issues = ShipyardRules.Check(design, Sub());

        issues.Select(i => (i.Code, i.EntityIds[0])).Should().Equal(
            (ShipyardIssueCode.LooseItemAdded, (ushort)10), (ShipyardIssueCode.LooseItemAdded, (ushort)15));
    }

    [Fact]
    public void ExistingLooseTool_IsAllowed()
    {
        var current = Sub(Tool(10));
        var moved = Tool(10);
        moved.SetAttributeValue("rect", "50,50,1,1");

        ShipyardRules.Check(Sub(moved), current).Should().BeEmpty();
    }

    [Fact]
    public void Upgrades_HigherThanCurrent_OrOnNewEntity_AreReported()
    {
        var current = Sub(Machine(1, "pump", Upgrade("increasepumpspeed", 2)));
        var design = Sub(
            Machine(1, "pump", Upgrade("increasepumpspeed", 2)),   // unchanged
            Machine(2, "pump", Upgrade("increasepumpspeed", 2)),   // copy of the upgraded pump
            new XElement("Structure", new XAttribute("identifier", "wall"), new XAttribute("ID", 3), Upgrade("reinforcedhull", 1)));

        var issues = ShipyardRules.Check(design, current);

        issues.Select(i => (i.Code, i.EntityIds[0])).Should().Equal(
            (ShipyardIssueCode.UpgradeAdded, (ushort)2), (ShipyardIssueCode.UpgradeAdded, (ushort)3));

        var raised = Sub(Machine(1, "pump", Upgrade("increasepumpspeed", 3)));
        ShipyardRules.Check(raised, current).Should().ContainSingle(i => i.Code == ShipyardIssueCode.UpgradeAdded);
        var lowered = Sub(Machine(1, "pump", Upgrade("increasepumpspeed", 1)));
        ShipyardRules.Check(lowered, current).Should().BeEmpty();
    }

    [Fact]
    public void StripAddedContents_RemovesNewContentsRecursively_KeepsExisting()
    {
        var toolbox = new XElement("Item", new XAttribute("identifier", "toolbox"), new XAttribute("ID", 4), new XAttribute("rect", "0,0,1,1"),
            new XElement("Holdable"), new XElement("ItemContainer", new XAttribute("contained", "5;3,,")));
        var current = Sub(Cabinet(1, "3,"), Tool(3));
        var design = Sub(Cabinet(1, "4,2"), Tool(2), Tool(3), toolbox, Tool(5));

        var stripped = ShipyardRules.StripAddedContents(design, current);

        stripped.Elements().Select(e => (int)e.Attribute("ID")!).Should().Equal(1, 3);
        stripped.Elements().First().Element("ItemContainer")!.Attribute("contained")!.Value.Should().Be(",");
        ShipyardRules.Check(stripped, current).Should().BeEmpty();
        design.Elements().Should().HaveCount(5, "the input is not modified");
    }

    [Fact]
    public void RestoreSpawnFlags_PutsBackTheFlagOfExistingContainers()
    {
        var current = Sub(Cabinet(1, ",", spawnedFlag: true), Cabinet(2, ","));
        var design = Sub(Cabinet(1, ","), Cabinet(2, ",", spawnedFlag: true), Cabinet(3, ",", spawnedFlag: true));

        var restored = ShipyardRules.RestoreSpawnFlags(design, current);

        bool? Flag(int id) => (bool?)restored.Elements().Single(e => (int)e.Attribute("ID")! == id)
            .Element("ItemContainer")!.Attribute("AlwaysContainedItemsSpawned");
        Flag(1).Should().BeTrue("the editor cleared it on load");
        Flag(2).Should().BeNull();
        Flag(3).Should().BeTrue("new containers are left as saved");
    }

    [Fact]
    public void MalformedData_DoesNotThrow()
    {
        var design = Sub(new XElement("Item", new XAttribute("ID", "x")), Cabinet(1, "a;;70000,2"),
            new XElement("Item", new XAttribute("ID", 2), new XElement("Upgrade", new XAttribute("level", "high"))));

        var act = () => { ShipyardRules.Check(design, null); ShipyardRules.StripAddedContents(design, null); };

        act.Should().NotThrow();
    }

    [Fact]
    public void FixtureSub_AgainstItself_HasNoIssues()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);

        ShipyardRules.Check(ShipyardFixtures.Clone(sub), sub).Should().BeEmpty();
    }
}
