// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

public class ShipyardDraftTests
{
    private static XElement Edited(XElement design)
    {
        var edited = ShipyardFixtures.Clone(design);
        int newId = edited.Elements().Select(e => (int?)e.Attribute("ID") ?? 0).Max() + 1;
        edited.Add(new XElement("Item", new XAttribute("identifier", "lamp"), new XAttribute("ID", newId), new XAttribute("rect", "0,0,16,16")));
        return edited;
    }

    [Fact]
    public void UnchangedDesignIsNotWorthOffering()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var draft = new ShipyardDraft("k", "PowerTestSub", DateTime.UtcNow, "autosave", sub, ShipyardFixtures.Clone(sub));
        draft.IsWorthOffering(sub).Should().BeFalse();
        draft.BaseChanged(sub).Should().BeFalse();
    }

    [Fact]
    public void EditedDesignIsWorthOfferingAndBaseChangeIsSeen()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var draft = new ShipyardDraft("k", "PowerTestSub", DateTime.UtcNow, "autosave", sub, Edited(sub));
        draft.IsWorthOffering(sub).Should().BeTrue();
        // the server's plan already holds the edited design: nothing to restore, but the base differs
        draft.IsWorthOffering(draft.Design).Should().BeFalse();
        draft.BaseChanged(draft.Design).Should().BeTrue();
    }

    [Fact]
    public void RoundTripsCompressed()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var saved = new DateTime(2026, 12, 5, 10, 30, 0, DateTimeKind.Utc);
        var draft = new ShipyardDraft("sp-Save-5_Barsuk", "Barsuk", saved, "editor closed", sub, Edited(sub));

        using var stream = new MemoryStream();
        draft.Write(stream);
        stream.Position = 0;
        var read = ShipyardDraft.Read(stream);

        read.Should().NotBeNull();
        read!.Key.Should().Be("sp-Save-5_Barsuk");
        read.SubmarineName.Should().Be("Barsuk");
        read.Reason.Should().Be("editor closed");
        read.SavedUtc.Should().Be(saved);
        ShipyardDraft.Differs(read.Design, draft.Design).Should().BeFalse();
        ShipyardDraft.Differs(read.BaseDesign, sub).Should().BeFalse();
    }

    [Fact]
    public void RejectsOtherXml()
    {
        ShipyardDraft.FromXml(null).Should().BeNull();
        ShipyardDraft.FromXml(new XElement("Submarine")).Should().BeNull();
        ShipyardDraft.FromXml(new XElement(ShipyardDraft.ElementName, new XElement("Base", new XElement("Submarine")))).Should().BeNull();
    }

    [Fact]
    public void KeysAreSafeFileNames()
    {
        ShipyardDraft.MakeKey("sp", "Save 5", "Barsuk/II:test").Should().Be("sp_Save-5_Barsuk-II-test");
        ShipyardDraft.MakeKey(new string('a', 300)).Length.Should().Be(120);
    }
}
