// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System.Xml.Linq;

namespace Barotrauma
{
    // Owned by T61c: replace these stubs with the real deserialization (see EditorCommandSerializer.cs).
    internal static partial class EditorCommandSerializer
    {
        private static partial Command? DeserializeAddOrDelete(XElement element, IEditorEntityResolver resolver) => null;
        private static partial Command? DeserializeInventoryPlace(XElement element, IEditorEntityResolver resolver) => null;
        private static partial Command? DeserializeInventoryMove(XElement element, IEditorEntityResolver resolver) => null;
    }
}
