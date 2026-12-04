// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal List<MapEntity> MapEntityList { get; } = new List<MapEntity>();
        internal List<Gap> GapUpdateList { get; } = new List<Gap>();
        internal HashSet<MapEntity> HighlightedEntities { get; } = new HashSet<MapEntity>();
        internal List<Structure> WallList { get; set; } = new List<Structure>();
        internal List<Hull> HullList { get; } = new List<Hull>();
        internal List<EntityGrid> EntityGrids { get; } = new List<EntityGrid>();
        internal List<Gap> GapList { get; set; } = new List<Gap>();
        internal List<WayPoint> WayPointList { get; set; } = new List<WayPoint>();
    }
}
