// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal readonly Submarine[] MainSubs = new Submarine[2];

        internal readonly List<Submarine> LoadedSubmarines = new List<Submarine>();

        internal bool SubmarinesUnloading;

        internal List<MapEntity> VisibleEntities;

        internal Level LoadedLevel;
    }
}
