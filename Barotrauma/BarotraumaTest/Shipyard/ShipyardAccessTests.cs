// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardAccessTests
{
    [Fact]
    public void NotOffered_IsHidden_EvenWithEverything()
    {
        ShipyardAccess.Evaluate(offered: false, hasShipyardModule: true, researchFinished: true, bypassRequirements: true)
            .State.Should().Be(ShipyardAccessState.Hidden);
    }

    [Fact]
    public void NoModule_IsHidden()
    {
        ShipyardAccess.Evaluate(offered: true, hasShipyardModule: false, researchFinished: true, bypassRequirements: false)
            .State.Should().Be(ShipyardAccessState.Hidden);
    }

    [Fact]
    public void ModuleWithoutResearch_IsLockedWithReason()
    {
        var result = ShipyardAccess.Evaluate(offered: true, hasShipyardModule: true, researchFinished: false, bypassRequirements: false);
        result.State.Should().Be(ShipyardAccessState.Locked);
        result.Reason.Should().Be(ShipyardAccess.MissingResearchReason);
    }

    [Fact]
    public void ModuleWithUnreadableResearch_IsLocked()
    {
        var result = ShipyardAccess.Evaluate(offered: true, hasShipyardModule: true, researchFinished: null, bypassRequirements: false);
        result.State.Should().Be(ShipyardAccessState.Locked);
        result.Reason.Should().Be(ShipyardAccess.ResearchUnknownReason);
    }

    [Fact]
    public void ModuleAndResearch_IsAvailable()
    {
        ShipyardAccess.Evaluate(offered: true, hasShipyardModule: true, researchFinished: true, bypassRequirements: false)
            .IsAvailable.Should().BeTrue();
    }

    [Fact]
    public void Bypass_IgnoresModuleAndResearch()
    {
        ShipyardAccess.Evaluate(offered: true, hasShipyardModule: false, researchFinished: null, bypassRequirements: true)
            .IsAvailable.Should().BeTrue();
    }

    [Theory]
    [InlineData("submarineupgraderworkstation", true)]
    [InlineData("SubmarineMerchantWorkstation", true)]
    [InlineData("outpostterminal", false)]
    [InlineData("chefsworkstation", false)]
    public void ShipyardModuleItems(string identifier, bool expected)
    {
        ShipyardAccess.IsShipyardModuleItem(identifier).Should().Be(expected);
    }
}
