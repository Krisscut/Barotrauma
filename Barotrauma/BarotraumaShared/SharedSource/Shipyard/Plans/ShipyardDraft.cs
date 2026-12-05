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

        /// <summary>
        /// True if replaying this draft's edits on <paramref name="openedDesign"/> changes it (<see cref="Rebase"/>), so it is worth
        /// offering to restore. Differences that come from the round (pumps switched on, items taken) do not count.
        /// </summary>
        public bool IsWorthOffering(XElement openedDesign) => Differs(openedDesign, Rebase(openedDesign, out _));

        /// <summary>
        /// The draft's own edits (<see cref="BaseDesign"/> to <see cref="Design"/>) replayed on <paramref name="openedDesign"/>, a later
        /// load of the same submarine: entities are matched with <see cref="ShipyardEntityMatch"/>, so the IDs given out again on load
        /// and whatever the round changed since (states, items moved or used) are kept. Removed entities are removed, modified ones
        /// take the draft's element (with the opened entity's ID), added ones get new IDs. ID references are rewritten to the
        /// result's IDs; references to entities that no longer exist are dropped. An edit that can no longer be applied (a modified
        /// entity that is gone) is skipped and counted in <paramref name="skipped"/>. An added entity already in the opened design
        /// (same kind, identifier and place, not part of the base) is not added twice: the server's plan may already hold it.
        /// </summary>
        public XElement Rebase(XElement openedDesign, out int skipped)
        {
            skipped = 0;
            var edits = ShipyardDiff.Compute(BaseDesign, Design, new NoPrices());
            var result = new XElement(openedDesign);
            if (edits.IsEmpty) { return result; }

            var editMatch = ShipyardEntityMatch.Compute(BaseDesign, Design);
            var baseToOpened = ShipyardEntityMatch.Compute(BaseDesign, openedDesign);
            var byId = new System.Collections.Generic.Dictionary<ushort, XElement>();
            int maxId = 0;
            foreach (var element in result.Elements())
            {
                if (!TryGetId(element, out ushort id)) { continue; }
                if (!byId.ContainsKey(id)) { byId[id] = element; }
                maxId = Math.Max(maxId, id);
            }

            // draft ID -> result ID
            var idMap = new System.Collections.Generic.Dictionary<ushort, ushort>();
            foreach (var pair in editMatch.NewToOld)
            {
                if (baseToOpened.TryGetNewId(pair.Value, out ushort openedId)) { idMap[pair.Key] = openedId; }
            }
            var unmatchedOpened = result.Elements()
                .Where(e => TryGetId(e, out ushort id) && !baseToOpened.NewToOld.ContainsKey(id))
                .GroupBy(PlaceKey)
                .ToDictionary(g => g.Key, g => new System.Collections.Generic.Queue<XElement>(g));
            var toAdd = new System.Collections.Generic.List<ShipyardChange>();
            foreach (var change in edits.Changes)
            {
                if (change.Kind is not (ShipyardChangeKind.Added or ShipyardChangeKind.Replaced) || change.After == null) { continue; }
                if (unmatchedOpened.TryGetValue(PlaceKey(change.After), out var already) && already.Count > 0 &&
                    TryGetId(already.Dequeue(), out ushort existingId))
                {
                    idMap[change.Id] = existingId;
                    if (change.Kind == ShipyardChangeKind.Added) { continue; }
                }
                else
                {
                    if (maxId >= ushort.MaxValue - 1) { skipped++; continue; }
                    idMap[change.Id] = (ushort)++maxId;
                }
                toAdd.Add(change);
            }

            foreach (var change in edits.Changes)
            {
                switch (change.Kind)
                {
                    case ShipyardChangeKind.Removed:
                    case ShipyardChangeKind.Replaced:
                        if (change.Before != null && TryGetId(change.Before, out ushort baseId) &&
                            baseToOpened.TryGetNewId(baseId, out ushort removedId) && byId.TryGetValue(removedId, out var removed))
                        {
                            removed.Remove();
                            byId.Remove(removedId);
                        }
                        break;
                    case ShipyardChangeKind.Modified:
                        if (change.After != null && idMap.TryGetValue(change.Id, out ushort targetId) && byId.TryGetValue(targetId, out var target))
                        {
                            var replacement = Translated(change.After, idMap);
                            replacement.SetAttributeValue("ID", targetId.ToString(CultureInfo.InvariantCulture));
                            target.ReplaceWith(replacement);
                            byId[targetId] = replacement;
                        }
                        else
                        {
                            skipped++;
                        }
                        break;
                }
            }
            foreach (var change in toAdd)
            {
                ushort newId = idMap[change.Id];
                if (byId.TryGetValue(newId, out var existing)) { existing.Remove(); }
                var added = Translated(change.After!, idMap);
                added.SetAttributeValue("ID", newId.ToString(CultureInfo.InvariantCulture));
                result.Add(added);
                byId[newId] = added;
            }
            return result;
        }

        private static bool TryGetId(XElement element, out ushort id) =>
            ushort.TryParse(element.Attribute("ID")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out id);

        private static string PlaceKey(XElement element) =>
            element.Name.LocalName + "|" + ((string?)element.Attribute("identifier") ?? "").ToLowerInvariant() + "|" +
            ((string?)element.Attribute("rect") ?? "").Replace(" ", "");

        /// <summary>A copy of a draft element with its ID references rewritten through <paramref name="idMap"/>; unknown IDs are dropped.</summary>
        private static XElement Translated(XElement element, System.Collections.Generic.IReadOnlyDictionary<ushort, ushort> idMap)
        {
            var copy = new XElement(element);
            foreach (var descendant in copy.DescendantsAndSelf().ToList())
            {
                foreach (var attribute in descendant.Attributes().ToList())
                {
                    if (attribute.Name.LocalName == "ID" && descendant == copy) { continue; }
                    if (!ShipyardEntityMatch.IsIdReference(descendant.Name.LocalName, attribute.Name.LocalName)) { continue; }
                    string value = TranslateIds(attribute.Value, idMap);
                    if (value.Length > 0 || attribute.Value.Length == 0) { attribute.Value = value; continue; }
                    // every referenced entity is gone: a wire end with nothing to connect to is removed, other references emptied
                    if (descendant.Name.LocalName.Equals("link", StringComparison.OrdinalIgnoreCase)) { descendant.Remove(); break; }
                    attribute.Remove();
                }
            }
            return copy;
        }

        /// <summary>Rewrites the IDs of a reference list ("1,2;3"): mapped IDs replaced, unknown ones dropped, slot separators kept.</summary>
        private static string TranslateIds(string value, System.Collections.Generic.IReadOnlyDictionary<ushort, ushort> idMap)
        {
            var groups = value.Split(';').Select(group => string.Join(",", group.Split(',')
                .Select(token => token.Trim())
                .Where(token => token.Length > 0)
                .Select(token => ushort.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id)
                    ? (id == 0 ? "0" : idMap.TryGetValue(id, out ushort mapped) ? mapped.ToString(CultureInfo.InvariantCulture) : null)
                    : token)
                .Where(token => token != null)));
            string joined = string.Join(";", groups);
            return joined.Replace(";", "").Length == 0 ? "" : joined;
        }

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
