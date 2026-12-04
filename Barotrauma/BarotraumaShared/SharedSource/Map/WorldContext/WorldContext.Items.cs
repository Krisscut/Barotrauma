// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal List<Item> Items { get; } = new List<Item>();
        internal HashSet<Item> DangerousItemsSet { get; } = new HashSet<Item>();
        internal List<Item> RepairableItemsList { get; } = new List<Item>();
        internal List<Item> CleanableItemsList { get; } = new List<Item>();
        internal List<Item> PlanterItemsList { get; } = new List<Item>();
        internal HashSet<Item> DeconstructItemsSet { get; } = new HashSet<Item>();
        internal List<Item> SonarVisibleItemsList { get; } = new List<Item>();
        internal List<Item> TurretTargetItemsList { get; } = new List<Item>();
        internal List<Item> ChairItemsList { get; } = new List<Item>();
        internal List<Item> ContainerItemsList { get; } = new List<Item>();
        internal List<Item> ItemsWithPendingConditionUpdates { get; } = new List<Item>();
    }
}
