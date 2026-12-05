// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Shipyard;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Networking
{
    /// <summary>
    /// The client side of the multiplayer shipyard (T51): asks the server to open the shipyard, receives the design to edit,
    /// sends the saved designs back, and keeps the list of players in the shipyard (for the "In the shipyard" label).
    /// One instance per <see cref="GameClient"/>, created by the first shipyard request or message.
    /// </summary>
    internal sealed class ShipyardClient
    {
        private readonly GameClient client;
        private readonly ShipyardPresence presence = new ShipyardPresence();

        /// <summary>The design the server granted, until the session opens on it (see <see cref="TakeGrantedDesign"/>).</summary>
        private XElement? grantedDesign;
        private bool awaitingOpen;

        public ShipyardClient(GameClient client)
        {
            this.client = client;
        }

        /// <summary>Who is in the shipyard and doing what, as the server last said.</summary>
        public ShipyardPresence Presence => presence;

        public ShipyardPresenceState StateOf(Client? other) => other == null ? ShipyardPresenceState.None : presence.Get(other.SessionId);

        /// <summary>Tells the server whether this client is editing or testing a submarine (shown to the other players).</summary>
        public void SendPresenceState(ShipyardPresenceState state)
        {
            IWriteMessage msg = new WriteOnlyMessage().WithHeader(ClientPacketHeader.SHIPYARD);
            msg.WriteByte((byte)ShipyardNetOpcode.PresenceState);
            msg.WriteByte((byte)state);
            client.ClientPeer?.Send(msg, DeliveryMethod.Reliable);
        }

        public void RequestOpen()
        {
            if (awaitingOpen)
            {
                DebugConsole.NewMessage("Shipyard: still waiting for the server's answer.");
                return;
            }
            awaitingOpen = true;
            IWriteMessage msg = new WriteOnlyMessage().WithHeader(ClientPacketHeader.SHIPYARD);
            msg.WriteByte((byte)ShipyardNetOpcode.RequestOpen);
            client.ClientPeer?.Send(msg, DeliveryMethod.Reliable);
            DebugConsole.NewMessage("Shipyard: asking the server to open the shipyard...");
        }

        /// <summary>Returns the design the server granted and forgets it (the session opens on it once).</summary>
        public XElement? TakeGrantedDesign()
        {
            var design = grantedDesign;
            grantedDesign = null;
            return design;
        }

        public void SendPlan(XElement design)
        {
            byte[] data = ShipyardPlanCodec.Encode(design);
            if (data.Length > ShipyardPlanCodec.MaxCompressedBytes)
            {
                DebugConsole.ThrowError($"Shipyard: the design is too large to send to the server ({data.Length} bytes compressed).");
                return;
            }
            IWriteMessage msg = new WriteOnlyMessage().WithHeader(ClientPacketHeader.SHIPYARD);
            msg.WriteByte((byte)ShipyardNetOpcode.SavePlan);
            msg.WriteInt32(data.Length);
            msg.WriteBytes(data, 0, data.Length);
            client.ClientPeer?.Send(msg, DeliveryMethod.Reliable);
            DebugConsole.NewMessage($"Shipyard: sending the design to the server ({data.Length} bytes).");
        }

        /// <summary>Tells the server the session is closed, and stops showing this player as in the shipyard right away.</summary>
        public void SendClosed()
        {
            awaitingOpen = false;
            grantedDesign = null;
            presence.Set(client.SessionId, ShipyardPresenceState.None);
            IWriteMessage msg = new WriteOnlyMessage().WithHeader(ClientPacketHeader.SHIPYARD);
            msg.WriteByte((byte)ShipyardNetOpcode.Closed);
            client.ClientPeer?.Send(msg, DeliveryMethod.Reliable);
        }

        /// <summary>Forgets the local state without telling the server (the connection is gone).</summary>
        public void Reset()
        {
            awaitingOpen = false;
            grantedDesign = null;
            presence.Clear();
        }

        public void ClientRead(IReadMessage inc)
        {
            var opcode = (ShipyardNetOpcode)inc.ReadByte();
            switch (opcode)
            {
                case ShipyardNetOpcode.OpenGranted:
                {
                    bool isPlan = inc.ReadBoolean();
                    int length = inc.ReadInt32();
                    byte[] data = length < 0 || length * 8 > inc.LengthBits - inc.BitPosition ? System.Array.Empty<byte>() : inc.ReadBytes(length);
                    awaitingOpen = false;
                    if (!ShipyardPlanCodec.TryDecode(data, out XElement? design, out string error))
                    {
                        DebugConsole.ThrowError($"Shipyard: the server's design could not be read ({error}).");
                        SendClosed();
                        return;
                    }
                    grantedDesign = design;
                    DebugConsole.NewMessage($"Shipyard: the server opened the shipyard on {(isPlan ? "the saved plan" : "the current submarine")}.");
                    ShipyardSession.RequestOpenGranted();
                    break;
                }
                case ShipyardNetOpcode.OpenDenied:
                {
                    string reason = inc.ReadString();
                    awaitingOpen = false;
                    DebugConsole.ThrowError($"Shipyard: {reason}");
                    GUI.AddMessage(reason, GUIStyle.Red);
                    break;
                }
                case ShipyardNetOpcode.SaveResult:
                {
                    bool success = inc.ReadBoolean();
                    string message = inc.ReadString();
                    if (success)
                    {
                        DebugConsole.NewMessage($"Shipyard: {message}", Microsoft.Xna.Framework.Color.LightGreen);
                        GUI.AddMessage(message, GUIStyle.Green);
                    }
                    else
                    {
                        DebugConsole.ThrowError($"Shipyard: the server refused the plan ({message}).");
                        GUI.AddMessage(message, GUIStyle.Red);
                    }
                    break;
                }
                case ShipyardNetOpcode.Presence:
                {
                    int count = inc.ReadByte();
                    var data = new byte[1 + count * 2];
                    data[0] = (byte)count;
                    for (int i = 1; i < data.Length; i++) { data[i] = inc.ReadByte(); }
                    try
                    {
                        presence.Decode(data);
                    }
                    catch (System.FormatException e)
                    {
                        DebugConsole.AddWarning($"Shipyard: invalid presence list from the server ({e.Message}).");
                        break;
                    }
                    // the server may still list this client right after it closed its session: the local state wins
                    if (ShipyardSession.Active == null) { presence.Set(client.SessionId, ShipyardPresenceState.None); }
                    break;
                }
                default:
                    DebugConsole.AddWarning($"Shipyard: unexpected message {opcode} from the server.");
                    break;
            }
        }
    }
}
