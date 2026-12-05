// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// What a multiplayer campaign keeps about the shipyard (T51): the design being edited (the submarine XML the editor saved last)
    /// and the <see cref="ShipyardLedger"/>. Stored as a <c>&lt;ShipyardPlan&gt;</c> child of the campaign's save element;
    /// a save without it (every save made before T51) loads as an empty plan. Pure logic, no game state.
    /// </summary>
    public sealed class ShipyardCampaignPlan
    {
        public const string ElementName = "ShipyardPlan";
        private const int FormatVersion = 1;

        /// <summary>The design being edited (a <c>&lt;Submarine&gt;</c> element), or null when nobody saved one yet.</summary>
        public XElement? Design { get; private set; }

        /// <summary>Name of the player who saved <see cref="Design"/> last (for display only), or empty.</summary>
        public string SavedBy { get; private set; } = string.Empty;

        /// <summary>When <see cref="Design"/> was saved last (UTC), or null.</summary>
        public DateTime? SavedAtUtc { get; private set; }

        /// <summary>The plans and receipts of the campaign's submarine.</summary>
        public ShipyardLedger Ledger { get; private set; } = new ShipyardLedger();

        /// <summary>True when there is nothing worth saving (no design, no plan): the save then gets no element at all.</summary>
        public bool IsEmpty => Design == null && Ledger.Plans.Count == 0;

        /// <summary>Replaces the design being edited (a copy is kept). The design must be a valid <c>&lt;Submarine&gt;</c> element.</summary>
        public void SetDesign(XElement design, string savedBy, DateTime savedAtUtc)
        {
            if (design == null) { throw new ArgumentNullException(nameof(design)); }
            if (!ShipyardPlanCodec.IsSubmarineElement(design)) { throw new ArgumentException("Not a submarine element.", nameof(design)); }
            Design = new XElement(design);
            SavedBy = savedBy ?? string.Empty;
            SavedAtUtc = savedAtUtc.Kind == DateTimeKind.Utc ? savedAtUtc : savedAtUtc.ToUniversalTime();
        }

        /// <summary>Forgets the design being edited (the ledger is kept).</summary>
        public void ClearDesign()
        {
            Design = null;
            SavedBy = string.Empty;
            SavedAtUtc = null;
        }

        public XElement Save()
        {
            var root = new XElement(ElementName, new XAttribute("version", FormatVersion));
            if (Design != null)
            {
                var designElement = new XElement("Design", new XAttribute("savedby", SavedBy));
                if (SavedAtUtc is DateTime savedAt)
                {
                    designElement.Add(new XAttribute("savedat", savedAt.ToString("o", CultureInfo.InvariantCulture)));
                }
                designElement.Add(new XElement(Design));
                root.Add(designElement);
            }
            root.Add(Ledger.Save());
            return root;
        }

        /// <summary>Restores a plan saved by <see cref="Save"/>. Throws <see cref="FormatException"/> on malformed data.</summary>
        public static ShipyardCampaignPlan Load(XElement element)
        {
            if (element == null) { throw new ArgumentNullException(nameof(element)); }
            if (!element.Name.LocalName.Equals(ElementName, StringComparison.OrdinalIgnoreCase)) { throw new FormatException($"Not a {ElementName} element."); }
            string? versionText = element.Attribute("version")?.Value;
            if (!int.TryParse(versionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int version) || version < 1 || version > FormatVersion)
            {
                throw new FormatException($"Unsupported {ElementName} version.");
            }

            var plan = new ShipyardCampaignPlan();
            if (element.Element("Design") is XElement designElement)
            {
                var design = designElement.Elements().FirstOrDefault();
                if (design == null || !ShipyardPlanCodec.IsSubmarineElement(design)) { throw new FormatException("The saved shipyard design is not a submarine."); }
                plan.Design = new XElement(design);
                plan.SavedBy = designElement.Attribute("savedby")?.Value ?? string.Empty;
                if (designElement.Attribute("savedat")?.Value is string savedAt &&
                    DateTime.TryParse(savedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime parsed))
                {
                    plan.SavedAtUtc = parsed.ToUniversalTime();
                }
            }
            if (element.Element("ShipyardLedger") is XElement ledgerElement)
            {
                plan.Ledger = ShipyardLedger.Load(ledgerElement);
            }
            return plan;
        }

        /// <summary>
        /// Reads the plan from a campaign save element (the <c>&lt;MultiPlayerCampaign&gt;</c> element): an empty plan when the save has none
        /// (saves made before T51). A malformed plan also gives an empty plan, with <paramref name="error"/> set, so that a broken shipyard
        /// entry never prevents the campaign from loading.
        /// </summary>
        public static ShipyardCampaignPlan FromCampaignElement(XElement? campaignElement, out string? error)
        {
            error = null;
            var element = campaignElement?.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(ElementName, StringComparison.OrdinalIgnoreCase));
            if (element == null) { return new ShipyardCampaignPlan(); }
            try
            {
                return Load(element);
            }
            catch (FormatException e)
            {
                error = e.Message;
                return new ShipyardCampaignPlan();
            }
        }

        /// <summary>Adds the plan to a campaign save element, unless it is empty (the save then looks exactly like an original one).</summary>
        public void WriteToCampaignElement(XElement campaignElement)
        {
            if (campaignElement == null) { throw new ArgumentNullException(nameof(campaignElement)); }
            if (IsEmpty) { return; }
            campaignElement.Add(Save());
        }
    }
}
