// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// A copy of the design being edited in the shipyard, kept on the player's machine so that changes not committed yet survive a
    /// round end, an abort or a crash. <see cref="BaseDesign"/> is the design the editor opened on; <see cref="Design"/> is the
    /// edited one. The client offers to restore a draft when it differs from the design the shipyard opens on.
    /// </summary>
    public sealed class ShipyardDraft
    {
        public const string ElementName = "ShipyardDraft";

        /// <summary>Which campaign and submarine the draft belongs to (also its file name).</summary>
        public string Key { get; }
        public string SubmarineName { get; }
        public DateTime SavedUtc { get; }
        /// <summary>Why it was written: "autosave", "editor closed", "left the round"...</summary>
        public string Reason { get; }
        public XElement BaseDesign { get; }
        public XElement Design { get; }

        public ShipyardDraft(string key, string submarineName, DateTime savedUtc, string reason, XElement baseDesign, XElement design)
        {
            Key = key;
            SubmarineName = submarineName;
            SavedUtc = savedUtc;
            Reason = reason;
            BaseDesign = baseDesign;
            Design = design;
        }

        private sealed class NoPrices : IShipyardPriceProvider
        {
            public int GetBuildPrice(XElement entity) => 0;
            public int GetModificationPrice(XElement before, XElement after) => 0;
        }

        /// <summary>True if <paramref name="after"/> differs from <paramref name="before"/> in a way the shipyard counts (<see cref="ShipyardDiff"/>).</summary>
        public static bool Differs(XElement? before, XElement? after)
        {
            if (before == null || after == null) { return before != after; }
            return !ShipyardDiff.Compute(before, after, new NoPrices()).IsEmpty;
        }

        /// <summary>True if this draft has changes compared with <paramref name="openedDesign"/>, so it is worth offering to restore.</summary>
        public bool IsWorthOffering(XElement openedDesign) => Differs(openedDesign, Design);

        /// <summary>True if the submarine changed since the draft was started (its base is not the design being opened).</summary>
        public bool BaseChanged(XElement openedDesign) => Differs(BaseDesign, openedDesign);

        /// <summary>A file name made of the characters of <paramref name="text"/> that are safe on every platform.</summary>
        public static string MakeKey(params string[] parts)
        {
            var builder = new StringBuilder();
            foreach (string part in parts)
            {
                if (builder.Length > 0) { builder.Append('_'); }
                foreach (char c in part ?? string.Empty)
                {
                    builder.Append(char.IsLetterOrDigit(c) || c == '-' ? c : '-');
                }
            }
            string key = builder.ToString();
            return key.Length > 120 ? key.Substring(0, 120) : key;
        }

        public XElement ToXml()
        {
            return new XElement(ElementName,
                new XAttribute("key", Key),
                new XAttribute("submarine", SubmarineName),
                new XAttribute("saved", SavedUtc.ToString("o", CultureInfo.InvariantCulture)),
                new XAttribute("reason", Reason),
                new XElement("Base", new XElement(BaseDesign)),
                new XElement("Design", new XElement(Design)));
        }

        /// <summary>Reads a draft written by <see cref="ToXml"/>; null if it is not one (wrong element, missing designs).</summary>
        public static ShipyardDraft? FromXml(XElement? element)
        {
            if (element == null || element.Name.LocalName != ElementName) { return null; }
            var baseDesign = element.Element("Base")?.Elements().FirstOrDefault();
            var design = element.Element("Design")?.Elements().FirstOrDefault();
            if (baseDesign == null || design == null) { return null; }
            DateTime.TryParse(element.Attribute("saved")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTime saved);
            return new ShipyardDraft(
                element.Attribute("key")?.Value ?? string.Empty,
                element.Attribute("submarine")?.Value ?? string.Empty,
                saved,
                element.Attribute("reason")?.Value ?? string.Empty,
                new XElement(baseDesign),
                new XElement(design));
        }

        /// <summary>Writes the draft gzip-compressed (submarine designs are large).</summary>
        public void Write(Stream stream)
        {
            using var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
            ToXml().Save(gzip);
        }

        public static ShipyardDraft? Read(Stream stream)
        {
            using var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
            return FromXml(XDocument.Load(gzip).Root);
        }
    }
}
