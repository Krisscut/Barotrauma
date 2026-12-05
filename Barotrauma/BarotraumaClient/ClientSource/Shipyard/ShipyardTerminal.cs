// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using System;
using System.Linq;

namespace Barotrauma
{
    /// <summary>
    /// The in-game way into the shipyard (T52): a "Shipyard" button on the outpost terminal (<see cref="OutpostTerminal"/>, the
    /// "switch submarine" terminal of every outpost's docking module). The player stays selected on the terminal while editing,
    /// so the character stands at it in the round (and other players see what it is doing).
    /// <see cref="TryRequestOpen"/> is the one entry point that opens a session, for the terminal and the console command alike.
    /// </summary>
    internal static class ShipyardTerminal
    {
        private const string ButtonUserData = "two-worlds.shipyardterminal";
        private const string AllowMultiplayerTestArgument = "-shipyardallowmptest";

        /// <summary>
        /// Whether the terminal offers the shipyard at all: in single player, and in multiplayer only with the dev switch
        /// -shipyardallowmp (T50). Without the button, the terminal is exactly the original one.
        /// </summary>
        public static bool IsOffered => GameMain.NetworkMember == null || ShipyardNetwork.AllowMultiplayer;

        /// <summary>
        /// Dev switch -shipyardallowmptest: allows "Test" in the shipyard editor of a multiplayer client (T50 open point 2: shared
        /// code that waits for the server runs in the test world too). Without it, a test is refused in multiplayer.
        /// </summary>
        public static bool AllowMultiplayerTest =>
            GameMain.Instance?.ConsoleArguments.Contains(AllowMultiplayerTestArgument, StringComparer.OrdinalIgnoreCase) ?? false;

        /// <summary>
        /// Asks to open the shipyard on the current submarine (opened between two update steps). <paramref name="terminal"/> is the
        /// terminal used, null from the console. Returns false with the reason when it cannot be opened now.
        /// T51: this is where the plan stored by the server is requested before the session opens, and where permissions are checked.
        /// </summary>
        public static bool TryRequestOpen(Item? terminal, out string reason)
        {
            if (!ShipyardSession.CanOpen(out reason)) { return false; }
            ShipyardSession.RequestOpen();
            return true;
        }

        /// <summary>Whether a submarine test may start from the shipyard editor now (refused in multiplayer, see <see cref="AllowMultiplayerTest"/>).</summary>
        public static bool CanTest(out string reason)
        {
            if (GameMain.NetworkMember != null && !AllowMultiplayerTest)
            {
                reason = "Testing the submarine is not available in multiplayer yet: the test world would wait for server updates that never come.";
                return false;
            }
            reason = string.Empty;
            return true;
        }

        /// <summary>
        /// Adds the "Shipyard" button under the terminal's frame, if the shipyard is offered and the frame does not have it yet
        /// (the frame is created again when the resolution changes).
        /// </summary>
        public static void AddButton(GUIComponent? terminalFrame, Item terminal)
        {
            if (terminalFrame == null || !IsOffered) { return; }
            if (terminalFrame.GetChildByUserData(ButtonUserData) != null) { return; }

            new GUIButton(new RectTransform(new Vector2(0.2f, 0.07f), terminalFrame.RectTransform, Anchor.BottomRight, Pivot.TopRight)
            {
                RelativeOffset = new Vector2(0.0f, 0.01f)
            }, "Shipyard", style: "GUIButtonFreeScale")
            {
                UserData = ButtonUserData,
                ToolTip = "Edit this submarine in the submarine editor. The round keeps running; your character stays at the terminal.",
                OnClicked = (button, userData) =>
                {
                    if (!TryRequestOpen(terminal, out string reason))
                    {
                        new GUIMessageBox("Shipyard", reason);
                    }
                    return true;
                }
            };
        }
    }
}
