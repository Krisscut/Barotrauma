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
    /// <summary>Prices used by <see cref="ShipyardDiff"/>. The game will implement it later (prefab prices, store multipliers...).</summary>
    public interface IShipyardPriceProvider
    {
        /// <summary>Price of building this entity (an &lt;Item&gt;, &lt;Structure&gt;... element of the new design). 0 if free. Never negative.</summary>
        int GetBuildPrice(XElement entity);

        /// <summary>Price of modifying an entity that exists in both designs (moved, rewired, settings changed). 0 if free. Never negative.</summary>
        int GetModificationPrice(XElement before, XElement after);
    }

    /// <summary>What happened to an entity between two designs.</summary>
    public enum ShipyardChangeKind { Added, Removed, Modified, Replaced }

    /// <summary>One entity that differs between two designs.</summary>
    /// <param name="Kind">The kind of change.</param>
    /// <param name="Id">The entity ID (the same in both designs for Modified and Replaced).</param>
    /// <param name="ElementName">Element name of the entity in the new design (in the old one for Removed).</param>
    /// <param name="Identifier">Prefab identifier of the entity in the new design (in the old one for Removed); empty when the element has none (hulls, gaps, waypoints).</param>
    /// <param name="Before">The element in the old design; null for Added.</param>
    /// <param name="After">The element in the new design; null for Removed.</param>
    /// <param name="Price">What the crew pays for this change. Always 0 for Removed (removals never give money).</param>
    public sealed record ShipyardChange(ShipyardChangeKind Kind, ushort Id, string ElementName, string Identifier,
                                        XElement? Before, XElement? After, int Price);

    /// <summary>
    /// The differences between two submarine designs (root &lt;Submarine&gt; elements of .sub files) and what they cost.
    /// Pure logic: no game state.
    /// </summary>
    public sealed class ShipyardDiff
    {
        /// <summary>
        /// Attributes that change without a real edit, so they never make an entity "Modified". Single place to maintain.
        /// The root &lt;Submarine&gt; attributes are not compared at all (checkval, gameversion, price, dimensions, previewimage...
        /// are recomputed on every save), see <see cref="Compute"/>.
        /// Names are matched case-insensitively. Child elements of an entity (components) are compared too, with the same rules.
        /// </summary>
        public static class IgnoredAttributes
        {
            /// <summary>
            /// True if the attribute of an element with this name is runtime state. Names are matched case-insensitively.
            /// This is the single list to maintain (a switch, not a static collection: no static state).
            /// </summary>
            public static bool IsIgnored(string elementName, string attributeName)
            {
                switch (attributeName.ToLowerInvariant())
                {
                    // Ignored on every element (runtime/save state written by Item.Save, Structure.Save...).
                    case "hasbeeninstantiatedonce":   // set when the item was spawned once (initial supplies)
                    case "conditionpercentage":       // damage/wear, not a design choice
                    case "markedfordeconstruction":   // runtime flag
                    case "oninsertedeffectsapplied":  // runtime flag
                    case "voltage":                   // Powered: current power state
                    case "currpowerconsumption":      // Powered: current power state
                    case "isactive":                  // component runtime activity flag
                    case "contained":                 // ItemContainer contents: loadout moves constantly (contained items are separate entities)
                        return true;
                }
                // Ignored only on elements with the given name (hulls, and operating state of components).
                switch (elementName)
                {
                    case "Hull":
                        return Matches(attributeName, "Oxygen", "water", "backgroundsections");
                    case "Door":
                        return Matches(attributeName, "IsOpen");
                    case "Controller":
                        return Matches(attributeName, "State");
                    case "PowerContainer":
                        return Matches(attributeName, "Charge");
                    case "Reactor":
                        return Matches(attributeName, "FissionRate", "TurbineOutput", "Temperature", "Load", "AvailableFuel",
                                       "CorrectTurbineOutput", "TargetFissionRate", "TargetTurbineOutput",
                                       "TemperatureCritical", "PowerOn");
                    default:
                        return false;
                }
            }

            private static bool Matches(string attributeName, params string[] names)
            {
                foreach (string n in names)
                {
                    if (string.Equals(n, attributeName, StringComparison.OrdinalIgnoreCase)) { return true; }
                }
                return false;
            }
        }

        private ShipyardDiff(IReadOnlyList<ShipyardChange> changes)
        {
            Changes = changes;
            Removed = changes.Where(c => c.Kind == ShipyardChangeKind.Removed).ToList();
            long total = changes.Sum(c => (long)c.Price);
            TotalPrice = (int)Math.Min(total, int.MaxValue);
        }

        /// <summary>Every change, ordered by entity ID (Removed ones included).</summary>
        public IReadOnlyList<ShipyardChange> Changes { get; }

        /// <summary>What the crew pays to go from the old design to the new one.</summary>
        public int TotalPrice { get; }

        /// <summary>The removed entities: listed, never priced (removals give no money).</summary>
        public IReadOnlyList<ShipyardChange> Removed { get; }

        /// <summary>True if the designs are the same for the shipyard.</summary>
        public bool IsEmpty => Changes.Count == 0;

        /// <summary>
        /// Computes the changes. Entities are the child elements of the roots, matched by their ID attribute.
        /// </summary>
        /// <exception cref="ArgumentException">An entity has a missing/invalid ID, or an ID is used twice in the same design.</exception>
        /// <exception cref="InvalidOperationException">The price provider returned a negative price.</exception>
        public static ShipyardDiff Compute(XElement before, XElement after, IShipyardPriceProvider prices)
        {
            if (before == null) { throw new ArgumentNullException(nameof(before)); }
            if (after == null) { throw new ArgumentNullException(nameof(after)); }
            if (prices == null) { throw new ArgumentNullException(nameof(prices)); }

            var oldEntities = IndexById(before, nameof(before));
            var newEntities = IndexById(after, nameof(after));

            var changes = new List<ShipyardChange>();
            foreach (ushort id in oldEntities.Keys.Union(newEntities.Keys).OrderBy(i => i))
            {
                oldEntities.TryGetValue(id, out var oldEl);
                newEntities.TryGetValue(id, out var newEl);
                if (newEl == null)
                {
                    changes.Add(new ShipyardChange(ShipyardChangeKind.Removed, id, oldEl!.Name.LocalName, IdentifierOf(oldEl), oldEl, null, 0));
                }
                else if (oldEl == null)
                {
                    changes.Add(Priced(ShipyardChangeKind.Added, id, null, newEl, prices.GetBuildPrice(newEl)));
                }
                else if (oldEl.Name != newEl.Name || IdentifierOf(oldEl) != IdentifierOf(newEl))
                {
                    changes.Add(Priced(ShipyardChangeKind.Replaced, id, oldEl, newEl, prices.GetBuildPrice(newEl)));
                }
                else if (Canonical(oldEl) != Canonical(newEl))
                {
                    changes.Add(Priced(ShipyardChangeKind.Modified, id, oldEl, newEl, prices.GetModificationPrice(oldEl, newEl)));
                }
            }
            return new ShipyardDiff(changes);
        }

        private static ShipyardChange Priced(ShipyardChangeKind kind, ushort id, XElement? oldEl, XElement newEl, int price)
        {
            if (price < 0)
            {
                throw new InvalidOperationException($"The price provider returned a negative price ({price}) for entity {id} ({newEl.Name.LocalName}).");
            }
            return new ShipyardChange(kind, id, newEl.Name.LocalName, IdentifierOf(newEl), oldEl, newEl, price);
        }

        private static string IdentifierOf(XElement e) => (string?)e.Attribute("identifier") ?? "";

        private static Dictionary<ushort, XElement> IndexById(XElement root, string designName)
        {
            var result = new Dictionary<ushort, XElement>();
            foreach (var e in root.Elements())
            {
                string? raw = (string?)e.Attribute("ID");
                if (!ushort.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out ushort id))
                {
                    throw new ArgumentException($"Design '{designName}': element <{e.Name.LocalName}> has a missing or invalid ID ('{raw}').", designName);
                }
                if (!result.TryAdd(id, e))
                {
                    throw new ArgumentException($"Design '{designName}': duplicate entity ID {id} (<{result[id].Name.LocalName}> and <{e.Name.LocalName}>).", designName);
                }
            }
            return result;
        }

        /// <summary>Order- and whitespace-independent (for attributes) text form of an element, without ignored attributes.</summary>
        private static string Canonical(XElement element)
        {
            var sb = new StringBuilder();
            Append(sb, element);
            return sb.ToString();
        }

        private static void Append(StringBuilder sb, XElement e)
        {
            string name = e.Name.LocalName;
            sb.Append('<').Append(name);
            foreach (var attr in e.Attributes()
                .Where(a => !a.IsNamespaceDeclaration && !IgnoredAttributes.IsIgnored(name, a.Name.LocalName))
                .OrderBy(a => a.Name.LocalName.ToLowerInvariant(), StringComparer.Ordinal))
            {
                sb.Append(' ').Append(attr.Name.LocalName.ToLowerInvariant()).Append("=\"").Append(attr.Value.Replace("\"", "&quot;")).Append('"');
            }
            sb.Append('>');
            foreach (var child in e.Elements()) { Append(sb, child); }
            sb.Append("</").Append(name).Append('>');
        }
    }
}
