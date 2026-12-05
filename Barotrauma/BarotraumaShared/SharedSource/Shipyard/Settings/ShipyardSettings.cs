// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>Why an item prefab is shown or hidden in the shipyard editor's entity list.</summary>
    public enum ShipyardVisibilityReason
    {
        /// <summary>Shown: no setting hides it.</summary>
        Default,
        /// <summary>Shown: the item is in <see cref="ShipyardSettings.AllowedItems"/>, which wins over everything else.</summary>
        AllowedItem,
        /// <summary>Hidden: the item is in <see cref="ShipyardSettings.HiddenItems"/>.</summary>
        HiddenItem,
        /// <summary>Hidden: one of its categories is in <see cref="ShipyardSettings.HiddenCategories"/>.</summary>
        HiddenCategory,
        /// <summary>Hidden: a loose pick-up item and <see cref="ShipyardSettings.HideLooseItems"/> is on.</summary>
        LooseItem
    }

    /// <summary>
    /// Tuning of what the shipyard editor offers, changed from inside the game (temporary playtest tool, see
    /// docs/two-worlds/design/balance-rules.md). It only decides what the entity list shows: <see cref="ShipyardRules"/> stays
    /// the authority on what a design may contain. Identifiers and category names are case-insensitive.
    /// </summary>
    public sealed class ShipyardSettings
    {
        public const string ElementName = "ShipyardSettings";

        /// <summary>Hide items that could only be placed loose (T75 rule). On by default.</summary>
        public bool HideLooseItems { get; set; } = true;

        /// <summary>Entity categories hidden entirely (names of <c>MapEntityCategory</c> values: "Material", "Medical"...).</summary>
        public HashSet<string> HiddenCategories { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Item identifiers always hidden.</summary>
        public HashSet<string> HiddenItems { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Item identifiers always shown, whatever the other settings say.</summary>
        public HashSet<string> AllowedItems { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Decides whether an item prefab is shown. <paramref name="categories"/> are the names of the prefab's categories,
        /// <paramref name="isLoose"/> whether it could only be placed as a loose item.
        /// </summary>
        public ShipyardVisibilityReason Decide(string identifier, IEnumerable<string> categories, bool isLoose)
        {
            if (AllowedItems.Contains(identifier)) { return ShipyardVisibilityReason.AllowedItem; }
            if (HiddenItems.Contains(identifier)) { return ShipyardVisibilityReason.HiddenItem; }
            if (categories.Any(HiddenCategories.Contains)) { return ShipyardVisibilityReason.HiddenCategory; }
            if (isLoose && HideLooseItems) { return ShipyardVisibilityReason.LooseItem; }
            return ShipyardVisibilityReason.Default;
        }

        public static bool IsShown(ShipyardVisibilityReason reason) =>
            reason == ShipyardVisibilityReason.Default || reason == ShipyardVisibilityReason.AllowedItem;

        /// <summary>Always hide this item (removes it from the allowed items).</summary>
        public void Hide(string identifier)
        {
            AllowedItems.Remove(identifier);
            HiddenItems.Add(identifier);
        }

        /// <summary>Always show this item (removes it from the hidden items).</summary>
        public void Allow(string identifier)
        {
            HiddenItems.Remove(identifier);
            AllowedItems.Add(identifier);
        }

        /// <summary>Back to the category and loose-item settings for this item.</summary>
        public void Reset(string identifier)
        {
            HiddenItems.Remove(identifier);
            AllowedItems.Remove(identifier);
        }

        public XElement ToXml()
        {
            return new XElement(ElementName,
                new XAttribute("hidelooseitems", HideLooseItems),
                HiddenCategories.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).Select(c => new XElement("HiddenCategory", new XAttribute("name", c))),
                HiddenItems.OrderBy(i => i, StringComparer.OrdinalIgnoreCase).Select(i => new XElement("HiddenItem", new XAttribute("identifier", i))),
                AllowedItems.OrderBy(i => i, StringComparer.OrdinalIgnoreCase).Select(i => new XElement("AllowedItem", new XAttribute("identifier", i))));
        }

        /// <summary>Reads settings written by <see cref="ToXml"/>; missing parts keep their defaults, unknown elements are ignored.</summary>
        public static ShipyardSettings FromXml(XElement? element)
        {
            var settings = new ShipyardSettings();
            if (element == null) { return settings; }
            if (bool.TryParse(element.Attribute("hidelooseitems")?.Value, out bool hideLoose)) { settings.HideLooseItems = hideLoose; }
            AddValues(element, "HiddenCategory", "name", settings.HiddenCategories);
            AddValues(element, "HiddenItem", "identifier", settings.HiddenItems);
            AddValues(element, "AllowedItem", "identifier", settings.AllowedItems);
            return settings;
        }

        private static void AddValues(XElement element, string childName, string attributeName, HashSet<string> target)
        {
            foreach (var child in element.Elements())
            {
                if (!child.Name.LocalName.Equals(childName, StringComparison.OrdinalIgnoreCase)) { continue; }
                string? value = child.Attribute(attributeName)?.Value?.Trim();
                if (!string.IsNullOrEmpty(value)) { target.Add(value); }
            }
        }
    }
}
