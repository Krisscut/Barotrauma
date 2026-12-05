// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardSettingsTests
{
    private static readonly string[] NoCategories = Array.Empty<string>();

    [Fact]
    public void DefaultsHideOnlyLooseItems()
    {
        var settings = new ShipyardSettings();
        settings.Decide("wrench", new[] { "Equipment" }, isLoose: true).Should().Be(ShipyardVisibilityReason.LooseItem);
        settings.Decide("junctionbox", new[] { "Electrical" }, isLoose: false).Should().Be(ShipyardVisibilityReason.Default);
    }

    [Fact]
    public void LooseItemsCanBeShown()
    {
        var settings = new ShipyardSettings { HideLooseItems = false };
        settings.Decide("wrench", NoCategories, isLoose: true).Should().Be(ShipyardVisibilityReason.Default);
    }

    [Fact]
    public void HiddenCategoryHidesAnyItemInIt()
    {
        var settings = new ShipyardSettings();
        settings.HiddenCategories.Add("material");
        settings.Decide("titaniumore", new[] { "Material" }, isLoose: false).Should().Be(ShipyardVisibilityReason.HiddenCategory);
        settings.Decide("pump", new[] { "Machine", "Material" }, isLoose: false).Should().Be(ShipyardVisibilityReason.HiddenCategory);
        settings.Decide("pump", new[] { "Machine" }, isLoose: false).Should().Be(ShipyardVisibilityReason.Default);
    }

    [Fact]
    public void AllowedItemWinsOverEverything()
    {
        var settings = new ShipyardSettings();
        settings.HiddenCategories.Add("Material");
        settings.Allow("Titaniumore");
        settings.Decide("titaniumore", new[] { "Material" }, isLoose: true).Should().Be(ShipyardVisibilityReason.AllowedItem);
        ShipyardSettings.IsShown(ShipyardVisibilityReason.AllowedItem).Should().BeTrue();
    }

    [Fact]
    public void HideAllowAndResetAreExclusive()
    {
        var settings = new ShipyardSettings();
        settings.Allow("lamp");
        settings.Hide("lamp");
        settings.AllowedItems.Should().BeEmpty();
        settings.Decide("lamp", NoCategories, isLoose: false).Should().Be(ShipyardVisibilityReason.HiddenItem);
        settings.Allow("lamp");
        settings.HiddenItems.Should().BeEmpty();
        settings.Reset("LAMP");
        settings.AllowedItems.Should().BeEmpty();
        settings.Decide("lamp", NoCategories, isLoose: false).Should().Be(ShipyardVisibilityReason.Default);
    }

    [Fact]
    public void RoundTripsThroughXml()
    {
        var settings = new ShipyardSettings { HideLooseItems = false };
        settings.HiddenCategories.Add("Medical");
        settings.Hide("lamp");
        settings.Allow("wrench");

        var read = ShipyardSettings.FromXml(XElement.Parse(settings.ToXml().ToString()));

        read.HideLooseItems.Should().BeFalse();
        read.HiddenCategories.Should().BeEquivalentTo(new[] { "Medical" });
        read.HiddenItems.Should().BeEquivalentTo(new[] { "lamp" });
        read.AllowedItems.Should().BeEquivalentTo(new[] { "wrench" });
    }

    [Fact]
    public void MissingOrPartialXmlKeepsDefaults()
    {
        ShipyardSettings.FromXml(null).HideLooseItems.Should().BeTrue();
        var read = ShipyardSettings.FromXml(XElement.Parse("<ShipyardSettings><HiddenItem identifier=\" \"/><Other/></ShipyardSettings>"));
        read.HideLooseItems.Should().BeTrue();
        read.HiddenItems.Should().BeEmpty();
    }
}
