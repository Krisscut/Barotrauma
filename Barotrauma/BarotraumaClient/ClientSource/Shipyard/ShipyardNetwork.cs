// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Networking;
using System;
using System.Linq;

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
        /// Dev switch -shipyardallowmp: lets <see cref="ShipyardSession.CanOpen"/> accept a multiplayer client, to try T50 before
        /// T51/T52 exist. Local editing only: nothing about the plan is sent to the server.
        /// </summary>
        public static bool AllowMultiplayer =>
            GameMain.Instance?.ConsoleArguments.Contains(AllowMultiplayerArgument, StringComparer.OrdinalIgnoreCase) ?? false;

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
