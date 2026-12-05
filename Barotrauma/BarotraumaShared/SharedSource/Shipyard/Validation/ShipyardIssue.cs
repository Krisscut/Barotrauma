// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System.Collections.Generic;

namespace Barotrauma.Shipyard
{
    /// <summary>How serious a <see cref="ShipyardIssue"/> is.</summary>
    public enum ShipyardIssueSeverity
    {
        /// <summary>Shown to the crew, does not block applying the design.</summary>
        Warning,
        /// <summary>Blocks applying the design.</summary>
        Error
    }

    /// <summary>
    /// Kind of problem found in a new design. The declaration order is the order of the issues in the validator result.
    /// </summary>
    public enum ShipyardIssueCode
    {
        /// <summary>The design has no hull.</summary>
        NoHull,
        /// <summary>The design has no waypoint with spawn type Human.</summary>
        NoHumanSpawnPoint,
        /// <summary>A docking port of the current design has a different position or size in the new design.</summary>
        DockingPortMoved,
        /// <summary>A docking port of the current design does not exist anymore in the new design.</summary>
        DockingPortRemoved,
        /// <summary>A wire is connected at less than two ends, or a connection points to a wire that does not exist.</summary>
        DanglingWire,
        /// <summary>A gap touches a hull on one side only and has no door: water may flow out of the submarine.</summary>
        PossibleLeak,
        /// <summary>The items consume more power than the generators can produce.</summary>
        PowerDeficit,
        /// <summary>An attribute needed by a check is missing or cannot be parsed, so the entity was skipped by that check.</summary>
        MalformedData,
        // Balance rules (ShipyardRules), see docs/two-worlds/design/balance-rules.md
        /// <summary>A new item is inside a container: contents are made or bought by the crew.</summary>
        ContentAdded,
        /// <summary>A new item can be picked up and is neither attached nor contained: it is made or bought by the crew.</summary>
        LooseItemAdded,
        /// <summary>An entity has an upgrade level higher than in the current design: upgrades are bought from the upgrade store.</summary>
        UpgradeAdded,
        /// <summary>The shipyard cannot build an entity: it has no recipe, no deconstruction output, no material cost (ShipyardBill).</summary>
        Unbuildable,
        /// <summary>A new attached item is a resource (ore, mineral, plant), a catalogue item or an item the crew carries: it is gathered, made or bought by the crew.</summary>
        ResourceAdded,
        /// <summary>A saved property that a crew cannot change in game (e.g. a reactor's max power output) was changed, or differs from the prefab on a new item.</summary>
        LockedPropertyChanged,
        /// <summary>An item has a new or different pending swap: item swaps are bought from the upgrade store.</summary>
        ItemSwapChanged
    }

    /// <summary>One problem found by <see cref="ShipyardValidator"/>.</summary>
    /// <param name="Code">Kind of problem.</param>
    /// <param name="Severity">Error blocks applying the design, warning does not.</param>
    /// <param name="EntityIds">IDs of the entities involved (may be empty, e.g. for a missing hull).</param>
    /// <param name="Detail">Short technical description (not localized; for logs and for the UI to complement).</param>
    public sealed record ShipyardIssue(
        ShipyardIssueCode Code,
        ShipyardIssueSeverity Severity,
        IReadOnlyList<ushort> EntityIds,
        string Detail);
}
