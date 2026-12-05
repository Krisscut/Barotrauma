// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
extern alias Server;

using System;
using FluentAssertions;
using Xunit;
using Server::Barotrauma.Shipyard;

namespace TestProject.Shipyard;

/// <summary>T51: who is in the shipyard and doing what (none / editing / testing a submarine).</summary>
public class ShipyardPresenceTests
{
    [Fact]
    public void UnknownPlayerIsNone()
    {
        new ShipyardPresence().Get(3).Should().Be(ShipyardPresenceState.None);
    }

    [Fact]
    public void EditingThenTestingThenBackToEditing()
    {
        var presence = new ShipyardPresence();
        presence.Set(3, ShipyardPresenceState.Editing).Should().BeTrue();
        presence.Set(3, ShipyardPresenceState.Editing).Should().BeFalse("nothing changed, nothing to send");
        presence.Set(3, ShipyardPresenceState.Testing).Should().BeTrue();
        presence.Get(3).Should().Be(ShipyardPresenceState.Testing);
        presence.Set(3, ShipyardPresenceState.Editing).Should().BeTrue();
        presence.Get(3).Should().Be(ShipyardPresenceState.Editing);
    }

    [Fact]
    public void NoneRemovesThePlayer()
    {
        var presence = new ShipyardPresence();
        presence.Set(3, ShipyardPresenceState.Testing);
        presence.Set(3, ShipyardPresenceState.None).Should().BeTrue();
        presence.Count.Should().Be(0);
    }

    [Fact]
    public void Labels()
    {
        ShipyardPresence.Label(ShipyardPresenceState.None).Should().BeNull();
        ShipyardPresence.Label(ShipyardPresenceState.Editing).Should().Be("In the shipyard");
        ShipyardPresence.Label(ShipyardPresenceState.Testing).Should().Be("Testing a submarine");
    }

    [Fact]
    public void EncodeDecodeRoundTrips()
    {
        var presence = new ShipyardPresence();
        presence.Set(7, ShipyardPresenceState.Testing);
        presence.Set(2, ShipyardPresenceState.Editing);
        var copy = new ShipyardPresence();
        copy.Set(9, ShipyardPresenceState.Editing); // replaced by the decoded list
        copy.Decode(presence.Encode());
        copy.Count.Should().Be(2);
        copy.Get(7).Should().Be(ShipyardPresenceState.Testing);
        copy.Get(2).Should().Be(ShipyardPresenceState.Editing);
        copy.Get(9).Should().Be(ShipyardPresenceState.None);
    }

    [Fact]
    public void EmptyListEncodesToOneByte()
    {
        new ShipyardPresence().Encode().Should().Equal(0);
        var presence = new ShipyardPresence();
        presence.Set(1, ShipyardPresenceState.Editing);
        presence.Decode(new byte[] { 0 });
        presence.Count.Should().Be(0);
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 1, 5 })]                 // too short
    [InlineData(new byte[] { 1, 5, 0 })]              // state None in the list
    [InlineData(new byte[] { 1, 5, 9 })]              // unknown state
    [InlineData(new byte[] { 2, 5, 1, 5, 2 })]        // same player twice
    public void MalformedDataIsRejectedAndChangesNothing(byte[] data)
    {
        var presence = new ShipyardPresence();
        presence.Set(4, ShipyardPresenceState.Editing);
        Action act = () => presence.Decode(data);
        act.Should().Throw<FormatException>();
        presence.Get(4).Should().Be(ShipyardPresenceState.Editing);
    }

    [Fact]
    public void UnknownStateCannotBeSet()
    {
        Action act = () => new ShipyardPresence().Set(1, (ShipyardPresenceState)9);
        act.Should().Throw<ArgumentOutOfRangeException>();
    }
}
