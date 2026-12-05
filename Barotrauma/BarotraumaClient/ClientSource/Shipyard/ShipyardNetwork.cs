// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Networking;
using Barotrauma.Shipyard;
using System;
using System.Linq;
using System.Xml.Linq;

namespace Barotrauma
{
    /// <summary>
    /// The network client and an in-round editor (T50). While a shipyard session is open on a multiplayer client, the round keeps
    /// running in its own world in the background: the client must read the server's messages and send its updates in that world,
    /// never in the editor's or a submarine test's. Without a session, every member here behaves exactly like the original game.
    /// </summary>
    internal static class ShipyardNetwork
    {
        private const string AllowMultiplayerArgument = "-shipyardallowmp";

        /// <summary>
        /// Debug switch -shipyardallowmp: a multiplayer client opens the shipyard locally on its own copy of the submarine, without
        /// asking the server (no permission check, no plan transfer, no presence). Kept for debugging the network client (T50) on a
        /// server that does not run the T51 code. Without it, a multiplayer client asks the server (T51).
        /// </summary>
        public static bool AllowMultiplayer =>
            GameMain.Instance?.ConsoleArguments.Contains(AllowMultiplayerArgument, StringComparer.OrdinalIgnoreCase) ?? false;

        /// <summary>
        /// True on a multiplayer client that goes through the server for the shipyard (T51): the server grants the shipyard,
        /// sends the design and stores the saved plans. False in single player and with the -shipyardallowmp debug switch.
        /// </summary>
        public static bool UsesServer => GameMain.Client != null && !AllowMultiplayer;

        /// <summary>Asks the server to open the shipyard; it answers with the design to edit, or a reason (T51).</summary>
        public static void RequestOpenFromServer() => GameMain.Client?.GetOrCreateShipyard().RequestOpen();

        /// <summary>The design the server granted, taken once by the session that opens on it; null without one.</summary>
        public static XElement? TakeGrantedDesign() => GameMain.Client?.Shipyard?.TakeGrantedDesign();

        /// <summary>
        /// Sends the design of the open session's editor to the server, to store as the campaign's plan (T51). Does nothing in single
        /// player or with -shipyardallowmp. Returns true when it was sent.
        /// </summary>
        public static bool UploadEditorDesign(string why)
        {
            if (!UsesServer || ShipyardSession.Active is not { } session) { return false; }
            XElement? design = null;
            try
            {
                using (WorldContext.Enter(session.EditorContext))
                {
                    if (Submarine.MainSub != null) { design = new SubmarineInfo(Submarine.MainSub).SubmarineElement; }
                }
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard: could not save the design to send it to the server ({why}).", e);
                return false;
            }
            if (design == null) { DebugConsole.ThrowError($"Shipyard: no design to send to the server ({why})."); return false; }
            DebugConsole.NewMessage($"Shipyard: uploading the plan ({why}).");
            GameMain.Client!.GetOrCreateShipyard().SendPlan(design);
            return true;
        }

        /// <summary>Called by the editor after it saved the submarine during a session: the save also goes to the server (T51).</summary>
        public static void OnEditorSaved()
        {
            if (ShipyardSession.Active == null) { return; }
            UploadEditorDesign("editor save");
        }

        /// <summary>Called when a session closed (or failed to open after the server granted it): the server stops showing this player in the shipyard.</summary>
        public static void OnSessionClosed()
        {
            if (!UsesServer) { return; }
            GameMain.Client?.GetOrCreateShipyard().SendClosed();
        }

        /// <summary>
        /// The client leaves the server or the round (disconnect, kick, read error): closes the session at once, without going back
        /// to the round's game screen; the caller selects a menu right after. Nothing is sent, the connection is going away.
        /// Does nothing without a session.
        /// </summary>
        public static void AbortSession()
        {
            GameMain.Client?.Shipyard?.Reset();
            ShipyardSession.Abort();
        }

        /// <summary>
        /// "In the shipyard" or "Testing a submarine" for the character, in the live round, of a player who is editing or testing (T51);
        /// otherwise null. Only in the round's world: never in the editor world or over the crew of a submarine test.
        /// </summary>
        public static string? PresenceLabel(Character character)
        {
            if (GameMain.Client?.Shipyard is not { } shipyard || shipyard.Presence.Count == 0) { return null; }
            if (ShipyardSession.Active is { } session && WorldContext.Current != session.GameContext) { return null; }
            foreach (Client c in GameMain.Client.ConnectedClients)
            {
                if (c.Character == character) { return ShipyardPresence.Label(shipyard.StateOf(c)); }
            }
            return null;
        }

        /// <summary>Called when a submarine test starts or ends during a session: other players see "Testing a submarine" or "In the shipyard".</summary>
        public static void OnTestStateChanged(bool testing)
        {
            if (!UsesServer || ShipyardSession.Active == null) { return; }
            GameMain.Client?.GetOrCreateShipyard().SendPresenceState(testing ? ShipyardPresenceState.Testing : ShipyardPresenceState.Editing);
        }

        /// <summary>
        /// "A round is running for this client": the game screen is selected (original meaning), or the round is running in the
        /// background of a shipyard session (the editor or a submarine test is displayed). Replaces the checks that used
        /// <c>Screen.Selected == GameMain.GameScreen</c> to mean "I am in the round" rather than "the round is drawn".
        /// </summary>
        public static bool IsInRound => Screen.Selected == GameMain.GameScreen || ShipyardSession.Active != null;

        /// <summary>
        /// The world of the round: the session's round world while a session is open, otherwise the current world (no change).
        /// </summary>
        public static WorldContext RoundWorld => ShipyardSession.Active?.GameContext ?? WorldContext.Current;

        /// <summary>
        /// Enters the round's world for reading messages and writing updates. Without a session this enters the current world,
        /// which changes nothing.
        /// </summary>
        public static WorldContext.Scope EnterRoundWorld() => WorldContext.Enter(RoundWorld);

        /// <summary>
        /// False for an entity event created in another world than the round's while a session is open (an item changed in the
        /// editor or in a submarine test): those entities share IDs with the round's, and the server must never see them.
        /// Always true without a session.
        /// </summary>
        public static bool MayCreateEntityEvent()
        {
            if (ShipyardSession.Active is not { } session) { return true; }
            return WorldContext.Current == session.GameContext;
        }

        /// <summary>
        /// Whether a server message must wait until the session is closed. The start or the end of a round changes screens and
        /// unloads the round's world, which the session still uses: the session is asked to close (between two update steps)
        /// and this message, and every one after it, are kept in order until then. <paramref name="holding"/> is the client's
        /// flag ("messages are being kept"); it is cleared once the session is closed. Always false without a session.
        /// </summary>
        public static bool HoldUntilSessionClosed(ServerPacketHeader header, ref bool holding)
        {
            if (ShipyardSession.Active == null)
            {
                holding = false;
                return false;
            }
            if (!holding && header is ServerPacketHeader.ENDGAME or ServerPacketHeader.STARTGAME)
            {
                holding = true;
                DebugConsole.NewMessage($"Shipyard: the server sent {header}, closing the shipyard before the round changes.");
                UploadEditorDesign("round end"); // T51: the plan being edited is kept on the server, not lost with the session
                ShipyardSession.RequestClose();
            }
            return holding;
        }

        /// <summary>
        /// Whether the client must leave its pending messages alone this frame: they are being held for a session that is
        /// still open (see <see cref="HoldUntilSessionClosed"/>). Clears <paramref name="holding"/> once the session is closed.
        /// </summary>
        public static bool IsHoldingMessages(ref bool holding)
        {
            if (holding && ShipyardSession.Active == null) { holding = false; }
            return holding;
        }
    }
}
