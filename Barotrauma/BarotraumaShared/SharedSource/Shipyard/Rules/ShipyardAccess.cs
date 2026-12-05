// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;

namespace Barotrauma.Shipyard
{
    public enum ShipyardAccessState
    {
        /// <summary>The terminal shows no shipyard button.</summary>
        Hidden,
        /// <summary>The button is shown but disabled, with the reason.</summary>
        Locked,
        /// <summary>The shipyard can be opened from this terminal.</summary>
        Available
    }

    public readonly record struct ShipyardAccessResult(ShipyardAccessState State, string Reason)
    {
        public bool IsAvailable => State == ShipyardAccessState.Available;
    }

    /// <summary>
    /// Who may open the shipyard from an outpost terminal (T52). Owner's rule: the outpost must have a Home &amp; Harbor shipyard module
    /// and the campaign must have finished the "shipyard" research. Pure: the game side finds the facts and passes them in.
    /// </summary>
    public static class ShipyardAccess
    {
        /// <summary>The Home &amp; Harbor technology that unlocks shipyard modules (<c>Research/Technologies.xml</c>).</summary>
        public const string ResearchIdentifier = "shipyard";

        public const string MissingResearchReason = "The shipyard needs the \"Shipyard\" research to be finished.";
        public const string ResearchUnknownReason = "The shipyard needs the \"Shipyard\" research (Home & Harbor), which could not be read.";

        /// <summary>
        /// Items that only shipyard modules have: the submarine upgrader and the submarine merchant workstations of Home &amp; Harbor
        /// (in <c>EmptyShipyard_01/02.sub</c> built by players and in the NPC <c>ShipyardModule_01/02.sub</c>).
        /// </summary>
        public static bool IsShipyardModuleItem(string identifier) =>
            identifier.Equals("submarineupgraderworkstation", StringComparison.OrdinalIgnoreCase) ||
            identifier.Equals("submarinemerchantworkstation", StringComparison.OrdinalIgnoreCase);

        /// <param name="offered">The shipyard is offered at all here (single player, or multiplayer with the dev switch).</param>
        /// <param name="hasShipyardModule">The outpost of the terminal has a shipyard module.</param>
        /// <param name="researchFinished">The "shipyard" research is finished; null when it could not be read.</param>
        /// <param name="bypassRequirements">Dev switch: ignore the module and the research.</param>
        public static ShipyardAccessResult Evaluate(bool offered, bool hasShipyardModule, bool? researchFinished, bool bypassRequirements)
        {
            if (!offered) { return new ShipyardAccessResult(ShipyardAccessState.Hidden, string.Empty); }
            if (bypassRequirements) { return new ShipyardAccessResult(ShipyardAccessState.Available, string.Empty); }
            if (!hasShipyardModule) { return new ShipyardAccessResult(ShipyardAccessState.Hidden, string.Empty); }
            return researchFinished switch
            {
                true => new ShipyardAccessResult(ShipyardAccessState.Available, string.Empty),
                false => new ShipyardAccessResult(ShipyardAccessState.Locked, MissingResearchReason),
                null => new ShipyardAccessResult(ShipyardAccessState.Locked, ResearchUnknownReason)
            };
        }
    }
}
