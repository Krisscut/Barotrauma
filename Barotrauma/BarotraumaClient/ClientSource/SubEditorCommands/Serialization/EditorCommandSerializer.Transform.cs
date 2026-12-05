// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System.Xml.Linq;

namespace Barotrauma
{
    // Owned by T61a: replace these stubs with the real deserialization (see EditorCommandSerializer.cs).
    internal static partial class EditorCommandSerializer
    {
        private static partial Command? DeserializeTransform(XElement element, IEditorEntityResolver resolver) => null;
        private static partial Command? DeserializeTransformTool(XElement element, IEditorEntityResolver resolver) => null;
    }
}
