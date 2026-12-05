// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Shipyard;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma.Networking
{
    /// <summary>
    /// The server side of the multiplayer shipyard (T51, wave 5: one editor at a time). Grants the shipyard to a client with the
    /// campaign management permission, sends it the campaign's plan (or the current submarine when there is none), stores the
    /// designs it saves in the campaign's <see cref="MultiPlayerCampaign.ShipyardPlan"/>, and tells every client who is in the shipyard.
    /// Does nothing until a client sends a <see cref="ClientPacketHeader.SHIPYARD"/> message. One instance per <see cref="GameServer"/>.
    /// </summary>
    internal sealed class ShipyardServer
    {
        /// <summary>While someone is in the shipyard, the presence list is sent again this often (for clients that joined meanwhile).</summary>
        private const float PresenceResendInterval = 5.0f;

        private readonly GameServer server;

        /// <summary>The client in the shipyard, or null. Wave 5 allows one at a time.</summary>
        private Client? editor;
        /// <summary>What the clients in the shipyard are doing (editing, testing a submarine), sent to every client.</summary>
        private readonly ShipyardPresence presence = new ShipyardPresence();
        private float presenceResendTimer;

        public ShipyardServer(GameServer server)
        {
            this.server = server;
        }

        /// <summary>The client currently in the shipyard, or null.</summary>
        public Client? Editor => editor;

        public void ServerRead(IReadMessage inc, Client? sender)
        {
            var opcode = (ShipyardNetOpcode)inc.ReadByte();
            if (sender == null) { return; }
            switch (opcode)
            {
                case ShipyardNetOpcode.RequestOpen:
                    ReadOpenRequest(sender);
                    break;
                case ShipyardNetOpcode.SavePlan:
                    int length = inc.ReadInt32();
                    if (length < 0 || length > ShipyardPlanCodec.MaxCompressedBytes || length * 8 > inc.LengthBits - inc.BitPosition)
                    {
                        SendSaveResult(sender, false, "The design is too large or incomplete.");
                        return;
                    }
                    ReadSavedPlan(sender, inc.ReadBytes(length));
                    break;
                case ShipyardNetOpcode.PresenceState:
                    var state = (ShipyardPresenceState)inc.ReadByte();
                    if (editor == sender && state is ShipyardPresenceState.Editing or ShipyardPresenceState.Testing && presence.Set(sender.SessionId, state))
                    {
                        SendPresence();
                    }
                    break;
                case ShipyardNetOpcode.Closed:
                    if (editor == sender)
                    {
                        SetEditor(null);
                        DebugConsole.NewMessage($"Shipyard: {sender.Name} left the shipyard.");
                    }
                    break;
                default:
                    DebugConsole.AddWarning($"Shipyard: unexpected message {opcode} from {sender.Name}.");
                    break;
            }
        }

        /// <summary>Called when a client leaves the server: it is no longer in the shipyard.</summary>
        public void OnClientDisconnected(Client client)
        {
            if (editor == client) { SetEditor(null); }
        }

        public void Update(float deltaTime)
        {
            if (editor == null) { return; }
            if (!server.ConnectedClients.Contains(editor))
            {
                SetEditor(null);
                return;
            }
            presenceResendTimer -= deltaTime;
            if (presenceResendTimer <= 0.0f) { SendPresence(); }
        }

        private static bool MayEdit(Client client) => CampaignMode.AllowedToManageCampaign(client, ClientPermissions.ManageCampaign);

        private void ReadOpenRequest(Client sender)
        {
            if (!CanOpen(sender, out string reason) || GameMain.GameSession?.GameMode is not MultiPlayerCampaign campaign)
            {
                IWriteMessage denied = new WriteOnlyMessage().WithHeader(ServerPacketHeader.SHIPYARD);
                denied.WriteByte((byte)ShipyardNetOpcode.OpenDenied);
                denied.WriteString(reason);
                server.ServerPeer.Send(denied, sender.Connection, DeliveryMethod.Reliable);
                return;
            }

            XElement? design = campaign.ShipyardPlan.Design;
            bool isPlan = design != null;
            design ??= CurrentSubmarineDesign();
            if (design == null)
            {
                IWriteMessage denied = new WriteOnlyMessage().WithHeader(ServerPacketHeader.SHIPYARD);
                denied.WriteByte((byte)ShipyardNetOpcode.OpenDenied);
                denied.WriteString("The server has no submarine to edit.");
                server.ServerPeer.Send(denied, sender.Connection, DeliveryMethod.Reliable);
                return;
            }

            byte[] data = ShipyardPlanCodec.Encode(design);
            IWriteMessage msg = new WriteOnlyMessage().WithHeader(ServerPacketHeader.SHIPYARD);
            msg.WriteByte((byte)ShipyardNetOpcode.OpenGranted);
            msg.WriteBoolean(isPlan);
            msg.WriteInt32(data.Length);
            msg.WriteBytes(data, 0, data.Length);
            server.ServerPeer.Send(msg, sender.Connection, DeliveryMethod.Reliable);

            SetEditor(sender);
            DebugConsole.NewMessage($"Shipyard: {sender.Name} entered the shipyard ({(isPlan ? "saved plan" : "current submarine")}, {data.Length} bytes).");
        }

        private bool CanOpen(Client sender, out string reason)
        {
            if (GameMain.GameSession?.GameMode is not MultiPlayerCampaign) { reason = "The shipyard is only available in a multiplayer campaign."; return false; }
            if (!server.GameStarted) { reason = "The shipyard can only be opened during a round."; return false; }
            if (!MayEdit(sender)) { reason = "You need the permission to manage the campaign to use the shipyard."; return false; }
            if (editor != null && editor != sender) { reason = $"{editor.Name} is already in the shipyard."; return false; }
            reason = string.Empty;
            return true;
        }

        /// <summary>The submarine of the round as it is now, or the campaign's saved one.</summary>
        private static XElement? CurrentSubmarineDesign()
        {
            try
            {
                if (Submarine.MainSub != null) { return new SubmarineInfo(Submarine.MainSub).SubmarineElement; }
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError("Shipyard: could not save the current submarine, sending the campaign's saved one.", e);
            }
            return GameMain.GameSession?.SubmarineInfo?.SubmarineElement;
        }

        private void ReadSavedPlan(Client sender, byte[] data)
        {
            if (GameMain.GameSession?.GameMode is not MultiPlayerCampaign campaign)
            {
                SendSaveResult(sender, false, "No multiplayer campaign to store the plan in.");
                return;
            }
            // the editor may still upload after the round ended (it closes the shipyard when the round ends), but nobody else may
            if (!MayEdit(sender) || (editor != null && editor != sender))
            {
                SendSaveResult(sender, false, "You are not allowed to change the shipyard plan.");
                return;
            }
            if (!ShipyardPlanCodec.TryDecode(data, out XElement? design, out string error))
            {
                DebugConsole.AddWarning($"Shipyard: refused the plan sent by {sender.Name}: {error}");
                SendSaveResult(sender, false, error);
                return;
            }
            campaign.ShipyardPlan.SetDesign(design!, sender.Name, DateTime.UtcNow);
            DebugConsole.NewMessage($"Shipyard: {sender.Name} saved the plan \"{design!.GetAttributeString("name", "")}\" ({data.Length} bytes). It is written to disk with the next campaign save.");
            SendSaveResult(sender, true, "The plan was stored on the server.");
        }

        private void SendSaveResult(Client client, bool success, string message)
        {
            IWriteMessage msg = new WriteOnlyMessage().WithHeader(ServerPacketHeader.SHIPYARD);
            msg.WriteByte((byte)ShipyardNetOpcode.SaveResult);
            msg.WriteBoolean(success);
            msg.WriteString(message);
            server.ServerPeer.Send(msg, client.Connection, DeliveryMethod.Reliable);
        }

        private void SetEditor(Client? client)
        {
            if (editor == client) { return; }
            editor = client;
            presence.Clear();
            if (client != null) { presence.Set(client.SessionId, ShipyardPresenceState.Editing); }
            SendPresence();
        }

        /// <summary>Tells every client who is in the shipyard (session ids).</summary>
        private void SendPresence()
        {
            presenceResendTimer = PresenceResendInterval;
            byte[] data = presence.Encode();
            foreach (Client client in server.ConnectedClients.ToList())
            {
                IWriteMessage msg = new WriteOnlyMessage().WithHeader(ServerPacketHeader.SHIPYARD);
                msg.WriteByte((byte)ShipyardNetOpcode.Presence);
                msg.WriteBytes(data, 0, data.Length);
                server.ServerPeer.Send(msg, client.Connection, DeliveryMethod.Reliable);
            }
        }
    }
}
