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
        /// Runs all the balance checks on <paramref name="newDesign"/>. An entity "exists" when it is matched to an entity of
        /// <paramref name="currentDesign"/> with the same element name and identifier (<see cref="ShipyardEntityMatch"/>: by position
        /// and identifier, then by ID); with no current design, every entity is new.
        /// Result is ordered by code, then first entity ID, then detail.
        /// The checks that need prefab data (<see cref="CheckResources"/>, <see cref="CheckLockedProperties"/>) run only when
        /// <paramref name="prefabs"/> is given; the game passes <see cref="PrefabRulesPolicy"/>.
        /// </summary>
        public static IReadOnlyList<ShipyardIssue> Check(XElement newDesign, XElement? currentDesign, IShipyardPrefabPolicy? prefabs = null)
        {
            var issues = new List<ShipyardIssue>();
            if (newDesign == null) { return issues; }
            issues.AddRange(CheckAddedContents(newDesign, currentDesign));
            issues.AddRange(CheckAddedLooseItems(newDesign, currentDesign));
            issues.AddRange(CheckUpgrades(newDesign, currentDesign));
            issues.AddRange(CheckItemSwaps(newDesign, currentDesign));
            if (prefabs != null)
            {
                issues.AddRange(CheckResources(newDesign, currentDesign, prefabs));
                issues.AddRange(CheckLockedProperties(newDesign, currentDesign, prefabs));
            }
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
            var existing = ExistingEntities(newDesign, currentDesign);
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
            var existing = ExistingEntities(newDesign, currentDesign);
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
            var existing = ExistingEntities(newDesign, currentDesign);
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
        /// <see cref="ShipyardIssueCode.ItemSwapChanged"/> (error): an item has a <c>pendingswap</c> it did not have in the current
        /// design (or another one). Turret and machine swaps are bought from the upgrade store; replacing an item by another
        /// prefab in the editor is a Replaced change, built and paid like a new item. Cancelling a pending swap is allowed.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckItemSwaps(XElement newDesign, XElement? currentDesign)
        {
            var existing = ExistingEntities(newDesign, currentDesign);
            foreach (var item in newDesign.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (!TryGetId(item, out ushort id)) { continue; }
                string swap = (GetAttribute(item, "pendingswap") ?? "").Trim();
                if (swap.Length == 0) { continue; }
                existing.TryGetValue(id, out var before);
                string oldSwap = before != null && SameEntity(before, item) ? (GetAttribute(before, "pendingswap") ?? "").Trim() : "";
                if (swap.Equals(oldSwap, StringComparison.OrdinalIgnoreCase)) { continue; }
                yield return new ShipyardIssue(ShipyardIssueCode.ItemSwapChanged, ShipyardIssueSeverity.Error, new[] { id },
                    $"Item {id} ({IdentifierOf(item)}) has a pending swap to '{swap}'" + (oldSwap.Length > 0 ? $" instead of '{oldSwap}'" : "") +
                    ": item swaps are bought from the upgrade store.");
            }
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.ResourceAdded"/> (error): a new item attached to a wall whose prefab is a resource
        /// (ores, minerals, plants the game grows on cave walls), a catalogue item or an item the crew carries
        /// (<see cref="IShipyardPrefabPolicy.IsResourceOrCarried"/>). Placed "attached" in the editor, it passes
        /// <see cref="CheckAddedLooseItems"/>, and the crew picks it. Loose and contained ones are already reported by the other checks.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckResources(XElement newDesign, XElement? currentDesign, IShipyardPrefabPolicy prefabs)
        {
            if (prefabs == null) { throw new ArgumentNullException(nameof(prefabs)); }
            var existing = ExistingEntities(newDesign, currentDesign);
            var contained = new HashSet<ushort>(ContainedLinks(newDesign).Select(l => l.Contained));
            foreach (var item in newDesign.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (!TryGetId(item, out ushort id) || contained.Contains(id) || IsExisting(item, existing)) { continue; }
                if (!item.Elements().Any(c => IsPickableComponent(c.Name.LocalName) && IsTrue(c.Attribute("attached")))) { continue; }
                if (!prefabs.IsResourceOrCarried(IdentifierOf(item))) { continue; }
                yield return new ShipyardIssue(ShipyardIssueCode.ResourceAdded, ShipyardIssueSeverity.Error, new[] { id },
                    $"New item {id} ({IdentifierOf(item)}) is a resource or an item the crew carries: it must be gathered, made or bought by the crew.");
            }
        }

        /// <summary>
        /// <see cref="ShipyardIssueCode.LockedPropertyChanged"/> (error): a saved property that the editor can change but a crew
        /// cannot in game (<see cref="IShipyardPrefabPolicy.IsLockedProperty"/>: a reactor's MaxPowerOutput, an engine's MaxForce,
        /// a battery's Capacity, the item's healthmultiplier...) differs from the current design on an existing item, or from
        /// the prefab's value on a new item. Position, rotation, flip, links, wiring, labels and runtime state
        /// (<see cref="ShipyardDiff.IgnoredAttributes"/>) are never reported. A property missing on one side counts as the prefab's
        /// value (the game loads it so); a property whose prefab value is unknown is checked on existing items only.
        /// Values are compared case-insensitively, numbers (and lists of numbers) with a small tolerance, other lists as sets.
        /// </summary>
        public static IEnumerable<ShipyardIssue> CheckLockedProperties(XElement newDesign, XElement? currentDesign, IShipyardPrefabPolicy prefabs)
        {
            if (prefabs == null) { throw new ArgumentNullException(nameof(prefabs)); }
            var existing = ExistingEntities(newDesign, currentDesign);
            foreach (var item in newDesign.Elements().Where(e => e.Name.LocalName == "Item"))
            {
                if (!TryGetId(item, out ushort id)) { continue; }
                string identifier = IdentifierOf(item);
                existing.TryGetValue(id, out var before);
                if (before != null && !SameEntity(before, item)) { before = null; }
                foreach (var (elementName, after, old) in PropertyScopes(item, before))
                {
                    var names = after.Attributes().Select(a => a.Name.LocalName)
                        .Concat(old?.Attributes().Select(a => a.Name.LocalName) ?? Enumerable.Empty<string>())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(n => n, StringComparer.OrdinalIgnoreCase);
                    foreach (string name in names)
                    {
                        if (IsAlwaysAllowed(elementName, name) || ShipyardDiff.IgnoredAttributes.IsIgnored(elementName, name)) { continue; }
                        if (!prefabs.IsLockedProperty(identifier, elementName, name)) { continue; }
                        string? newValue = GetAttribute(after, name);
                        string? oldValue;
                        if (before != null)
                        {
                            oldValue = old != null ? GetAttribute(old, name) : null;
                            if (oldValue == null && newValue == null) { continue; }
                        }
                        else
                        {
                            if (newValue == null) { continue; }
                            oldValue = null;
                        }
                        if (oldValue == null || newValue == null)
                        {
                            string? prefabValue = prefabs.GetPrefabValue(identifier, elementName, name);
                            oldValue ??= prefabValue;
                            newValue ??= prefabValue;
                            if (oldValue == null || newValue == null) { continue; }
                        }
                        if (ValuesEqual(oldValue, newValue)) { continue; }
                        string where = elementName == "Item" ? name : $"{elementName}.{name}";
                        yield return new ShipyardIssue(ShipyardIssueCode.LockedPropertyChanged, ShipyardIssueSeverity.Error, new[] { id },
                            before != null
                                ? $"Item {id} ({identifier}): {where} changed from '{oldValue}' to '{newValue}': it cannot be changed in game."
                                : $"New item {id} ({identifier}): {where} is '{newValue}' instead of the prefab's '{oldValue}': it cannot be changed in game.");
                    }
                }
            }
        }

        /// <summary>
        /// The item element itself ("Item"), then each component element with the matching element of the current design
        /// (matched by name and position among the components of that name: components are saved in the order of the prefab).
        /// </summary>
        private static IEnumerable<(string ElementName, XElement After, XElement? Before)> PropertyScopes(XElement item, XElement? before)
        {
            yield return ("Item", item, before);
            var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var component in item.Elements())
            {
                string name = component.Name.LocalName;
                if (name.Equals("Upgrade", StringComparison.OrdinalIgnoreCase)) { continue; } // CheckUpgrades
                seen.TryGetValue(name, out int index);
                seen[name] = index + 1;
                var old = before?.Elements().Where(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase)).ElementAtOrDefault(index);
                yield return (name, component, old);
            }
        }

        /// <summary>
        /// Attributes a plan may always change, even if the game's property is editor-only: placement (rect, rotation, flip),
        /// identity, links, item swaps (<see cref="CheckItemSwaps"/>), and labels (the whole ItemLabel component: text and
        /// look of a sign are cosmetic, and ItemLabel's properties exist on the client only).
        /// </summary>
        private static bool IsAlwaysAllowed(string elementName, string attributeName)
        {
            if (elementName.Equals("ItemLabel", StringComparison.OrdinalIgnoreCase)) { return true; }
            if (!elementName.Equals("Item", StringComparison.OrdinalIgnoreCase)) { return false; }
            switch (attributeName.ToLowerInvariant())
            {
                case "id":
                case "identifier":
                case "name":
                case "rect":
                case "rotation":
                case "flippedx":
                case "flippedy":
                case "linked":
                case "pendingswap":
                case "availableswaps":
                case "isoverride":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// True if two saved values are the same: equal ignoring case, or lists (separated by ',' or ';') of the same numbers
        /// (relative tolerance 1e-4: "10000" and "10000.0" are equal), or the same set of other values ("a,b" and "B,A").
        /// </summary>
        public static bool ValuesEqual(string a, string b)
        {
            a = (a ?? "").Trim();
            b = (b ?? "").Trim();
            if (a.Equals(b, StringComparison.OrdinalIgnoreCase)) { return true; }
            var tokensA = Tokens(a);
            var tokensB = Tokens(b);
            var numbersA = tokensA.Select(ParseDouble).ToList();
            var numbersB = tokensB.Select(ParseDouble).ToList();
            if (numbersA.All(n => n.HasValue) && numbersB.All(n => n.HasValue))
            {
                if (numbersA.Count != numbersB.Count) { return false; }
                for (int i = 0; i < numbersA.Count; i++)
                {
                    double x = numbersA[i]!.Value, y = numbersB[i]!.Value;
                    if (Math.Abs(x - y) > 1e-4 * Math.Max(1.0, Math.Max(Math.Abs(x), Math.Abs(y)))) { return false; }
                }
                return true;
            }
            return new HashSet<string>(tokensA, StringComparer.OrdinalIgnoreCase).SetEquals(tokensB);

            static List<string> Tokens(string s) => s.Split(',', ';').Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            static double? ParseDouble(string s) =>
                double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) ? d : null;
        }

        private static string? GetAttribute(XElement e, string name) =>
            e.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;

        /// <summary>
        /// A copy of <paramref name="newDesign"/> without the new contents (see <see cref="CheckAddedContents"/>), nested ones included:
        /// their elements are removed and their IDs are taken out of the <c>contained</c> attributes. Existing contents are kept.
        /// </summary>
        public static XElement StripAddedContents(XElement newDesign, XElement? currentDesign)
        {
            var result = new XElement(newDesign);
            var existing = ExistingEntities(newDesign, currentDesign);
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
            var existing = ExistingEntities(newDesign, currentDesign);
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

        /// <summary>
        /// The entities of <paramref name="currentDesign"/> by the ID of their match in <paramref name="newDesign"/>
        /// (<see cref="ShipyardEntityMatch"/>: by position and identifier, then ID), so that designs loaded in different sessions,
        /// whose IDs differ, are checked correctly. Unmatched entities of the current design are left out.
        /// </summary>
        private static Dictionary<ushort, XElement> ExistingEntities(XElement newDesign, XElement? currentDesign)
        {
            var result = new Dictionary<ushort, XElement>();
            if (currentDesign == null) { return result; }
            var oldById = new Dictionary<ushort, XElement>();
            foreach (var e in currentDesign.Elements())
            {
                if (TryGetId(e, out ushort id)) { oldById.TryAdd(id, e); }
            }
            foreach (var (newId, oldId) in ShipyardEntityMatch.Compute(currentDesign, newDesign).NewToOld)
            {
                if (oldById.TryGetValue(oldId, out var e)) { result[newId] = e; }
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
