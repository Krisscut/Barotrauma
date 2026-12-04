// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;
using Xunit.Abstractions;

namespace TestProject.Shipyard;

public class ShipyardValidatorTests
{
    private readonly ITestOutputHelper output;
    public ShipyardValidatorTests(ITestOutputHelper output) { this.output = output; }

    private sealed class FakePower : IShipyardPowerData
    {
        public float? GetMaxPowerOutput(string identifier) => identifier == "reactor1" ? 5000f : null;
        public float? GetPowerConsumption(string identifier) => identifier == "pump" ? 300f : null;
    }

    private static XElement Sub(params object[] children) => new XElement("Submarine", children);
    private static XElement Hull(int id, string rect) => new XElement("Hull", new XAttribute("ID", id), new XAttribute("rect", rect));
    private static XElement Spawn(int id) => new XElement("WayPoint", new XAttribute("ID", id), new XAttribute("spawn", "Human"));
    private static XElement Gap(int id, string rect, bool horizontal) =>
        new XElement("Gap", new XAttribute("ID", id), new XAttribute("horizontal", horizontal ? "true" : "false"), new XAttribute("rect", rect));
    private static XElement Wire(int id, string nodes = "0;0;10;10") =>
        new XElement("Item", new XAttribute("identifier", "wire"), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"),
            new XElement("Wire", new XAttribute("nodes", nodes)));
    private static XElement Panel(int id, params int[] wireIds) =>
        new XElement("Item", new XAttribute("identifier", "box"), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"),
            new XElement("ConnectionPanel", wireIds.Select(w => new XElement("input", new XAttribute("name", "c" + w), new XElement("link", new XAttribute("w", w))))));
    private static XElement Port(int id, string rect) =>
        new XElement("Item", new XAttribute("identifier", "dock"), new XAttribute("ID", id), new XAttribute("rect", rect), new XElement("DockingPort"));
    private static XElement Door(int id, string rect, int gapId) =>
        new XElement("Item", new XAttribute("identifier", "hatch"), new XAttribute("ID", id), new XAttribute("rect", rect),
            new XAttribute("linked", gapId.ToString()), new XElement("Door"));
    private static XElement PowerItem(int id, string identifier) =>
        new XElement("Item", new XAttribute("identifier", identifier), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"));

    private static IReadOnlyList<ShipyardIssue> Run(XElement design, XElement? current = null, IShipyardPowerData? power = null) =>
        ShipyardValidator.Validate(design, current, power);

    private static XElement ValidBase(params object[] extra) => Sub(new object[] { Hull(1, "0,100,100,100"), Spawn(2) }.Concat(extra).ToArray());

    [Fact]
    public void NoHull_Reported_AsError()
    {
        var issues = Run(Sub(Spawn(2)));
        issues.Should().ContainSingle(i => i.Code == ShipyardIssueCode.NoHull && i.Severity == ShipyardIssueSeverity.Error);
        Run(ValidBase()).Should().BeEmpty();
    }

    [Fact]
    public void NoHumanSpawnPoint_Reported_AsError()
    {
        var onlyPath = Sub(Hull(1, "0,100,100,100"), new XElement("WayPoint", new XAttribute("ID", 3), new XAttribute("spawn", "Path")));
        Run(onlyPath).Should().ContainSingle(i => i.Code == ShipyardIssueCode.NoHumanSpawnPoint && i.Severity == ShipyardIssueSeverity.Error);
        Run(ValidBase()).Should().BeEmpty();
    }

    [Fact]
    public void DanglingWire_OneEnd_ZeroEnds_MissingTarget()
    {
        // wire 10 connected twice: fine
        Run(ValidBase(Wire(10), Panel(11, 10, 10))).Should().BeEmpty();
        // wire 10 connected once
        var issues = Run(ValidBase(Wire(10), Panel(11, 10)));
        issues.Should().ContainSingle().Which.Should().Match<ShipyardIssue>(i =>
            i.Code == ShipyardIssueCode.DanglingWire && i.Severity == ShipyardIssueSeverity.Warning && i.EntityIds.SequenceEqual(new ushort[] { 10 }));
        // wire placed (has nodes) but not connected at all
        Run(ValidBase(Wire(10))).Should().ContainSingle(i => i.Code == ShipyardIssueCode.DanglingWire);
        // spare wire with no nodes and no link is ignored
        Run(ValidBase(Wire(10, ""))).Should().BeEmpty();
        // link to a wire that does not exist
        var missing = Run(ValidBase(Panel(11, 99)));
        missing.Should().ContainSingle(i => i.Code == ShipyardIssueCode.DanglingWire && i.EntityIds.SequenceEqual(new ushort[] { 11, 99 }));
    }

    [Fact]
    public void DockingPortMoved_And_Removed()
    {
        var current = ValidBase(Port(20, "0,0,10,10"));
        Run(ValidBase(Port(20, "0,0,10,10")), current).Should().BeEmpty();

        var moved = Run(ValidBase(Port(20, "5,0,10,10")), current);
        moved.Should().ContainSingle(i => i.Code == ShipyardIssueCode.DockingPortMoved && i.Severity == ShipyardIssueSeverity.Error && i.EntityIds[0] == 20);

        var removed = Run(ValidBase(), current);
        removed.Should().ContainSingle(i => i.Code == ShipyardIssueCode.DockingPortRemoved && i.Severity == ShipyardIssueSeverity.Error && i.EntityIds[0] == 20);

        // without a current design, no docking check
        Run(ValidBase()).Should().BeEmpty();
        // a new port is fine
        Run(ValidBase(Port(21, "0,0,1,1")), current).Should().ContainSingle(i => i.Code == ShipyardIssueCode.DockingPortRemoved);
    }

    [Fact]
    public void PossibleLeak_GapOnOneHullOnly()
    {
        // hull spans x 0..100, y 100..0. A vertical wall gap at x=100..110 (horizontal gap) touching the hull on its left only.
        var leak = Run(ValidBase(Gap(30, "100,60,10,20", horizontal: true)));
        leak.Should().ContainSingle(i => i.Code == ShipyardIssueCode.PossibleLeak && i.Severity == ShipyardIssueSeverity.Warning && i.EntityIds[0] == 30);

        // a second hull on the other side: room to room, no leak
        var twoHulls = Sub(Hull(1, "0,100,100,100"), Hull(3, "110,100,100,100"), Spawn(2), Gap(30, "100,60,10,20", horizontal: true));
        Run(twoHulls).Should().BeEmpty();

        // vertical gap in a floor, hull above only
        Run(ValidBase(Gap(31, "40,0,20,10", horizontal: false))).Should().ContainSingle(i => i.Code == ShipyardIssueCode.PossibleLeak);
    }

    [Fact]
    public void PossibleLeak_NotReported_WithDoorOrFloatingGap()
    {
        // door linked by the linked attribute
        Run(ValidBase(Gap(30, "100,60,10,20", true), Door(40, "100,60,10,20", 30))).Should().BeEmpty();
        // door with the same rect but without linked attribute
        var door = Door(40, "100,60,10,20", 0);
        door.Attribute("linked")!.Remove();
        Run(ValidBase(Gap(30, "100,60,10,20", true), door)).Should().BeEmpty();
        // gap touching no hull at all
        Run(ValidBase(Gap(30, "500,60,10,20", true))).Should().BeEmpty();
        // disabled gap
        var disabled = Gap(30, "100,60,10,20", true);
        disabled.SetAttributeValue("IsDisabled", "true");
        Run(ValidBase(disabled)).Should().BeEmpty();
    }

    [Fact]
    public void MalformedData_DoesNotThrow()
    {
        var bad = ValidBase(new XElement("Gap", new XAttribute("ID", 30), new XAttribute("rect", "abc")),
            new XElement("Hull", new XAttribute("ID", "x")),
            new XElement("Item", new XAttribute("ID", "zz"), new XElement("DockingPort")),
            Panel(11, 5));
        bad.Elements("Item").Last().Element("ConnectionPanel")!.Add(new XElement("link", new XAttribute("w", "nope")));
        var current = ValidBase(Port(20, "oops"));
        var issues = Run(bad, current, new FakePower());
        issues.Should().Contain(i => i.Code == ShipyardIssueCode.MalformedData);
        issues.Should().Contain(i => i.Code == ShipyardIssueCode.DockingPortRemoved);
    }

    [Fact]
    public void PowerDeficit_OnlyWithPowerData()
    {
        var consumers = ValidBase(PowerItem(50, "pump"), PowerItem(51, "pump"));
        Run(consumers).Should().BeEmpty();
        Run(consumers, null, new FakePower()).Should().ContainSingle(i => i.Code == ShipyardIssueCode.PowerDeficit && i.Severity == ShipyardIssueSeverity.Warning);
        Run(ValidBase(PowerItem(50, "pump"), PowerItem(52, "reactor1")), null, new FakePower()).Should().BeEmpty();
        Run(ValidBase(), null, new FakePower()).Should().BeEmpty();
    }

    [Fact]
    public void Result_IsOrderedByCode_ThenEntityId()
    {
        var design = Sub(Gap(32, "100,60,10,20", true), Panel(11, 99), Panel(10, 98));
        var issues = Run(design);
        issues.Select(i => i.Code).Should().BeInAscendingOrder();
        var dangling = issues.Where(i => i.Code == ShipyardIssueCode.DanglingWire).ToList();
        dangling.Select(i => i.EntityIds[0]).Should().Equal(new ushort[] { 10, 11 });
        issues.Should().BeEquivalentTo(Run(design), o => o.WithStrictOrdering());
    }

    public static IEnumerable<object[]> Fixtures() => new[]
    {
        new object[] { ShipyardFixtures.PowerTestSub },
        new object[] { ShipyardFixtures.PipeTestSub },
        new object[] { ShipyardFixtures.GapTestSub },
        new object[] { ShipyardFixtures.PathFindingSub },
    };

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void RealFixtures_HaveNoErrors(string fixture)
    {
        var sub = ShipyardFixtures.LoadSub(fixture);
        var issues = Run(sub, ShipyardFixtures.Clone(sub));
        foreach (var i in issues) { output.WriteLine($"{fixture}: {i.Code} {i.Severity} [{string.Join(",", i.EntityIds)}] {i.Detail}"); }
        issues.Where(i => i.Severity == ShipyardIssueSeverity.Error).Should().BeEmpty();
    }

    [Fact]
    public void RealFixture_WithoutHulls_GivesNoHull()
    {
        var sub = ShipyardFixtures.Clone(ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub));
        sub.Elements("Hull").Remove();
        Run(sub).Should().Contain(i => i.Code == ShipyardIssueCode.NoHull && i.Severity == ShipyardIssueSeverity.Error);
    }

    [Fact]
    public void RealFixture_WithoutHumanSpawn_GivesError()
    {
        var sub = ShipyardFixtures.Clone(ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub));
        sub.Elements("WayPoint").Where(w => (string?)w.Attribute("spawn") == "Human").Remove();
        Run(sub).Should().Contain(i => i.Code == ShipyardIssueCode.NoHumanSpawnPoint);
    }

    [Fact]
    public void RealFixture_MovedAndRemovedDockingPort()
    {
        var current = ShipyardFixtures.LoadSub(ShipyardFixtures.PipeTestSub);
        var port = current.Elements("Item").First(e => e.Element("DockingPort") != null);
        ushort id = ushort.Parse((string)port.Attribute("ID")!);

        var moved = ShipyardFixtures.Clone(current);
        var movedPort = moved.Elements("Item").First(e => (string?)e.Attribute("ID") == id.ToString());
        movedPort.SetAttributeValue("rect", "1,2,3,4");
        Run(moved, current).Should().Contain(i => i.Code == ShipyardIssueCode.DockingPortMoved && i.EntityIds[0] == id);

        var removed = ShipyardFixtures.Clone(current);
        removed.Elements("Item").First(e => (string?)e.Attribute("ID") == id.ToString()).Remove();
        Run(removed, current).Should().Contain(i => i.Code == ShipyardIssueCode.DockingPortRemoved && i.EntityIds[0] == id);
    }

    [Fact]
    public void RealFixture_BrokenWire_GivesDanglingWire()
    {
        var sub = ShipyardFixtures.Clone(ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub));
        var link = sub.Descendants("link").First(l => l.Attribute("w") != null);
        ushort wire = ushort.Parse((string)link.Attribute("w")!);
        link.Remove();
        Run(sub).Should().Contain(i => i.Code == ShipyardIssueCode.DanglingWire && i.EntityIds.Contains(wire));
    }
}
