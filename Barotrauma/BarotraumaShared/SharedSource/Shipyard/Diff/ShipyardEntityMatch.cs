// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// Pairs the entities of two designs of the same submarine. Entity IDs are given out again on every load and their order changes
    /// between runs (the crew moves items), so a design saved in one session (a draft, a plan) and one loaded in another do not share
    /// IDs. Designs of the same session are paired by ID; others by content and position (see <see cref="Compute"/>).
    /// Anything left is removed (old design) or added (new design). ID references inside an entity (wires, links, waypoints) can be
    /// translated to the old design's IDs with <see cref="TranslateReferences"/>, so that matched entities compare equal.
    /// </summary>
    public sealed class ShipyardEntityMatch
    {
        private readonly Dictionary<ushort, ushort> newToOld;
        private readonly Dictionary<ushort, ushort> oldToNew;

        private ShipyardEntityMatch(Dictionary<ushort, ushort> newToOld)
        {
            this.newToOld = newToOld;
            oldToNew = newToOld.ToDictionary(p => p.Value, p => p.Key);
        }

        /// <summary>New design ID to old design ID, for every matched entity.</summary>
        public IReadOnlyDictionary<ushort, ushort> NewToOld => newToOld;

        /// <summary>Old design ID to new design ID, for every matched entity.</summary>
        public IReadOnlyDictionary<ushort, ushort> OldToNew => oldToNew;

        public bool TryGetOldId(ushort newId, out ushort oldId) => newToOld.TryGetValue(newId, out oldId);

        public bool TryGetNewId(ushort oldId, out ushort newId) => oldToNew.TryGetValue(oldId, out newId);

        /// <summary>Below this many shared IDs, two designs are always compared by ID (small designs, tests).</summary>
        public const int MinSharedIdsForPositionalMatch = 20;

        /// <summary>
        /// Two designs share their ID space (same session) when at least this share of the IDs found in both are the same kind of
        /// entity (element and identifier) at the same position. Designs loaded in different sessions agree much less (about 40% of
        /// the kinds in a playtest, and positions almost never).
        /// </summary>
        public const double SameIdSpaceAgreement = 0.9;

        /// <summary>True if the designs were paired by position and content rather than by ID (see <see cref="Compute"/>).</summary>
        public bool IsPositional { get; private set; }

        /// <summary>
        /// Pairs the root entities of <paramref name="before"/> and <paramref name="after"/>. Designs that share their ID space
        /// (same session: <see cref="SameIdSpaceAgreement"/> of the shared IDs are the same kind of entity at the same position, or fewer than
        /// <see cref="MinSharedIdsForPositionalMatch"/> shared IDs) are paired by ID, any kind (a different kind is a replacement).
        /// Otherwise, in this order: same content (every attribute but the ID and the ID references: wires by their nodes, identical
        /// contents...); same element, identifier and position; same ID, element and identifier; same position, another kind.
        /// Within a group of candidates the same ID is preferred, then ID order.
        /// </summary>
        public static ShipyardEntityMatch Compute(XElement before, XElement after)
        {
            if (before == null) { throw new ArgumentNullException(nameof(before)); }
            if (after == null) { throw new ArgumentNullException(nameof(after)); }
            var oldEntities = Entities(before);
            var newEntities = Entities(after);
            var pairs = new Dictionary<ushort, ushort>();

            var shared = newEntities.Keys.Where(oldEntities.ContainsKey).ToList();
            int agreeing = shared.Count(id => SameKind(oldEntities[id], newEntities[id]) && RectOf(oldEntities[id]) == RectOf(newEntities[id]));
            bool positional = shared.Count >= MinSharedIdsForPositionalMatch && agreeing < SameIdSpaceAgreement * shared.Count;
            if (!positional)
            {
                foreach (ushort id in shared) { pairs[id] = id; }
                return new ShipyardEntityMatch(pairs) { IsPositional = false };
            }

            var oldLeft = new SortedDictionary<ushort, XElement>(oldEntities);
            var newLeft = new SortedDictionary<ushort, XElement>(newEntities);
            void Pair(ushort newId, ushort oldId)
            {
                pairs[newId] = oldId;
                newLeft.Remove(newId);
                oldLeft.Remove(oldId);
            }

            // 1. same content. Look-alikes (identical parts in a circuit box, stacked items) are told apart by what they link to:
            // entities whose content is unique are paired first, then content plus links to already paired entities, until
            // nothing new is paired; the rest of each group is paired in ID order.
            for (int round = 0; round < 8; round++)
            {
                int before0 = pairs.Count;
                var oldToNewNow = pairs.ToDictionary(p => p.Value, p => p.Key);
                PairGroups(oldLeft, newLeft, e => ContentKey(e, id => oldToNewNow.ContainsKey(id) ? id.ToString(CultureInfo.InvariantCulture) : "?"),
                    Pair, uniqueOnly: true, newKeyOf: e => ContentKey(e, id => pairs.TryGetValue(id, out ushort o) ? o.ToString(CultureInfo.InvariantCulture) : "?"));
                PropagateThroughReferences(pairs, oldEntities, newEntities, oldLeft, newLeft, Pair);
                if (pairs.Count == before0) { break; }
            }
            PairGroups(oldLeft, newLeft, e => ContentKey(e, null), Pair);
            // 2. same element, identifier and position
            PairGroups(oldLeft, newLeft, e => $"{e.Name.LocalName}|{IdentifierOf(e)}|{RectOf(e)}", Pair);
            // 3. same ID, element and identifier (moved and changed)
            foreach (var (newId, newEl) in newLeft.ToList())
            {
                if (oldLeft.TryGetValue(newId, out var oldEl) && SameKind(oldEl, newEl)) { Pair(newId, newId); }
            }
            // 4. same position, another kind (replaced); entities without a position are not paired this way
            PairGroups(oldLeft, newLeft, e => RectOf(e).Length == 0 ? null : RectOf(e), Pair);

            return new ShipyardEntityMatch(pairs) { IsPositional = true };
        }

        /// <summary>
        /// For every pair, the entities its two sides reference at the same place (the i-th ID of their reference attributes, in
        /// document order) are paired too when both are still unpaired and of the same kind: a matched component pairs the wires
        /// it links to, a matched cabinet its contents (in slot order), a matched waypoint its neighbours.
        /// </summary>
        private static void PropagateThroughReferences(Dictionary<ushort, ushort> pairs, Dictionary<ushort, XElement> oldEntities,
            Dictionary<ushort, XElement> newEntities, SortedDictionary<ushort, XElement> oldLeft, SortedDictionary<ushort, XElement> newLeft,
            Action<ushort, ushort> pair)
        {
            var queue = new Queue<KeyValuePair<ushort, ushort>>(pairs);
            while (queue.Count > 0)
            {
                var (newId, oldId) = queue.Dequeue();
                var newRefs = ReferencedIds(newEntities[newId]);
                var oldRefs = ReferencedIds(oldEntities[oldId]);
                if (newRefs.Count != oldRefs.Count) { continue; }
                for (int i = 0; i < newRefs.Count; i++)
                {
                    ushort n = newRefs[i], o = oldRefs[i];
                    if (!newLeft.TryGetValue(n, out var newEl) || !oldLeft.TryGetValue(o, out var oldEl) || !SameKind(oldEl, newEl)) { continue; }
                    pair(n, o);
                    queue.Enqueue(new KeyValuePair<ushort, ushort>(n, o));
                }
            }
        }

        /// <summary>The IDs found in the reference attributes of an entity, in document order.</summary>
        private static List<ushort> ReferencedIds(XElement entity)
        {
            var result = new List<ushort>();
            foreach (var e in entity.DescendantsAndSelf())
            {
                foreach (var attr in e.Attributes())
                {
                    if (!IsIdReference(e.Name.LocalName, attr.Name.LocalName)) { continue; }
                    MapIds(attr.Value, id => { result.Add(id); return string.Empty; });
                }
            }
            return result;
        }

        /// <summary>
        /// Text of an entity without its ID and the ignored runtime attributes. ID references are left out, or, with
        /// <paramref name="reference"/>, written through it (an ID of the old design's space, or "?" when not known yet).
        /// </summary>
        private static string ContentKey(XElement entity, Func<ushort, string>? reference)
        {
            var sb = new StringBuilder();
            AppendContent(sb, entity, isEntity: true, reference);
            return sb.ToString();
        }

        private static void AppendContent(StringBuilder sb, XElement e, bool isEntity, Func<ushort, string>? reference)
        {
            string name = e.Name.LocalName;
            sb.Append('<').Append(name);
            foreach (var attr in e.Attributes()
                .Where(a => !a.IsNamespaceDeclaration)
                .Where(a => !(isEntity && a.Name.LocalName == "ID"))
                .Where(a => !ShipyardDiff.IgnoredAttributes.IsIgnored(name, a.Name.LocalName))
                .OrderBy(a => a.Name.LocalName.ToLowerInvariant(), StringComparer.Ordinal))
            {
                bool isReference = IsIdReference(name, attr.Name.LocalName);
                if (isReference && reference == null) { continue; }
                string value = isReference ? MapIds(attr.Value, reference!) : attr.Value;
                sb.Append(' ').Append(attr.Name.LocalName.ToLowerInvariant()).Append('=').Append(value);
            }
            sb.Append('>');
            foreach (var child in e.Elements()) { AppendContent(sb, child, isEntity: false, reference); }
            sb.Append("</").Append(name).Append('>');
        }

        private static string MapIds(string value, Func<ushort, string> map)
        {
            var sb = new StringBuilder(value.Length);
            int i = 0;
            while (i < value.Length)
            {
                if (!char.IsDigit(value[i])) { sb.Append(value[i]); i++; continue; }
                int start = i;
                while (i < value.Length && char.IsDigit(value[i])) { i++; }
                string token = value.Substring(start, i - start);
                sb.Append(ushort.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id) && id != 0 ? map(id) : token);
            }
            return sb.ToString();
        }

        /// <summary>Pairs the entities of each group (same key): the ones with the same ID first, then the rest in ID order.</summary>
        private static void PairGroups(SortedDictionary<ushort, XElement> oldLeft, SortedDictionary<ushort, XElement> newLeft,
            Func<XElement, string?> keyOf, Action<ushort, ushort> pair, bool uniqueOnly = false, Func<XElement, string?>? newKeyOf = null)
        {
            newKeyOf ??= keyOf;
            var oldGroups = new Dictionary<string, List<ushort>>();
            foreach (var (id, e) in oldLeft)
            {
                string? key = keyOf(e);
                if (key == null) { continue; }
                if (!oldGroups.TryGetValue(key, out var list)) { oldGroups[key] = list = new List<ushort>(); }
                list.Add(id);
            }
            var newGroups = new Dictionary<string, List<ushort>>();
            foreach (var (id, e) in newLeft)
            {
                string? key = newKeyOf(e);
                if (key == null || !oldGroups.ContainsKey(key)) { continue; }
                if (!newGroups.TryGetValue(key, out var list)) { newGroups[key] = list = new List<ushort>(); }
                list.Add(id);
            }
            foreach (var (key, newIds) in newGroups)
            {
                var oldIds = oldGroups[key];
                if (uniqueOnly && (newIds.Count != 1 || oldIds.Count != 1)) { continue; }
                foreach (ushort id in newIds.Where(oldIds.Contains).ToList())
                {
                    pair(id, id);
                    newIds.Remove(id);
                    oldIds.Remove(id);
                }
                for (int i = 0; i < newIds.Count && i < oldIds.Count; i++)
                {
                    pair(newIds[i], oldIds[i]);
                }
            }
        }

        /// <summary>The root entities by ID; entities without a valid ID, and repeated IDs, are left out.</summary>
        private static Dictionary<ushort, XElement> Entities(XElement root)
        {
            var result = new Dictionary<ushort, XElement>();
            foreach (var e in root.Elements())
            {
                if (ushort.TryParse((string?)e.Attribute("ID"), NumberStyles.None, CultureInfo.InvariantCulture, out ushort id))
                {
                    result.TryAdd(id, e);
                }
            }
            return result;
        }

        private static bool SameKind(XElement a, XElement b) =>
            a.Name == b.Name && string.Equals(IdentifierOf(a), IdentifierOf(b), StringComparison.OrdinalIgnoreCase);

        private static string IdentifierOf(XElement e) => ((string?)e.Attribute("identifier") ?? "").ToLowerInvariant();

        private static string RectOf(XElement e) => ((string?)e.Attribute("rect") ?? "").Replace(" ", "");

        /// <summary>
        /// True if this attribute holds IDs of other entities (what the game remaps on load: <c>MapEntity</c> "linked",
        /// <c>Connection</c> &lt;link w&gt;, <c>ConnectionPanel</c> "disconnectedwires", <c>WayPoint</c> "linkedtoN", "ladders",
        /// "gap", <c>LinkedSubmarine</c> "linkedto", "originallinkedto", <c>ItemContainer</c> "contained").
        /// </summary>
        public static bool IsIdReference(string elementName, string attributeName)
        {
            string name = attributeName.ToLowerInvariant();
            switch (name)
            {
                case "linked":
                case "disconnectedwires":
                case "linkedto":
                case "originallinkedto":
                case "contained":
                    return true;
                case "w":
                    return elementName.Equals("link", StringComparison.OrdinalIgnoreCase);
                case "ladders":
                case "gap":
                    return elementName.Equals("WayPoint", StringComparison.OrdinalIgnoreCase);
            }
            return name.StartsWith("linkedto", StringComparison.Ordinal) && name.Length > "linkedto".Length && name.Substring("linkedto".Length).All(char.IsDigit);
        }

        /// <summary>
        /// The value of an ID reference attribute of the new design, with every ID written as the matched old design's ID, or as
        /// "+ID" for an entity of the new design that has no match (so it never equals an old ID). Lists keep their separators.
        /// </summary>
        public string TranslateReferences(string value)
        {
            var sb = new StringBuilder(value.Length);
            int i = 0;
            while (i < value.Length)
            {
                if (!char.IsDigit(value[i])) { sb.Append(value[i]); i++; continue; }
                int start = i;
                while (i < value.Length && char.IsDigit(value[i])) { i++; }
                string token = value.Substring(start, i - start);
                if (ushort.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id) && id != 0)
                {
                    sb.Append(newToOld.TryGetValue(id, out ushort oldId) ? oldId.ToString(CultureInfo.InvariantCulture) : "+" + token);
                }
                else
                {
                    sb.Append(token);
                }
            }
            return sb.ToString();
        }
    }
}
