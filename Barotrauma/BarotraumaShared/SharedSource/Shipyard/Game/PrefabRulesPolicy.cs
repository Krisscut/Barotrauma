// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// Game-side <see cref="IShipyardPrefabPolicy"/>, from the loaded item prefabs and the [Serialize]/[Editable] attributes of
    /// the item and component classes. See docs/two-worlds/design/balance-rules.md ("Attached resources", "Editor-only properties").
    /// Caches per instance only (no static state): create one per check.
    /// </summary>
    public sealed class PrefabRulesPolicy : IShipyardPrefabPolicy
    {
        private const string HealthMultiplier = "healthmultiplier";

        private readonly Dictionary<string, Type?> typesByElementName = new Dictionary<string, Type?>(StringComparer.OrdinalIgnoreCase);

        public bool IsResourceOrCarried(string itemIdentifier)
        {
            if (IsCarriedItem(itemIdentifier)) { return true; }
            return TryGetPrefab(itemIdentifier, out ItemPrefab? prefab) && IsResourceConfig(prefab.ConfigElement.Element);
        }

        /// <summary>
        /// Items that are attachable and reattachable like a device, but that a crew carries rather than installs. No prefab data
        /// tells them apart from a button or a sensor (their tags are "detonator", "scanner", "traitormissionitem": the last one
        /// is also on weapons), so they are listed by identifier. A switch, not a collection: no static state.
        /// </summary>
        public static bool IsCarriedItem(string itemIdentifier)
        {
            switch ((itemIdentifier ?? "").Trim().ToLowerInvariant())
            {
                case "detonator":
                case "timeddetonator":
                case "ruinscanner":
                case "huskfigurine":
                case "partybanner":
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>
        /// True if a prefab config (an &lt;Item&gt; element of the content files) is a resource or a catalogue item, from prefab
        /// data rather than a list, so that modded and future ores and plants are covered:
        /// <list type="bullet">
        /// <item>a <c>Holdable</c> with <c>attachable="true"</c> and <c>reattachable="false"</c>: the game attaches it to a cave
        /// wall when it spawns, and once picked it can never be attached again (ores, minerals, medical plants: 40+ prefabs);</item>
        /// <item>an <c>ItemCatalogBlueprint</c> component (Home &amp; Harbor <c>blueprint_*</c> items, which place another item):
        /// matched by element name only, the DLC code is not referenced.</item>
        /// </list>
        /// </summary>
        public static bool IsResourceConfig(XElement? config)
        {
            if (config == null) { return false; }
            foreach (var component in config.Elements())
            {
                string name = component.Name.LocalName;
                if (name.Equals("ItemCatalogBlueprint", StringComparison.OrdinalIgnoreCase)) { return true; }
                if (name.Equals("Holdable", StringComparison.OrdinalIgnoreCase)
                    && GetBool(component, "attachable") == true
                    && GetBool(component, "reattachable") == false)
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsLockedProperty(string itemIdentifier, string elementName, string attributeName)
        {
            if (IsItemElement(elementName) && attributeName.Equals(HealthMultiplier, StringComparison.OrdinalIgnoreCase)) { return true; }
            var type = ResolveType(elementName);
            return type != null && FindProperty(type, attributeName) is PropertyInfo property && IsLocked(property);
        }

        /// <summary>
        /// True if the property of <paramref name="type"/> (an <see cref="Item"/> or an <see cref="ItemComponent"/> type) named
        /// <paramref name="attributeName"/> (case-insensitive) is locked: saved in the .sub (<c>IsPropertySaveable.Yes</c>),
        /// shown by the editor (<see cref="Editable"/>), and not editable in game (no <see cref="InGameEditable"/>, no
        /// <see cref="ConditionallyEditable"/> with <c>onlyInEditors: false</c>).
        /// Properties declared only in client or server partial classes are seen only by that build.
        /// </summary>
        public static bool IsLockedProperty(Type type, string attributeName) =>
            type != null && FindProperty(type, attributeName) is PropertyInfo property && IsLocked(property);

        public string? GetPrefabValue(string itemIdentifier, string elementName, string attributeName)
        {
            if (!TryGetPrefab(itemIdentifier, out ItemPrefab? prefab)) { return null; }
            if (IsItemElement(elementName))
            {
                if (attributeName.Equals(HealthMultiplier, StringComparison.OrdinalIgnoreCase)) { return "1"; }
                // Item.Tags always holds the prefab's tags, in no particular order
                if (attributeName.Equals(nameof(Item.Tags), StringComparison.OrdinalIgnoreCase)) { return string.Join(",", prefab.Tags); }
            }
            var type = ResolveType(elementName);
            if (type == null) { return null; }
            XElement? config = IsItemElement(elementName)
                ? prefab.ConfigElement.Element
                // the first component with this name: for an item with two components of the same type (rare), the second one
                // is compared with the first one's config
                : prefab.ConfigElement.Element.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(elementName, StringComparison.OrdinalIgnoreCase));
            if (config == null) { return null; }
            return GetPrefabValue(type, config, attributeName);
        }

        /// <summary>
        /// The value of a property for a new object configured by <paramref name="config"/> (the prefab's &lt;Item&gt; element or one
        /// of its component elements): the config's attribute if it has one, else the [Serialize] default, written as
        /// <c>SerializableProperty.SerializeProperties</c> writes it. Null for unknown properties, properties with a custom
        /// default and types it does not handle.
        /// </summary>
        public static string? GetPrefabValue(Type type, XElement config, string attributeName)
        {
            if (type == null || config == null) { return null; }
            if (FindProperty(type, attributeName) is not PropertyInfo property) { return null; }
            if (property.GetCustomAttributes(true).OfType<CustomDefaultValueAttribute>().Any()) { return null; }
            var serialize = property.GetCustomAttributes(true).OfType<Serialize>().FirstOrDefault();
            if (serialize == null) { return null; }
            var attribute = config.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(property.Name, StringComparison.OrdinalIgnoreCase));
            object? raw = attribute != null ? attribute.Value : serialize.DefaultValue;
            if (raw == null) { return null; }
            string text = raw is IFormattable formattable ? formattable.ToString(null, CultureInfo.InvariantCulture) : raw.ToString() ?? "";
            return Format(property.PropertyType, text);
        }

        private static bool IsItemElement(string elementName) => elementName.Equals("Item", StringComparison.OrdinalIgnoreCase);

        private static bool TryGetPrefab(string itemIdentifier, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ItemPrefab? prefab)
        {
            prefab = null;
            if (string.IsNullOrWhiteSpace(itemIdentifier)) { return false; }
            return ItemPrefab.Prefabs.TryGet(itemIdentifier.ToIdentifier(), out prefab) && prefab?.ConfigElement != null;
        }

        private Type? ResolveType(string elementName)
        {
            if (string.IsNullOrWhiteSpace(elementName)) { return null; }
            if (IsItemElement(elementName)) { return typeof(Item); }
            if (!typesByElementName.TryGetValue(elementName, out Type? type))
            {
                // the same lookup as ItemComponent.Load, without the plugin components (mods are not supported by the shipyard)
                type = ReflectionUtils.GetDerivedNonAbstract<ItemComponent>()
                    .Append(typeof(ItemComponent))
                    .FirstOrDefault(t => t.Name.Equals(elementName, StringComparison.OrdinalIgnoreCase));
                typesByElementName[elementName] = type;
            }
            return type;
        }

        private static PropertyInfo? FindProperty(Type type, string attributeName)
        {
            if (string.IsNullOrWhiteSpace(attributeName)) { return null; }
            // most derived first: a property hidden with "new" is found once per declaring type
            return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.Name.Equals(attributeName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => InheritanceDepth(p.DeclaringType))
                .FirstOrDefault();
        }

        private static int InheritanceDepth(Type? type)
        {
            int depth = 0;
            for (; type != null; type = type.BaseType) { depth++; }
            return depth;
        }

        private static bool IsLocked(PropertyInfo property)
        {
            var attributes = property.GetCustomAttributes(true);
            if (!attributes.OfType<Serialize>().Any(s => s.IsSaveable == IsPropertySaveable.Yes)) { return false; }
            var editable = attributes.OfType<Editable>().ToList();
            if (editable.Count == 0) { return false; }
            if (editable.Any(e => e is InGameEditable)) { return false; }
            if (editable.Any(e => e is ConditionallyEditable { OnlyInEditors: false })) { return false; }
            return true;
        }

        private static bool? GetBool(XElement element, string attributeName)
        {
            var attribute = element.Attributes().FirstOrDefault(a => a.Name.LocalName.Equals(attributeName, StringComparison.OrdinalIgnoreCase));
            return attribute != null && bool.TryParse(attribute.Value.Trim(), out bool value) ? value : null;
        }

        private static string? Format(Type type, string text)
        {
            text = text.Trim();
            var culture = CultureInfo.InvariantCulture;
            if (type == typeof(string) || type == typeof(Identifier)) { return text; }
            if (type == typeof(bool)) { return bool.TryParse(text, out bool b) ? b.ToString() : null; }
            if (type == typeof(int)) { return int.TryParse(text, NumberStyles.Integer, culture, out int i) ? i.ToString(culture) : null; }
            if (type == typeof(float))
            {
                return float.TryParse(text, NumberStyles.Float, culture, out float f) ? f.ToString("G", culture) : null;
            }
            if (type.IsEnum) { return Enum.TryParse(type, text, ignoreCase: true, out object? e) ? e!.ToString() : null; }
#pragma warning disable CS0618 // ColorToString: the format SerializeProperties writes
            if (type == typeof(Color)) { return XMLExtensions.ColorToString(XMLExtensions.ParseColor(text, errorMessages: false)); }
#pragma warning restore CS0618
            if (type == typeof(Vector2)) { return XMLExtensions.Vector2ToString(XMLExtensions.ParseVector2(text, errorMessages: false)); }
            if (type == typeof(Vector3)) { return XMLExtensions.Vector3ToString(XMLExtensions.ParseVector3(text, errorMessages: false)); }
            if (type == typeof(Vector4)) { return XMLExtensions.Vector4ToString(XMLExtensions.ParseVector4(text, errorMessages: false)); }
            if (type == typeof(Point)) { return XMLExtensions.PointToString(XMLExtensions.ParsePoint(text, errorMessages: false)); }
            if (type == typeof(Rectangle)) { return XMLExtensions.RectToString(XMLExtensions.ParseRect(text, requireSize: false, errorMessages: false)); }
            return null;
        }
    }
}
