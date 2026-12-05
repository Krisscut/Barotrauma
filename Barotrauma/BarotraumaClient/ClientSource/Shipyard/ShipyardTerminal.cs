// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using Barotrauma.Items.Components;
using Barotrauma.Shipyard;
using Microsoft.Xna.Framework;
using System;
using System.Linq;
using System.Reflection;

namespace Barotrauma
{
    /// <summary>
    /// The in-game way into the shipyard (T52): a "Shipyard" button on the outpost terminal (<see cref="OutpostTerminal"/>, the
    /// "switch submarine" terminal of every outpost's docking module). The player stays selected on the terminal while editing,
    /// so the character stands at it in the round (and other players see what it is doing).
    /// <see cref="TryRequestOpen"/> is the one entry point that opens a session, for the terminal and the console command alike.
    /// The terminal requires a Home &amp; Harbor shipyard module in the outpost and the "shipyard" research (<see cref="ShipyardAccess"/>).
    /// </summary>
    internal static class ShipyardTerminal
    {
        private const string ButtonUserData = "two-worlds.shipyardterminal";
        private const string AllowMultiplayerTestArgument = "-shipyardallowmptest";
        private const string AnyOutpostArgument = "-shipyardanyoutpost";
        private const string ResearchManagerTypeName = "HomeAndHarbor.ResearchManager";

        /// <summary>
        /// Whether the shipyard can be offered at all: in single player, and in multiplayer only with the dev switch
        /// -shipyardallowmp (T50). Without it, a multiplayer terminal is exactly the original one.
        /// </summary>
        public static bool IsOffered => GameMain.NetworkMember == null || ShipyardNetwork.AllowMultiplayer;

        /// <summary>
        /// Dev switch -shipyardallowmptest: allows "Test" in the shipyard editor of a multiplayer client (T50 open point 2: shared
        /// code that waits for the server runs in the test world too). Without it, a test is refused in multiplayer.
        /// </summary>
        public static bool AllowMultiplayerTest => HasArgument(AllowMultiplayerTestArgument);

        /// <summary>Dev switch -shipyardanyoutpost: every outpost terminal offers the shipyard, without shipyard module or research.</summary>
        public static bool AnyOutpost => HasArgument(AnyOutpostArgument);

        private static bool HasArgument(string argument) =>
            GameMain.Instance?.ConsoleArguments.Contains(argument, StringComparer.OrdinalIgnoreCase) ?? false;

        /// <summary>What the terminal offers now: hidden, locked (with the reason) or available.</summary>
        public static ShipyardAccessResult GetAccess(Item terminal)
        {
            bool offered = IsOffered;
            bool bypass = AnyOutpost;
            bool hasModule = offered && !bypass && HasShipyardModule(terminal);
            // the research is only read where there is a shipyard module, i.e. where Home & Harbor is running
            bool? research = hasModule ? IsShipyardResearchFinished() : null;
            return ShipyardAccess.Evaluate(offered, hasModule, research, bypass);
        }

        /// <summary>
        /// Asks to open the shipyard on the current submarine (opened between two update steps). <paramref name="terminal"/> is the
        /// terminal used (its access rules apply), null from the console (dev path, no module or research needed).
        /// Returns false with the reason when it cannot be opened now.
        /// T51: this is where the plan stored by the server is requested before the session opens, and where permissions are checked.
        /// </summary>
        public static bool TryRequestOpen(Item? terminal, out string reason)
        {
            if (terminal != null)
            {
                var access = GetAccess(terminal);
                if (!access.IsAvailable)
                {
                    reason = string.IsNullOrEmpty(access.Reason) ? "The shipyard is not available at this outpost." : access.Reason;
                    return false;
                }
            }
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
        /// Adds, updates or removes the "Shipyard" button under the terminal's frame, by the terminal's current access
        /// (called each time the terminal is selected; the frame is created again when the resolution changes).
        /// </summary>
        public static void UpdateButton(GUIComponent? terminalFrame, Item terminal)
        {
            if (terminalFrame == null) { return; }
            var access = GetAccess(terminal);
            var button = terminalFrame.GetChildByUserData(ButtonUserData) as GUIButton;
            if (access.State == ShipyardAccessState.Hidden)
            {
                if (button != null) { terminalFrame.RemoveChild(button); }
                return;
            }

            button ??= new GUIButton(new RectTransform(new Vector2(0.2f, 0.07f), terminalFrame.RectTransform, Anchor.BottomRight, Pivot.TopRight)
            {
                RelativeOffset = new Vector2(0.0f, 0.01f)
            }, "Shipyard", style: "GUIButtonFreeScale")
            {
                UserData = ButtonUserData,
                OnClicked = (btn, userData) =>
                {
                    if (!TryRequestOpen(terminal, out string reason))
                    {
                        new GUIMessageBox("Shipyard", reason);
                    }
                    return true;
                }
            };
            button.Enabled = access.IsAvailable;
            button.ToolTip = access.IsAvailable
                ? "Edit this submarine in the submarine editor. The round keeps running; your character stays at the terminal."
                : access.Reason;
        }

        /// <summary>The terminal's outpost has a shipyard module (one of its workstations, <see cref="ShipyardAccess.IsShipyardModuleItem"/>).</summary>
        private static bool HasShipyardModule(Item terminal)
        {
            var outpost = terminal.Submarine;
            if (outpost == null) { return false; }
            return Item.ItemList.Any(i => i.Submarine == outpost && ShipyardAccess.IsShipyardModuleItem(i.Prefab.Identifier.Value));
        }

        /// <summary>
        /// Reads, without changing anything, whether the campaign finished the "shipyard" research. The research lives in the
        /// Home &amp; Harbor assembly (campaign extra fields, keyed by that assembly), so it is read by reflection through the DLC's own
        /// public API: <c>ResearchManager.TryGetResearchManagerForCampaign</c> and <c>IsFinished(Identifier)</c>.
        /// Null when the DLC is not loaded or the API is not found.
        /// </summary>
        private static bool? IsShipyardResearchFinished()
        {
            if (GameMain.GameSession?.Campaign is not { } campaign) { return null; }
            try
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type? type = assembly.GetType(ResearchManagerTypeName, throwOnError: false);
                    if (type == null) { continue; }
                    MethodInfo? tryGet = type.GetMethod("TryGetResearchManagerForCampaign", BindingFlags.Public | BindingFlags.Static);
                    MethodInfo? isFinished = type.GetMethod("IsFinished", BindingFlags.Public | BindingFlags.Instance, new[] { typeof(Identifier) });
                    if (tryGet == null || isFinished == null) { return null; }
                    object?[] args = { campaign, null };
                    if (tryGet.Invoke(null, args) is not true || args[1] == null) { return null; }
                    return isFinished.Invoke(args[1], new object[] { ShipyardAccess.ResearchIdentifier.ToIdentifier() }) is true;
                }
            }
            catch (Exception e)
            {
                DebugConsole.AddWarning($"Shipyard: could not read the \"{ShipyardAccess.ResearchIdentifier}\" research: {e.Message}");
            }
            return null;
        }
    }
}
