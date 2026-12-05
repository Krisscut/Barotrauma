// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
extern alias Server;

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using Server::Barotrauma.Shipyard;
using Xunit;

namespace TestProject.Shipyard;

/// <summary>
/// Designs loaded in different sessions: the same submarine with every ID given out again and the entities in another order,
/// as after a reload (playtest 2026-12-05: a restored draft showed "434 replaced" for a one-wall change).
/// </summary>
public class ShipyardEntityMatchTests
{
    private sealed class NoPrices : IShipyardPriceProvider
    {
        public int GetBuildPrice(XElement entity) => 0;
        public int GetModificationPrice(XElement before, XElement after) => 0;
    }

    /// <summary>A copy with every entity ID renumbered (reverse order, from 1) and every ID reference rewritten to match.</summary>
    internal static XElement Reloaded(XElement design)
    {
        var copy = ShipyardFixtures.Clone(design);
        var entities = copy.Elements().Where(e => e.Attribute("ID") != null).ToList();
        var map = new Dictionary<string, string>();
        int next = 1;
        foreach (var e in Enumerable.Reverse(entities)) { map[(string)e.Attribute("ID")!] = (next++).ToString(CultureInfo.InvariantCulture); }
        foreach (var e in entities)
        {
            e.SetAttributeValue("ID", map[(string)e.Attribute("ID")!]);
            foreach (var element in e.DescendantsAndSelf())
            {
                foreach (var attr in element.Attributes().Where(a => ShipyardEntityMatch.IsIdReference(element.Name.LocalName, a.Name.LocalName)))
                {
                    attr.Value = Rewrite(attr.Value, map);
                }
            }
        }
        // entities saved in another order
        var reordered = entities.OrderBy(e => (string?)e.Attribute("identifier"), StringComparer.Ordinal).ThenByDescending(e => e.Name.LocalName).ToList();
        foreach (var e in entities) { e.Remove(); }
        copy.Add(reordered);
        return copy;
    }

    private static string Rewrite(string value, Dictionary<string, string> map)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < value.Length)
        {
            if (!char.IsDigit(value[i])) { sb.Append(value[i++]); continue; }
            int start = i;
            while (i < value.Length && char.IsDigit(value[i])) { i++; }
            string token = value.Substring(start, i - start);
            sb.Append(map.TryGetValue(token, out var mapped) ? mapped : token);
        }
        return sb.ToString();
    }

    private static ShipyardDiff Diff(XElement a, XElement b) => ShipyardDiff.Compute(a, b, new NoPrices());

    [Theory]
    [InlineData(ShipyardFixtures.PowerTestSub)]
    [InlineData(ShipyardFixtures.PipeTestSub)]
    [InlineData(ShipyardFixtures.PathFindingSub)]
    [InlineData("[DebugOnlyTest]Lighting stress (10000 lights)")]
    public void ReloadedDesignHasNoChanges(string fixture)
    {
        var original = ShipyardFixtures.LoadSub(fixture);
        var reloaded = Reloaded(original);

        ShipyardEntityMatch.Compute(original, reloaded).IsPositional.Should().BeTrue();
        Diff(original, reloaded).Changes.Should().BeEmpty();
    }

    [Fact]
    public void OneRemovedWallIsTheOnlyChangeAfterAReload()
    {
        var original = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = ShipyardFixtures.Clone(original);
        var wall = edited.Elements("Structure").First();
        string identifier = (string)wall.Attribute("identifier")!;
        wall.Remove();

        var diff = Diff(Reloaded(original), edited);

        diff.Changes.Should().ContainSingle().Which.Should().Match<ShipyardChange>(c => c.Kind == ShipyardChangeKind.Removed && c.Identifier == identifier);
    }

    [Fact]
    public void RewiredWireIsModifiedAfterAReload()
    {
        var original = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = ShipyardFixtures.Clone(original);
        var wireNodes = edited.Elements("Item").SelectMany(i => i.Elements()).First(c => c.Name.LocalName == "Wire" && c.Attribute("nodes") != null);
        wireNodes.SetAttributeValue("nodes", (string)wireNodes.Attribute("nodes")! + ";0;0");

        var diff = Diff(Reloaded(original), edited);

        diff.Changes.Should().ContainSingle().Which.Kind.Should().Be(ShipyardChangeKind.Modified);
    }

    [Fact]
    public void NewToolIsTheOnlyRuleIssueAfterAReload()
    {
        var original = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var edited = ShipyardFixtures.Clone(original);
        int newId = edited.Elements().Select(e => (int?)e.Attribute("ID") ?? 0).Max() + 1;
        edited.Add(new XElement("Item", new XAttribute("identifier", "wrench"), new XAttribute("ID", newId), new XAttribute("rect", "10,10,16,16"),
            new XElement("Holdable", new XAttribute("attached", "false"))));

        var issues = ShipyardRules.Check(edited, Reloaded(original));

        issues.Should().ContainSingle().Which.Code.Should().Be(ShipyardIssueCode.LooseItemAdded);
    }

    [Fact]
    public void SameSessionDesignsStillMatchById()
    {
        var original = ShipyardFixtures.LoadSub(ShipyardFixtures.PowerTestSub);
        var moved = ShipyardFixtures.Clone(original);
        var item = moved.Elements("Item").First();
        item.SetAttributeValue("rect", "9999,9999,16,16");

        var match = ShipyardEntityMatch.Compute(original, moved);

        match.IsPositional.Should().BeFalse();
        ushort id = ushort.Parse((string)item.Attribute("ID")!, CultureInfo.InvariantCulture);
        match.TryGetOldId(id, out ushort oldId).Should().BeTrue();
        oldId.Should().Be(id);
        Diff(original, moved).Changes.Should().ContainSingle().Which.Kind.Should().Be(ShipyardChangeKind.Modified);
    }

    [Fact]
    public void ReferencesOfUnmatchedEntitiesNeverEqualOldIds()
    {
        var before = new XElement("Submarine", new XElement("Item", new XAttribute("ID", 1), new XAttribute("identifier", "a")));
        var after = new XElement("Submarine", new XElement("Item", new XAttribute("ID", 1), new XAttribute("identifier", "a")),
            new XElement("Item", new XAttribute("ID", 2), new XAttribute("identifier", "b")));
        var match = ShipyardEntityMatch.Compute(before, after);
        match.TranslateReferences("1,2").Should().Be("1,+2");
        ShipyardEntityMatch.IsIdReference("link", "w").Should().BeTrue();
        ShipyardEntityMatch.IsIdReference("WayPoint", "linkedto3").Should().BeTrue();
        ShipyardEntityMatch.IsIdReference("Item", "linkedtoX").Should().BeFalse();
        ShipyardEntityMatch.IsIdReference("Item", "rect").Should().BeFalse();
    }
}
