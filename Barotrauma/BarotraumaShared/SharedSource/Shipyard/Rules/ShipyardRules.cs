// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// Balance rules of the shipyard: the editor builds the backbone of the submarine (walls, hulls, installed machines, wiring),
    /// never its supplies. Anything the crew can make, buy or carry (cabinet contents, loose tools, fuel rods, ammo,
    /// diving suits...) must come from a normal session. See docs/two-worlds/design/balance-rules.md.
    /// Pure XML logic: no prefab, entity or world dependency. Never throws on malformed data.
    /// </summary>
    public static class ShipyardRules
    {
        /// <summary>
        /// Item components that make an item something a character can pick up (<c>Pickable</c> and the classes derived from it,
        /// except <c>Door</c>, which derives from it only to be opened). Matched case-insensitively against component element names.
        /// </summary>
        private static bool IsPickableComponent(string elementName)
        {
            switch (elementName.ToLowerInvariant())
            {
                case "pickable":
                case "holdable":
                case "wearable":
                case "idcard":
                case "throwable":
                case "meleeweapon":
                case "rangedweapon":
                case "repairtool":
                case "sprayer":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// Runs all the balance checks on <paramref name="newDesign"/>. An entity "exists" when <paramref name="currentDesign"/>
        /// has an entity with the same ID and the same element name and identifier; with no current design, every entity is new.
        /// Result is ordered by code, then first entity ID, then detail.
        /// </summary>
        public static IReadOnlyList<ShipyardIssue> Check(XElement newDesign, XElement? currentDesign)
        {
            var issues = new List<ShipyardIssue>();
            if (newDesign == null) { return issues; }
            issues.AddRange(CheckAddedContents(newDesign, currentDesign));
            issues.AddRange(CheckAddedLooseItems(newDesign, currentDesign));
            issues.AddRange(CheckUpgrades(newDesign, currentDesign));
            return issues
                .OrderBy(i => i.Code)
                .ThenBy(i => i.EntityIds.Count > 0 ? (int)i.EntityIds[0] : -1)
                .ThenBy(i => i.Detail, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.ContentAdded"/> (error): a new item is inside a container (a cabinet, a locker, a reactor,
        /// a loader...). Contents are made or bought by the crew, the shipyard never creates them.
        /// <see cref="StripAddedContents"/> removes them.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckAddedContents(XElement newDesign, XElement? currentDesign)
        {
            var existing = ExistingEntities(currentDesign);
            var items = ItemsById(newDesign);
            foreach (var (containerId, containedId) in ContainedLinks(newDesign).OrderBy(l => l.Contained))
            {
                if (!items.TryGetValue(containedId, out var item)) { continue; } // a link to nothing: the game ignores it
                if (IsExisting(item, existing)) { continue; }
                yield return new ShipyardIssue(ShipyardIssueCode.ContentAdded, ShipyardIssueSeverity.Error, new[] { containedId, containerId },
                    $"New item {containedId} ({IdentifierOf(item)}) is inside container {containerId}: contents must be made or bought by the crew.");
            }
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.LooseItemAdded"/> (error): a new item that a character can pick up, not attached to a wall
        /// and not in a container (a tool lying on the floor). Wires are not reported: wiring is part of the backbone.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckAddedLooseItems(XElement newDesign, XElement? currentDesign)
        {
            var existing = ExistingEntities(currentDesign);
            var contained = new HashSet<ushort>(ContainedLinks(newDesign).Select(l => l.Contained));
            foreach (var item in newDesign.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (!TryGetId(item, out ushort id) || contained.Contains(id) || IsExisting(item, existing)) { continue; }
                var components = item.Elements().ToList();
                if (components.Any(c => c.Name.LocalName.Equals("Wire", StringComparison.OrdinalIgnoreCase))) { continue; }
                var pickable = components.Where(c => IsPickableComponent(c.Name.LocalName)).ToList();
                if (pickable.Count == 0) { continue; }
                // an item attached to a wall (a holdable with attached="true") is installed, like a machine
                if (pickable.Any(c => IsTrue(c.Attribute("attached")))) { continue; }
                yield return new ShipyardIssue(ShipyardIssueCode.LooseItemAdded, ShipyardIssueSeverity.Error, new[] { id },
                    $"New item {id} ({IdentifierOf(item)}) can be picked up and is not attached: it must be made or bought by the crew.");
            }
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.UpgradeAdded"/> (error): an &lt;Upgrade&gt; of an entity has a higher level than in the current
        /// design (or the entity is new and has one). Upgrades are bought from the upgrade store; copying an upgraded item in the
        /// editor must not copy its upgrades. The game's own sanity check (UpgradeManager.SanityCheckUpgrades) only fixes levels
        /// of categories the campaign has bought.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckUpgrades(XElement newDesign, XElement? currentDesign)
        {
            var existing = ExistingEntities(currentDesign);
            foreach (var entity in newDesign.Elements())
            {
                if (!TryGetId(entity, out ushort id)) { continue; }
                existing.TryGetValue(id, out var before);
                if (before != null && !SameEntity(before, entity)) { before = null; }
                foreach (var upgrade in entity.Elements().Where(c => c.Name.LocalName == "Upgrade"))
                {
                    string identifier = (string?)upgrade.Attribute("identifier") ?? "";
                    int level = ParseInt(upgrade.Attribute("level"));
                    int oldLevel = before?.Elements()
                        .Where(c => c.Name.LocalName == "Upgrade" && string.Equals((string?)c.Attribute("identifier"), identifier, StringComparison.OrdinalIgnoreCase))
                        .Select(c => ParseInt(c.Attribute("level"))).DefaultIfEmpty(0).Max() ?? 0;
                    if (level <= oldLevel) { continue; }
                    yield return new ShipyardIssue(ShipyardIssueCode.UpgradeAdded, ShipyardIssueSeverity.Error, new[] { id },
                        $"Entity {id} ({IdentifierOf(entity)}) has upgrade '{identifier}' at level {level} instead of {oldLevel}: upgrades are bought from the upgrade store.");
                }
            }
        }

        /// <summary>
        /// A copy of <paramref name="newDesign"/> without the new contents (see <see cref="CheckAddedContents"/>), nested ones included:
        /// their elements are removed and their IDs are taken out of the <c>contained</c> attributes. Existing contents are kept.
        /// </summary>
        public static XElement StripAddedContents(XElement newDesign, XElement? currentDesign)
        {
            var result = new XElement(newDesign);
            var existing = ExistingEntities(currentDesign);
            var items = ItemsById(result);
            var toRemove = new HashSet<ushort>();
            // new contents, then the new items inside them; an existing item inside a removed toolbox stays in the design
            // (it is the crew's, the game drops it where the toolbox was)
            var queue = new Queue<ushort>(ContainedLinks(result).Select(l => l.Contained).Distinct()
                .Where(id => items.TryGetValue(id, out var item) && !IsExisting(item, existing)));
            while (queue.Count > 0)
            {
                ushort id = queue.Dequeue();
                if (!toRemove.Add(id)) { continue; }
                if (!items.TryGetValue(id, out var item)) { continue; }
                foreach (ushort inner in ContainedIds(item))
                {
                    if (items.TryGetValue(inner, out var innerItem) && !IsExisting(innerItem, existing)) { queue.Enqueue(inner); }
                }
            }
            if (toRemove.Count == 0) { return result; }

            foreach (ushort id in toRemove) { items[id].Remove(); }
            foreach (var container in ContainerComponents(result))
            {
                var attr = container.Attribute("contained");
                if (attr == null) { continue; }
                attr.Value = string.Join(',', attr.Value.Split(',').Select(slot =>
                    string.Join(';', slot.Split(';').Where(s => !(TryParseUShort(s, out ushort id) && toRemove.Contains(id))))));
            }
            return result;
        }

        /// <summary>
        /// Sets the "always contained items spawned" flag of each container back to its value in <paramref name="currentDesign"/>.
        /// The editor clears it on load (ItemContainer.Load, "nothing can have actually spawned in the sub editor"), so without this
        /// every SpawnWithIdOnce container of the campaign submarine would spawn its items again after a plan is applied.
        /// Returns a copy.
        /// </summary>
        public static XElement RestoreSpawnFlags(XElement newDesign, XElement currentDesign)
        {
            const string Flag = "AlwaysContainedItemsSpawned";
            var result = new XElement(newDesign);
            var existing = ExistingEntities(currentDesign);
            foreach (var item in result.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (!TryGetId(item, out ushort id) || !existing.TryGetValue(id, out var before) || !SameEntity(before, item)) { continue; }
                var oldContainers = before.Elements().Where(IsContainerComponent).ToList();
                var newContainers = item.Elements().Where(IsContainerComponent).ToList();
                // containers are matched by position: an item's components are always saved in the order of its prefab
                for (int i = 0; i < Math.Min(oldContainers.Count, newContainers.Count); i++)
                {
                    bool spawned = IsTrue(oldContainers[i].Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(Flag, StringComparison.OrdinalIgnoreCase)));
                    foreach (var a in newContainers[i].Attributes().Where(a => a.Name.LocalName.Equals(Flag, StringComparison.OrdinalIgnoreCase)).ToList()) { a.Remove(); }
                    if (spawned) { newContainers[i].Add(new XAttribute(Flag, true)); }
                }
            }
            return result;
        }

        private static bool IsContainerComponent(XElement e) => e.Attribute("contained") != null;

        private static IEnumerable<XElement> ContainerComponents(XElement design) =>
            design.Elements().Where(e => e.Name.LocalName == "Item").SelectMany(i => i.Elements().Where(IsContainerComponent));

        private static IEnumerable<ushort> ContainedIds(XElement item) =>
            item.Elements().Where(IsContainerComponent)
                .SelectMany(c => ((string?)c.Attribute("contained") ?? "").Split(',', ';'))
                .Select(s => TryParseUShort(s, out ushort id) ? (ushort?)id : null)
                .Where(id => id.HasValue).Select(id => id!.Value);

        /// <summary>(container ID, contained item ID) for every item referenced by a container's <c>contained</c> attribute.</summary>
        private static IEnumerable<(ushort Container, ushort Contained)> ContainedLinks(XElement design)
        {
            foreach (var item in design.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (!TryGetId(item, out ushort containerId)) { continue; }
                foreach (ushort id in ContainedIds(item).Distinct()) { yield return (containerId, id); }
            }
        }

        private static Dictionary<ushort, XElement> ItemsById(XElement design)
        {
            var result = new Dictionary<ushort, XElement>();
            foreach (var item in design.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (TryGetId(item, out ushort id)) { result.TryAdd(id, item); }
            }
            return result;
        }

        private static Dictionary<ushort, XElement> ExistingEntities(XElement? currentDesign)
        {
            var result = new Dictionary<ushort, XElement>();
            if (currentDesign == null) { return result; }
            foreach (var e in currentDesign.Elements())
            {
                if (TryGetId(e, out ushort id)) { result.TryAdd(id, e); }
            }
            return result;
        }

        private static bool IsExisting(XElement entity, Dictionary<ushort, XElement> existing) =>
            TryGetId(entity, out ushort id) && existing.TryGetValue(id, out var before) && SameEntity(before, entity);

        private static bool SameEntity(XElement a, XElement b) =>
            a.Name == b.Name && string.Equals(IdentifierOf(a), IdentifierOf(b), StringComparison.OrdinalIgnoreCase);

        private static string IdentifierOf(XElement e) => (string?)e.Attribute("identifier") ?? "";

        private static bool IsTrue(XAttribute? a) => a != null && bool.TryParse(a.Value.Trim(), out bool b) && b;

        private static int ParseInt(XAttribute? a) =>
            a != null && int.TryParse(a.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? v : 0;

        private static bool TryGetId(XElement e, out ushort id) => TryParseUShort((string?)e.Attribute("ID"), out id);

        private static bool TryParseUShort(string? s, out ushort value) =>
            ushort.TryParse(s?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }
}
