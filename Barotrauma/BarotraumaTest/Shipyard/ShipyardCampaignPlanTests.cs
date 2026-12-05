// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
extern alias Server;

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using FluentAssertions;
using Xunit;
using Server::Barotrauma.Shipyard;

namespace TestProject.Shipyard;

/// <summary>T51: the shipyard plan kept in the multiplayer campaign save, and its transfer format.</summary>
public class ShipyardCampaignPlanTests
{
    private sealed class FreeWallet : IShipyardWallet
    {
        public int Balance => int.MaxValue;
        public bool TryCharge(int amount) => true;
        public void Refund(int amount) { }
    }

    private static XElement Design(string name, int walls = 2) =>
        new XElement("Submarine", new XAttribute("name", name),
            Enumerable.Range(1, walls).Select(i => new XElement("Structure", new XAttribute("ID", i), new XAttribute("identifier", "wall"))));

    /// <summary>A campaign save element as written by the original game (no shipyard entry).</summary>
    private static XElement OriginalCampaignElement() =>
        new XElement("MultiPlayerCampaign",
            new XAttribute("purchasedlostshuttles", false),
            new XElement("map"),
            new XElement("bots", new XAttribute("hasbots", false)));

    [Fact]
    public void OldSaveWithoutPlanLoadsAnEmptyPlan()
    {
        var plan = ShipyardCampaignPlan.FromCampaignElement(OriginalCampaignElement(), out string error);
        error.Should().BeNull();
        plan.IsEmpty.Should().BeTrue();
        plan.Design.Should().BeNull();
        plan.Ledger.Plans.Should().BeEmpty();
    }

    [Fact]
    public void NullCampaignElementLoadsAnEmptyPlan()
    {
        ShipyardCampaignPlan.FromCampaignElement(null, out string error).IsEmpty.Should().BeTrue();
        error.Should().BeNull();
    }

    [Fact]
    public void EmptyPlanWritesNothing()
    {
        var campaign = OriginalCampaignElement();
        string before = campaign.ToString();
        new ShipyardCampaignPlan().WriteToCampaignElement(campaign);
        campaign.ToString().Should().Be(before, "a campaign that never used the shipyard saves exactly like the original game");
    }

    [Fact]
    public void DesignRoundTripsThroughTheCampaignSave()
    {
        var plan = new ShipyardCampaignPlan();
        var savedAt = new DateTime(2026, 12, 5, 10, 30, 0, DateTimeKind.Utc);
        plan.SetDesign(Design("Typhon2", walls: 5), "Alice", savedAt);

        var campaign = OriginalCampaignElement();
        plan.WriteToCampaignElement(campaign);
        // through text, as on disk
        var reloadedCampaign = XElement.Parse(campaign.ToString());
        var loaded = ShipyardCampaignPlan.FromCampaignElement(reloadedCampaign, out string error);

        error.Should().BeNull();
        loaded.IsEmpty.Should().BeFalse();
        XNode.DeepEquals(loaded.Design, Design("Typhon2", walls: 5)).Should().BeTrue();
        loaded.SavedBy.Should().Be("Alice");
        loaded.SavedAtUtc.Should().Be(savedAt);
        // the rest of the campaign element is untouched
        reloadedCampaign.Element("map").Should().NotBeNull();
        reloadedCampaign.Element("bots").Should().NotBeNull();
    }

    [Fact]
    public void LedgerRoundTripsThroughTheCampaignSave()
    {
        var plan = new ShipyardCampaignPlan();
        var draft = plan.Ledger.CreateDraft("More walls", 500, Design("draft"));
        plan.Ledger.Queue(draft.Id).Success.Should().BeTrue();
        plan.Ledger.StartConstruction(draft.Id, new FreeWallet()).Success.Should().BeTrue();
        plan.IsEmpty.Should().BeFalse("a ledger with plans is worth saving even without a design");

        var campaign = OriginalCampaignElement();
        plan.WriteToCampaignElement(campaign);
        var loaded = ShipyardCampaignPlan.FromCampaignElement(XElement.Parse(campaign.ToString()), out string error);

        error.Should().BeNull();
        loaded.Design.Should().BeNull();
        var loadedPlan = loaded.Ledger.Plans.Should().ContainSingle().Subject;
        loadedPlan.Name.Should().Be("More walls");
        loadedPlan.State.Should().Be(ShipyardPlanState.UnderConstruction);
        loadedPlan.PaidAmount.Should().Be(500);
    }

    [Fact]
    public void SetDesignKeepsACopy()
    {
        var plan = new ShipyardCampaignPlan();
        var design = Design("copy");
        plan.SetDesign(design, "Bob", DateTime.UtcNow);
        design.SetAttributeValue("name", "changed");
        plan.Design!.Attribute("name")!.Value.Should().Be("copy");
    }

    [Fact]
    public void SetDesignRefusesWhatIsNotASubmarine()
    {
        var plan = new ShipyardCampaignPlan();
        Action act = () => plan.SetDesign(new XElement("Item"), "Bob", DateTime.UtcNow);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void ClearDesignKeepsTheLedger()
    {
        var plan = new ShipyardCampaignPlan();
        plan.SetDesign(Design("a"), "Bob", DateTime.UtcNow);
        plan.Ledger.CreateDraft("d", 0, null);
        plan.ClearDesign();
        plan.Design.Should().BeNull();
        plan.SavedBy.Should().BeEmpty();
        plan.Ledger.Plans.Should().HaveCount(1);
    }

    [Fact]
    public void MalformedPlanDoesNotPreventLoading()
    {
        var campaign = OriginalCampaignElement();
        campaign.Add(new XElement("ShipyardPlan", new XAttribute("version", 99)));
        var plan = ShipyardCampaignPlan.FromCampaignElement(campaign, out string error);
        error.Should().NotBeNullOrEmpty();
        plan.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void SavedDesignThatIsNotASubmarineIsRejected()
    {
        var element = new XElement("ShipyardPlan", new XAttribute("version", 1), new XElement("Design", new XElement("Item")));
        Action act = () => ShipyardCampaignPlan.Load(element);
        act.Should().Throw<FormatException>();
    }

    [Fact]
    public void CodecRoundTrips()
    {
        var design = Design("Humpback", walls: 200);
        byte[] data = ShipyardPlanCodec.Encode(design);
        data.Length.Should().BeLessThan(Encoding.UTF8.GetByteCount(design.ToString()), "the design is compressed");
        ShipyardPlanCodec.TryDecode(data, out XElement decoded, out string error).Should().BeTrue(error);
        XNode.DeepEquals(decoded, design).Should().BeTrue();
    }

    [Fact]
    public void CodecRejectsEmptyAndGarbage()
    {
        ShipyardPlanCodec.TryDecode(null, out _, out _).Should().BeFalse();
        ShipyardPlanCodec.TryDecode(Array.Empty<byte>(), out _, out _).Should().BeFalse();
        ShipyardPlanCodec.TryDecode(new byte[] { 1, 2, 3, 4, 5 }, out var design, out string error).Should().BeFalse();
        design.Should().BeNull();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void CodecRejectsWhatIsNotASubmarine()
    {
        byte[] data = ShipyardPlanCodec.Encode(new XElement("Item", new XAttribute("name", "x")));
        ShipyardPlanCodec.TryDecode(data, out _, out string error).Should().BeFalse();
        error.Should().Contain("not a submarine");
    }

    [Fact]
    public void CodecRejectsInvalidXml()
    {
        ShipyardPlanCodec.TryDecode(Gzip(Encoding.UTF8.GetBytes("<Submarine name=\"x\">")), out _, out string error).Should().BeFalse();
        error.Should().Contain("not valid XML");
    }

    [Fact]
    public void CodecRejectsDtd()
    {
        const string bomb = "<?xml version=\"1.0\"?><!DOCTYPE Submarine [<!ENTITY a \"aaaa\">]><Submarine name=\"&a;\"/>";
        ShipyardPlanCodec.TryDecode(Gzip(Encoding.UTF8.GetBytes(bomb)), out _, out _).Should().BeFalse();
    }

    [Fact]
    public void CodecRejectsDecompressionBombs()
    {
        // a few kB of compressed zeros expanding past the limit
        byte[] data = Gzip(new byte[ShipyardPlanCodec.MaxXmlBytes + 1]);
        data.Length.Should().BeLessThan(ShipyardPlanCodec.MaxCompressedBytes);
        ShipyardPlanCodec.TryDecode(data, out _, out string error).Should().BeFalse();
        error.Should().Contain("too large");
    }

    [Fact]
    public void CodecRejectsOversizedCompressedData()
    {
        ShipyardPlanCodec.TryDecode(new byte[ShipyardPlanCodec.MaxCompressedBytes + 1], out _, out string error).Should().BeFalse();
        error.Should().Contain("too large");
    }

    private static byte[] Gzip(byte[] bytes)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(bytes, 0, bytes.Length);
        }
        return output.ToArray();
    }
}
