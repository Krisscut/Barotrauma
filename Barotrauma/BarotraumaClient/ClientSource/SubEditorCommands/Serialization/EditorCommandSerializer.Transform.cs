// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Barotrauma
{
    // Owned by T61a: TransformCommand and TransformToolCommand (see EditorCommandSerializer.cs).
    internal static partial class EditorCommandSerializer
    {
        #region Value formatting (invariant culture, round-trippable)

        public static string FormatFloat(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        public static bool TryParseFloat(string? text, out float value)
        {
            value = 0f;
            return text != null
                && float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && float.IsFinite(value);
        }

        /// <summary>"x,y"</summary>
        public static string FormatVector(Vector2 v) => $"{FormatFloat(v.X)},{FormatFloat(v.Y)}";

        public static bool TryParseVector(string? text, out Vector2 value)
        {
            value = default;
            string[]? parts = text?.Split(',');
            if (parts is not { Length: 2 }) { return false; }
            if (!TryParseFloat(parts[0], out float x) || !TryParseFloat(parts[1], out float y)) { return false; }
            value = new Vector2(x, y);
            return true;
        }

        /// <summary>"x1,y1;x2,y2;..." (empty for no vectors)</summary>
        public static string FormatVectors(IEnumerable<Vector2> vectors) => string.Join(";", vectors.Select(FormatVector));

        public static bool TryParseVectors(string? text, out List<Vector2> value)
        {
            value = new List<Vector2>();
            if (text == null) { return false; }
            if (text.Length == 0) { return true; }
            foreach (string part in text.Split(';'))
            {
                if (!TryParseVector(part, out Vector2 v)) { return false; }
                value.Add(v);
            }
            return true;
        }

        /// <summary>"x,y,w,h x,y,w,h ..." (empty for no rectangles)</summary>
        public static string FormatRects(IEnumerable<Rectangle> rects) =>
            string.Join(" ", rects.Select(r => string.Join(",", new[] { r.X, r.Y, r.Width, r.Height }.Select(i => i.ToString(CultureInfo.InvariantCulture)))));

        public static bool TryParseRects(string? text, out List<Rectangle> value)
        {
            value = new List<Rectangle>();
            if (text == null) { return false; }
            foreach (string part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] n = part.Split(',');
                if (n.Length != 4) { return false; }
                var ints = new int[4];
                for (int i = 0; i < 4; i++)
                {
                    if (!int.TryParse(n[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out ints[i])) { return false; }
                }
                value.Add(new Rectangle(ints[0], ints[1], ints[2], ints[3]));
            }
            return true;
        }

        #endregion

        private static partial Command? DeserializeTransform(XElement element, IEditorEntityResolver resolver)
        {
            if (!bool.TryParse(element.Attribute("resized")?.Value, out bool resized)) { return null; }
            if (ReadRefs(element, "receivers") is not { } refs) { return null; }
            if (!TryParseRects(element.Attribute("new")?.Value, out var newData)) { return null; }
            if (!TryParseRects(element.Attribute("old")?.Value, out var oldData)) { return null; }
            if (refs.Count != newData.Count || refs.Count != oldData.Count) { return null; }

            var receivers = new List<MapEntity>(refs.Count);
            foreach (EditorRef r in refs)
            {
                if (r.ComponentIndex >= 0 || r.ResolveEntity(resolver) is not MapEntity entity) { return null; }
                receivers.Add(entity);
            }
            return new TransformCommand(receivers, newData, oldData, resized);
        }

        private static partial Command? DeserializeTransformTool(XElement element, IEditorEntityResolver resolver)
        {
            if (!TryParseVector(element.Attribute("pivot")?.Value, out Vector2 pivot)) { return null; }
            if (!TryParseVector(element.Attribute("wirepivot")?.Value, out Vector2 wirePivot)) { return null; }
            if (!TryParseOptionalFloat(element, "scalemult", out float? scaleMult)) { return null; }
            if (!TryParseOptionalFloat(element, "rotation", out float? rotation)) { return null; }

            var data = new Dictionary<MapEntity, SubEditorScreen.TransformData>();
            foreach (XElement e in element.Elements("entity"))
            {
                if (!EditorRef.TryParse(e.Attribute("ref")?.Value, out EditorRef entityRef) || entityRef.ComponentIndex >= 0) { return null; }
                if (entityRef.ResolveEntity(resolver) is not MapEntity entity || data.ContainsKey(entity)) { return null; }
                if (!TryParseFloat(e.Attribute("scale")?.Value, out float scale)) { return null; }
                if (!TryParseFloat(e.Attribute("rotation")?.Value, out float entityRotation)) { return null; }
                if (!TryParseVector(e.Attribute("pos")?.Value, out Vector2 pos)) { return null; }
                if (!TryParseRects(e.Attribute("rect")?.Value, out var rects) || rects.Count != 1) { return null; }
                Vector2? texOffset = null;
                if (e.Attribute("texoffset") != null)
                {
                    if (!TryParseVector(e.Attribute("texoffset")?.Value, out Vector2 offset)) { return null; }
                    texOffset = offset;
                }

                if (!TryReadComponents<Wire, (List<Vector2>, float)>(e, "wires", "wire", resolver, c =>
                    {
                        if (!TryParseFloat(c.Attribute("width")?.Value, out float width)) { return null; }
                        if (!TryParseVectors(c.Attribute("nodes")?.Value, out var nodes)) { return null; }
                        return (nodes, width);
                    }, out Dictionary<Wire, (List<Vector2> Nodes, float Width)>? wires)) { return null; }
                if (!TryReadComponents<ItemLabel, float>(e, "labels", "label", resolver,
                    c => TryParseFloat(c.Attribute("value")?.Value, out float v) ? v : null, out var labels)) { return null; }
                if (!TryReadComponents<LightComponent, float>(e, "lights", "light", resolver,
                    c => TryParseFloat(c.Attribute("value")?.Value, out float v) ? v : null, out var lights)) { return null; }
                if (!TryReadComponents<Turret, Vector2>(e, "turrets", "turret", resolver,
                    c => TryParseVector(c.Attribute("value")?.Value, out Vector2 v) ? v : null, out var turrets)) { return null; }

                data[entity] = new SubEditorScreen.TransformData(scale, entityRotation, pos, rects[0], texOffset, wires!, labels!, lights!, turrets!);
            }
            if (data.Count == 0) { return null; }
            return TransformToolCommand.FromReplica(data, pivot, wirePivot, scaleMult, rotation);
        }

        private static bool TryParseOptionalFloat(XElement element, string name, out float? value)
        {
            value = null;
            if (element.Attribute(name) == null) { return true; }
            if (!TryParseFloat(element.Attribute(name)?.Value, out float f)) { return false; }
            value = f;
            return true;
        }

        /// <summary>
        /// Reads a dictionary keyed by item component. A missing container element gives null (the entity is not an item), an
        /// empty one an empty dictionary. False when a reference does not resolve to a <typeparamref name="TComponent"/> or a value is malformed.
        /// </summary>
        private static bool TryReadComponents<TComponent, TValue>(XElement owner, string containerName, string itemName, IEditorEntityResolver resolver,
            Func<XElement, TValue?> readValue, out Dictionary<TComponent, TValue>? result)
            where TComponent : ItemComponent
            where TValue : struct
        {
            result = null;
            XElement? container = owner.Element(containerName);
            if (container == null) { return true; }
            var dict = new Dictionary<TComponent, TValue>();
            foreach (XElement c in container.Elements(itemName))
            {
                if (!EditorRef.TryParse(c.Attribute("ref")?.Value, out EditorRef r) || r.ComponentIndex < 0) { return false; }
                if (r.Resolve(resolver) is not TComponent component || dict.ContainsKey(component)) { return false; }
                if (readValue(c) is not { } value) { return false; }
                dict[component] = value;
            }
            result = dict;
            return true;
        }
    }
}
