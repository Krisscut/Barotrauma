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
using ServerItem = Server::Barotrauma.Item;
using ServerComponents = Server::Barotrauma.Items.Components;

namespace TestProject.Shipyard;

/// <summary>The balance rules that need prefab data (ResourceAdded, LockedPropertyChanged) and the item swap rule.</summary>
public class ShipyardPrefabRulesTests
{
    /// <summary>
    /// Ores and the detonator are resources; locked properties: the item's healthmultiplier and nonInteractable (prefab: 1, false),
    /// the reactor's MaxPowerOutput (prefab: 5000), the engine's MaxForce (unknown prefab value).
    /// </summary>
    private sealed class FakePolicy : IShipyardPrefabPolicy
    {
        public bool IsResourceOrCarried(string itemIdentifier) => itemIdentifier is "diamond" or "detonator";

        public bool IsLockedProperty(string itemIdentifier, string elementName, string attributeName) =>
            (elementName, attributeName.ToLowerInvariant()) is ("Item", "healthmultiplier") or ("Item", "noninteractable")
                or ("Item", "rotation") or ("Reactor", "maxpoweroutput") or ("Engine", "maxforce") or ("ItemLabel", "text");

        public string? GetPrefabValue(string itemIdentifier, string elementName, string attributeName) =>
            (elementName, attributeName.ToLowerInvariant()) switch
            {
                ("Item", "healthmultiplier") => "1",
                ("Item", "noninteractable") => "False",
                ("Reactor", "maxpoweroutput") => "5000",
                _ => null
            };
    }

    private static IShipyardPrefabPolicy Policy => new FakePolicy();

    private static XElement Sub(params object[] children) => new XElement("Submarine", children);

    private static XElement Item(int id, string identifier, params object[] content) =>
        new XElement("Item", new XAttribute("identifier", identifier), new XAttribute("ID", id), new XAttribute("rect", "0,0,1,1"), content);

    private static XElement Ore(int id, bool attached = true) => Item(id, "diamond", new XElement("Holdable", new XAttribute("attached", attached)));

    private static XElement Reactor(int id, string? maxPower, params object[] itemAttributes)
    {
        var reactor = new XElement("Reactor");
        if (maxPower != null) { reactor.Add(new XAttribute("MaxPowerOutput", maxPower)); }
        return Item(id, "reactor1", itemAttributes, reactor);
    }

    private static IEnumerable<ShipyardIssueCode> Codes(IEnumerable<ShipyardIssue> issues) => issues.Select(i => i.Code);

    [Fact]
    public void ExistingCallers_WithoutPolicy_DoNotRunThePrefabChecks()
    {
        var design = Sub(Ore(1), Reactor(2, "99999"));

        ShipyardRules.Check(design, Sub()).Should().BeEmpty();
        Codes(ShipyardRules.Check(design, Sub(), Policy)).Should().Equal(ShipyardIssueCode.ResourceAdded, ShipyardIssueCode.LockedPropertyChanged);
    }

    [Fact]
    public void NewAttachedResource_IsResourceAdded_ExistingOrDeviceIsNot()
    {
        var current = Sub(Ore(1));
        var design = Sub(Ore(1), Ore(2), Item(3, "button", new XElement("Holdable", new XAttribute("attached", true))),
            Item(4, "detonator", new XElement("Holdable", new XAttribute("attached", true))));

        var issues = ShipyardRules.CheckResources(design, current, Policy).ToList();

        issues.Select(i => i.EntityIds[0]).Should().Equal((ushort)2, (ushort)4);
        issues.Should().OnlyContain(i => i.Code == ShipyardIssueCode.ResourceAdded && i.Severity == ShipyardIssueSeverity.Error);
    }

    [Fact]
    public void LooseOrContainedResource_IsReportedOnce_ByTheOtherRules()
    {
        var cabinet = Item(1, "mediumsteelcabinet", new XElement("ItemContainer", new XAttribute("contained", "3,")));
        var design = Sub(cabinet, Ore(2, attached: false), Ore(3));

        Codes(ShipyardRules.Check(design, Sub(), Policy)).Should().Equal(ShipyardIssueCode.ContentAdded, ShipyardIssueCode.LooseItemAdded);
    }

    [Fact]
    public void ExistingItem_LockedPropertyChanged_IsReported()
    {
        var current = Sub(Reactor(1, "5000"));
        var design = Sub(Reactor(1, "20000"));

        var issue = ShipyardRules.CheckLockedProperties(design, current, Policy).Should().ContainSingle().Subject;
        issue.Code.Should().Be(ShipyardIssueCode.LockedPropertyChanged);
        issue.Severity.Should().Be(ShipyardIssueSeverity.Error);
        issue.EntityIds.Should().Equal((ushort)1);
        issue.Detail.Should().Contain("Reactor.MaxPowerOutput").And.Contain("5000").And.Contain("20000");
    }

    [Fact]
    public void ExistingItem_SameValueWrittenDifferently_IsNotAChange()
    {
        var current = Sub(Reactor(1, "5000", new XAttribute("healthmultiplier", "1.5")));
        var design = Sub(Reactor(1, "5000.0", new XAttribute("HealthMultiplier", "1.50")));

        ShipyardRules.CheckLockedProperties(design, current, Policy).Should().BeEmpty();
    }

    [Fact]
    public void ExistingItem_AttributeAddedOrRemoved_IsComparedWithThePrefabValue()
    {
        var current = Sub(Reactor(1, null), Reactor(2, "5000"), Reactor(3, "7000"));
        var design = Sub(Reactor(1, "5000"), Reactor(2, null), Reactor(3, null));

        ShipyardRules.CheckLockedProperties(design, current, Policy).Select(i => i.EntityIds[0]).Should().Equal((ushort)3);
    }

    [Fact]
    public void ExistingItem_UnknownPrefabValue_StillComparesBothSides()
    {
        var engine = (int id, string force) => Item(id, "engine", new XElement("Engine", new XAttribute("maxforce", force)));

        ShipyardRules.CheckLockedProperties(Sub(engine(1, "900")), Sub(engine(1, "500")), Policy).Should().ContainSingle();
        ShipyardRules.CheckLockedProperties(Sub(engine(1, "900")), Sub(), Policy).Should().BeEmpty("a new item is compared with the prefab value, unknown here");
    }

    [Fact]
    public void NewItem_LockedPropertyDifferentFromPrefab_IsReported()
    {
        var design = Sub(Reactor(1, "5000"), Reactor(2, "20000"), Reactor(3, "5000", new XAttribute("healthmultiplier", "3")),
            Reactor(4, "5000", new XAttribute("noninteractable", "true")));

        ShipyardRules.CheckLockedProperties(design, Sub(), Policy).Select(i => i.EntityIds[0]).Should().Equal((ushort)2, (ushort)3, (ushort)4);
    }

    [Fact]
    public void ReusedIdWithAnotherIdentifier_IsComparedWithThePrefab()
    {
        var current = Sub(Item(1, "reactor0", new XElement("Reactor", new XAttribute("MaxPowerOutput", "20000"))));
        var design = Sub(Reactor(1, "20000"));

        ShipyardRules.CheckLockedProperties(design, current, Policy).Should().ContainSingle()
            .Which.Detail.Should().Contain("New item");
    }

    [Fact]
    public void PlacementLabelsAndRuntimeState_AreAlwaysAllowed()
    {
        var current = Sub(Item(1, "reactor1", new XAttribute("rotation", "0"), new XAttribute("conditionpercentage", "100"),
            new XElement("Reactor", new XAttribute("MaxPowerOutput", "5000")), new XElement("ItemLabel", new XAttribute("text", "A"))));
        var design = Sub(Item(1, "reactor1", new XAttribute("rotation", "90"), new XAttribute("flippedx", "true"), new XAttribute("conditionpercentage", "20"),
            new XElement("Reactor", new XAttribute("MaxPowerOutput", "5000")), new XElement("ItemLabel", new XAttribute("text", "B"))));

        ShipyardRules.CheckLockedProperties(design, current, Policy).Should().BeEmpty();
    }

    [Fact]
    public void SecondComponentOfTheSameName_IsMatchedByPosition()
    {
        XElement TwoReactors(string first, string second) =>
            Item(1, "reactor1", new XElement("Reactor", new XAttribute("MaxPowerOutput", first)), new XElement("Reactor", new XAttribute("MaxPowerOutput", second)));

        ShipyardRules.CheckLockedProperties(Sub(TwoReactors("5000", "6000")), Sub(TwoReactors("5000", "6000")), Policy).Should().BeEmpty();
        ShipyardRules.CheckLockedProperties(Sub(TwoReactors("6000", "5000")), Sub(TwoReactors("5000", "6000")), Policy).Should().HaveCount(2);
    }

    [Fact]
    public void PendingSwap_AddedOrChanged_IsItemSwapChanged_KeptOrCancelledIsNot()
    {
        XElement Turret(int id, string? swap) => swap == null ? Item(id, "railgun") : Item(id, "railgun", new XAttribute("pendingswap", swap));
        var current = Sub(Turret(1, null), Turret(2, "coilgun"), Turret(3, "coilgun"), Turret(4, "coilgun"));
        var design = Sub(Turret(1, "coilgun"), Turret(2, "coilgun"), Turret(3, "pulselaser"), Turret(4, null), Turret(5, "coilgun"));

        var issues = ShipyardRules.Check(design, current);

        issues.Should().OnlyContain(i => i.Code == ShipyardIssueCode.ItemSwapChanged && i.Severity == ShipyardIssueSeverity.Error);
        issues.Select(i => i.EntityIds[0]).Should().Equal((ushort)1, (ushort)3, (ushort)5);
    }

    [Theory]
    [InlineData("5000", "5000.0", true)]
    [InlineData("0.1", "0.10001", true)]
    [InlineData("5000", "5001", false)]
    [InlineData("255,255,255,255", "255, 255, 255, 255", true)]
    [InlineData("1,2", "1,2,3", false)]
    [InlineData("smallitem,tool", "Tool;SmallItem", true)]
    [InlineData("smallitem,tool", "smallitem", false)]
    [InlineData("True", "true", true)]
    public void ValuesEqual(string a, string b, bool expected)
    {
        ShipyardRules.ValuesEqual(a, b).Should().Be(expected);
    }

    [Fact]
    public void NewIssueCodes_AreAtTheEnd()
    {
        var codes = Enum.GetValues<ShipyardIssueCode>();
        codes.TakeLast(4).Should().Equal(ShipyardIssueCode.Unbuildable, ShipyardIssueCode.ResourceAdded,
            ShipyardIssueCode.LockedPropertyChanged, ShipyardIssueCode.ItemSwapChanged);
    }

    // Game implementation: the parts that need no game content (reflection on the game classes, raw prefab XML).

    [Theory]
    [InlineData(typeof(ServerComponents.Reactor), "MaxPowerOutput", true)]      // Editable, inherited from ReactorBase
    [InlineData(typeof(ServerComponents.Engine), "maxforce", true)]
    [InlineData(typeof(ServerComponents.PowerContainer), "Capacity", true)]
    [InlineData(typeof(ServerItem), "NonInteractable", true)]
    [InlineData(typeof(ServerItem), "InvulnerableToDamage", true)]
    [InlineData(typeof(ServerComponents.DelayComponent), "Delay", false)]        // InGameEditable
    [InlineData(typeof(ServerComponents.Controller), "Output", false)]           // ConditionallyEditable, onlyInEditors: false
    [InlineData(typeof(ServerComponents.Pump), "MaxFlow", false)]                // not saved
    [InlineData(typeof(ServerComponents.Reactor), "NoSuchProperty", false)]
    public void PrefabRulesPolicy_LockedProperties(Type type, string property, bool locked)
    {
        PrefabRulesPolicy.IsLockedProperty(type, property).Should().Be(locked);
    }

    [Fact]
    public void PrefabRulesPolicy_ByElementName_IncludesHealthMultiplier()
    {
        var policy = new PrefabRulesPolicy();

        policy.IsLockedProperty("reactor1", "Reactor", "maxpoweroutput").Should().BeTrue();
        policy.IsLockedProperty("anything", "Item", "healthmultiplier").Should().BeTrue();
        policy.IsLockedProperty("anything", "NoSuchComponent", "Capacity").Should().BeFalse();
    }

    [Fact]
    public void PrefabRulesPolicy_PrefabValue_IsTheConfigAttribute_ElseTheDefault_AsSaved()
    {
        PrefabRulesPolicy.GetPrefabValue(typeof(ServerComponents.Engine), new XElement("Engine", new XAttribute("maxforce", "1500.0")), "MaxForce")
            .Should().Be("1500");
        PrefabRulesPolicy.GetPrefabValue(typeof(ServerComponents.PowerContainer), new XElement("PowerContainer"), "capacity")
            .Should().Be("10");
        PrefabRulesPolicy.GetPrefabValue(typeof(ServerItem), new XElement("Item"), "NonInteractable").Should().Be("False");
        PrefabRulesPolicy.GetPrefabValue(typeof(ServerItem), new XElement("Item", new XAttribute("spritecolor", "1.0,0.0,0.0,1.0")), "SpriteColor")
            .Should().Be("255,0,0,255");
        PrefabRulesPolicy.GetPrefabValue(typeof(ServerItem), new XElement("Item"), "NoSuchProperty").Should().BeNull();
    }

    [Fact]
    public void PrefabRulesPolicy_Resources_FromPrefabData()
    {
        XElement Config(params object[] components) => new XElement("Item", components);

        PrefabRulesPolicy.IsResourceConfig(Config(new XElement("Holdable", new XAttribute("attachable", "true"), new XAttribute("reattachable", "false"))))
            .Should().BeTrue("an ore");
        PrefabRulesPolicy.IsResourceConfig(Config(new XElement("Holdable", new XAttribute("attachable", "true")), new XElement("ItemCatalogBlueprint")))
            .Should().BeTrue("a Home & Harbor catalogue item");
        PrefabRulesPolicy.IsResourceConfig(Config(new XElement("Holdable", new XAttribute("Attachable", "True"))))
            .Should().BeFalse("a button");
        PrefabRulesPolicy.IsResourceConfig(Config(new XElement("Holdable", new XAttribute("reattachable", "false"))))
            .Should().BeFalse("not attachable: a loose item, reported by LooseItemAdded");
        PrefabRulesPolicy.IsCarriedItem("TimedDetonator").Should().BeTrue();
        PrefabRulesPolicy.IsCarriedItem("button").Should().BeFalse();
    }
}
