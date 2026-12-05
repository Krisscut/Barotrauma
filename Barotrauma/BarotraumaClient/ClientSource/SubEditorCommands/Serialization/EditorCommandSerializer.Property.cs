// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Microsoft.Xna.Framework;

namespace Barotrauma
{
    // Owned by T61b: PropertyCommand (see EditorCommandSerializer.cs).
    // <property name="Range" receivers="12:3 15" value="500"><old value="400" receivers="12:3 15"/></property>
    internal static partial class EditorCommandSerializer
    {
        private static partial Command? DeserializeProperty(XElement element, IEditorEntityResolver resolver)
        {
            string? name = element.Attribute("name")?.Value;
            string? newText = element.Attribute("value")?.Value;
            if (string.IsNullOrEmpty(name) || newText == null) { return null; }
            var propertyName = name.ToIdentifier();

            var receivers = ResolveReceivers(ReadRefs(element, "receivers"), resolver);
            if (receivers == null || receivers.Count == 0) { return null; }

            // All the receivers must have the property, and the type of the first one decides how the text is read.
            Type? propertyType = null;
            foreach (var receiver in receivers)
            {
                if (receiver.SerializableProperties == null ||
                    !receiver.SerializableProperties.TryGetValue(propertyName, out SerializableProperty? property))
                {
                    return null;
                }
                propertyType ??= property.PropertyType;
            }

            object? newValue = TextToValue(propertyType!, newText);
            if (newValue == null) { return null; }

            var oldValues = new Dictionary<object, List<ISerializableEntity>>();
            foreach (var oldElement in element.Elements("old"))
            {
                string? oldText = oldElement.Attribute("value")?.Value;
                var oldReceivers = ResolveReceivers(ReadRefs(oldElement, "receivers"), resolver);
                if (oldText == null || oldReceivers == null) { return null; }
                object? oldValue = TextToValue(propertyType!, oldText);
                if (oldValue == null) { return null; }
                if (oldValues.TryGetValue(oldValue, out var group)) { group.AddRange(oldReceivers); }
                else { oldValues[oldValue] = oldReceivers; }
            }

            return new PropertyCommand(receivers, propertyName, newValue, oldValues);
        }

        private static List<ISerializableEntity>? ResolveReceivers(List<EditorRef>? refs, IEditorEntityResolver resolver)
        {
            if (refs == null) { return null; }
            var result = new List<ISerializableEntity>(refs.Count);
            foreach (var r in refs)
            {
                var receiver = r.Resolve(resolver);
                if (receiver == null) { return null; }
                result.Add(receiver);
            }
            return result;
        }

        /// <summary>A property value as text, in the invariant culture and the formats of the sub file (<see cref="SerializableProperty.SerializeProperties"/>).</summary>
        public static string ValueToText(object value) => value switch
        {
            bool b => b ? "true" : "false",
            float f => f.ToString("G", CultureInfo.InvariantCulture),
            int i => i.ToString(CultureInfo.InvariantCulture),
            ushort u => u.ToString(CultureInfo.InvariantCulture),
            Point p => XMLExtensions.PointToString(p),
            Vector2 v => XMLExtensions.Vector2ToString(v),
            Vector3 v => XMLExtensions.Vector3ToString(v),
            Vector4 v => XMLExtensions.Vector4ToString(v),
            Color c => XMLExtensions.ColorToString(c),
            Rectangle r => XMLExtensions.RectToString(r),
            string[] a => string.Join(';', a),
            Identifier[] a => string.Join(';', a.Select(i => i.Value)),
            Enum e => e.ToString(),
            _ => value.ToString() ?? string.Empty
        };

        /// <summary>The inverse of <see cref="ValueToText"/> for a property of the given type. Null when the text is not a valid value or the type is not supported.</summary>
        public static object? TextToValue(Type type, string text)
        {
            try
            {
                if (type == typeof(bool)) { return text switch { "true" => true, "false" => false, _ => null }; }
                if (type == typeof(float)) { return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : null; }
                if (type == typeof(int)) { return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i) ? i : null; }
                if (type == typeof(ushort)) { return ushort.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ushort u) ? u : null; }
                if (type == typeof(string)) { return text; }
                if (type == typeof(Identifier)) { return text.ToIdentifier(); }
                if (type == typeof(LanguageIdentifier)) { return text.ToLanguageIdentifier(); }
                if (type == typeof(LocalizedString)) { return new RawLString(text); }
                if (type == typeof(Point)) { return XMLExtensions.ParsePoint(text, errorMessages: false); }
                if (type == typeof(Vector2)) { return XMLExtensions.ParseVector2(text, errorMessages: false); }
                if (type == typeof(Vector3)) { return XMLExtensions.ParseVector3(text, errorMessages: false); }
                if (type == typeof(Vector4)) { return XMLExtensions.ParseVector4(text, errorMessages: false); }
                if (type == typeof(Color)) { return XMLExtensions.ParseColor(text, errorMessages: false); }
                if (type == typeof(Rectangle)) { return XMLExtensions.ParseRect(text, requireSize: false, errorMessages: false); }
                if (type == typeof(string[])) { return text.Length == 0 ? Array.Empty<string>() : text.Split(';'); }
                if (type == typeof(Identifier[])) { return (text.Length == 0 ? Array.Empty<string>() : text.Split(';')).ToIdentifiers().ToArray(); }
                if (type.IsEnum) { return Enum.TryParse(type, text, ignoreCase: true, out object? e) ? e : null; }
            }
            catch (Exception)
            {
                return null;
            }
            return null;
        }
    }
}
