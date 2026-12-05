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

    private sealed class NoPrices : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => 0;
        public int GetModificationPrice(XElement before, XElement after) => 0;
    }

    private static ShipyardDiff Diff(XElement a, XElement b) => ShipyardDiff.Compute(a, b, new NoPrices());

    /// <summary>A later load of <paramref name="design"/>: IDs given out again, entities reordered, and one item's state changed by the round.</summary>
    private static XElement LaterRound(XElement design, out string changedItemIdentifier)
    {
        var later = ShipyardEntityMatchTests.Reloaded(design);
        var item = later.Elements("Item").Last();
        item.SetAttributeValue("roundstate", "changed");
        changedItemIdentifier = (string)item.Attribute("identifier")!;
        return later;
    }

    [Fact]
    public void RebaseReplaysOnlyTheDraftsEditsOnALaterRound()
    {
        // playtest 2026-12-05: restoring the whole draft brought back the earlier round's pump and light states
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = ShipyardFixtures.Clone(sub);
        var wall = edited.Elements("Structure").First();
        string wallIdentifier = (string)wall.Attribute("identifier")!;
        wall.Remove();
        var draft = new ShipyardDraft("k", "PowerTestSub", DateTime.UtcNow, "editor closed", sub, edited);
        var opened = LaterRound(sub, out _);

        var rebased = draft.Rebase(opened, out int skipped);

        skipped.Should().Be(0);
        Diff(opened, rebased).Changes.Should().ContainSingle()
            .Which.Should().Match<ShipyardChange>(c => c.Kind == ShipyardChangeKind.Removed && c.Identifier == wallIdentifier);
        rebased.Elements("Item").Count(e => (string?)e.Attribute("roundstate") == "changed").Should().Be(1);
        draft.IsWorthOffering(opened).Should().BeTrue();
        draft.BaseChanged(opened).Should().BeTrue();
    }

    [Fact]
    public void RebaseOnTheSameRoundGivesTheDraft()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = Edited(sub);
        var wireNodes = edited.Elements("Item").SelectMany(i => i.Elements()).First(c => c.Name.LocalName == "Wire" && c.Attribute("nodes") != null);
        wireNodes.SetAttributeValue("nodes", (string)wireNodes.Attribute("nodes")! + ";0;0");
        var draft = new ShipyardDraft("k", "PowerTestSub", DateTime.UtcNow, "autosave", sub, edited);

        ShipyardDraft.Differs(draft.Rebase(sub, out _), edited).Should().BeFalse();
        ShipyardDraft.Differs(draft.Rebase(ShipyardEntityMatchTests.Reloaded(sub), out _), edited).Should().BeFalse();
    }

    [Fact]
    public void AddedEntitiesGetFreeIdsAndReferencesFollow()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = ShipyardFixtures.Clone(sub);
        int maxId = edited.Elements().Select(e => (int?)e.Attribute("ID") ?? 0).Max();
        var anchor = edited.Elements("Item").First();
        // a new lamp linked to an existing item, and a new crate containing a new wrench
        edited.Add(new XElement("Item", new XAttribute("identifier", "lamp"), new XAttribute("testmark", "lamp"), new XAttribute("ID", maxId + 1), new XAttribute("rect", "0,0,16,16"),
            new XAttribute("linked", (string)anchor.Attribute("ID")!)));
        edited.Add(new XElement("Item", new XAttribute("identifier", "metalcrate"), new XAttribute("testmark", "metalcrate"), new XAttribute("ID", maxId + 2), new XAttribute("rect", "40,0,32,32"),
            new XElement("ItemContainer", new XAttribute("contained", (maxId + 3).ToString()))));
        edited.Add(new XElement("Item", new XAttribute("identifier", "wrench"), new XAttribute("testmark", "wrench"), new XAttribute("ID", maxId + 3), new XAttribute("rect", "40,0,16,16")));
        var draft = new ShipyardDraft("k", "PowerTestSub", DateTime.UtcNow, "autosave", sub, edited);
        var opened = ShipyardEntityMatchTests.Reloaded(sub);

        var rebased = draft.Rebase(opened, out _);

        var ids = rebased.Elements().Select(e => (string?)e.Attribute("ID")).Where(id => id != null).ToList();
        ids.Should().OnlyHaveUniqueItems();
        var anchorInOpened = ShipyardEntityMatch.Compute(sub, opened).OldToNew[ushort.Parse((string)anchor.Attribute("ID")!)];
        rebased.Elements("Item").Single(e => (string?)e.Attribute("testmark") == "lamp").Attribute("linked")!.Value.Should().Be(anchorInOpened.ToString());
        string wrenchId = (string)rebased.Elements("Item").Single(e => (string?)e.Attribute("testmark") == "wrench").Attribute("ID")!;
        rebased.Elements("Item").Single(e => (string?)e.Attribute("testmark") == "metalcrate").Element("ItemContainer")!.Attribute("contained")!.Value.Should().Be(wrenchId);
        Diff(opened, rebased).Changes.Should().HaveCount(3).And.OnlyContain(c => c.Kind == ShipyardChangeKind.Added);
    }

    [Fact]
    public void EditOfAPartThatIsGoneIsSkipped()
    {
        var sub = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = ShipyardFixtures.Clone(sub);
        var moved = edited.Elements("Item").First();
        moved.SetAttributeValue("rect", "9999,9999,16,16");
        var draft = new ShipyardDraft("k", "PowerTestSub", DateTime.UtcNow, "autosave", sub, edited);
        var opened = ShipyardFixtures.Clone(sub);
        opened.Elements("Item").First().Remove();

        var rebased = draft.Rebase(opened, out int skipped);

        skipped.Should().Be(1);
        ShipyardDraft.Differs(opened, rebased).Should().BeFalse();
        draft.IsWorthOffering(opened).Should().BeFalse();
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
