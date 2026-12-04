// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;
using Microsoft.Xna.Framework;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal readonly HashSet<Submarine> VisibleSubs = new HashSet<Submarine>();

        internal double PrevCullTime;

        internal Rectangle PrevCullArea;
    }
}
