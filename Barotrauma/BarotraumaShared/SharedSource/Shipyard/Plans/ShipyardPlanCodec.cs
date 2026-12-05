// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Barotrauma.Shipyard
{
    /// <summary>
    /// How a shipyard design travels between client and server (T51): the submarine XML, gzipped. Decoding checks the sizes
    /// (compressed and expanded, against decompression bombs) and the format (well-formed XML, no DTD, a <c>&lt;Submarine&gt;</c> root).
    /// Pure logic, no game state.
    /// </summary>
    public static class ShipyardPlanCodec
    {
        /// <summary>Largest compressed design accepted (a big vanilla submarine is a few hundred kB compressed).</summary>
        public const int MaxCompressedBytes = 4 * 1024 * 1024;

        /// <summary>Largest expanded design accepted.</summary>
        public const int MaxXmlBytes = 32 * 1024 * 1024;

        /// <summary>True if <paramref name="element"/> looks like a submarine design (root element "Submarine").</summary>
        public static bool IsSubmarineElement(XElement? element) =>
            element != null && element.Name.LocalName.Equals("Submarine", StringComparison.OrdinalIgnoreCase);

        public static byte[] Encode(XElement design)
        {
            if (design == null) { throw new ArgumentNullException(nameof(design)); }
            byte[] xml = Encoding.UTF8.GetBytes(design.ToString(SaveOptions.DisableFormatting));
            using var output = new MemoryStream();
            using (var gzip = new GZipStream(output, CompressionLevel.Optimal, leaveOpen: true))
            {
                gzip.Write(xml, 0, xml.Length);
            }
            return output.ToArray();
        }

        /// <summary>Decodes data written by <see cref="Encode"/>. Returns false with a reason when it is too large or not a submarine design.</summary>
        public static bool TryDecode(byte[]? data, out XElement? design, out string error)
        {
            design = null;
            if (data == null || data.Length == 0) { error = "No design was sent."; return false; }
            if (data.Length > MaxCompressedBytes) { error = $"The design is too large ({data.Length} bytes compressed, at most {MaxCompressedBytes})."; return false; }

            byte[] xml;
            try
            {
                using var input = new MemoryStream(data, writable: false);
                using var gzip = new GZipStream(input, CompressionMode.Decompress);
                using var output = new MemoryStream();
                byte[] buffer = new byte[81920];
                int read;
                while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (output.Length + read > MaxXmlBytes) { error = $"The design is too large (more than {MaxXmlBytes} bytes of XML)."; return false; }
                    output.Write(buffer, 0, read);
                }
                xml = output.ToArray();
            }
            catch (InvalidDataException) { error = "The design is not valid compressed data."; return false; }
            catch (IOException) { error = "The design is not valid compressed data."; return false; }

            try
            {
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit,
                    XmlResolver = null,
                    MaxCharactersInDocument = MaxXmlBytes
                };
                using var stream = new MemoryStream(xml, writable: false);
                using var reader = XmlReader.Create(stream, settings);
                var root = XElement.Load(reader);
                if (!IsSubmarineElement(root)) { error = $"The design is not a submarine (root element <{root.Name.LocalName}>)."; return false; }
                design = root;
                error = string.Empty;
                return true;
            }
            catch (XmlException e) { error = $"The design is not valid XML: {e.Message}"; return false; }
        }
    }

    /// <summary>Kind of a shipyard network message (first byte after the SHIPYARD packet header), T51.</summary>
    public enum ShipyardNetOpcode : byte
    {
        /// <summary>Client → server: asks to open the shipyard.</summary>
        RequestOpen = 0,
        /// <summary>Server → client: open granted, followed by "is a saved plan" (bool) and the encoded design.</summary>
        OpenGranted = 1,
        /// <summary>Server → client: open refused, followed by the reason (string).</summary>
        OpenDenied = 2,
        /// <summary>Client → server: the design the editor saved (encoded), to store as the campaign's plan.</summary>
        SavePlan = 3,
        /// <summary>Server → client: result of <see cref="SavePlan"/>, a bool and a message (string).</summary>
        SaveResult = 4,
        /// <summary>Client → server: the client's shipyard session is closed.</summary>
        Closed = 5,
        /// <summary>Server → clients: who is in the shipyard and doing what (<see cref="ShipyardPresence.Encode"/>: count byte, then id/state pairs).</summary>
        Presence = 6,
        /// <summary>Client → server: the editing client's <see cref="ShipyardPresenceState"/> changed (editing / testing a submarine).</summary>
        PresenceState = 7
    }
}
