#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;
using Barotrauma.Lights;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal List<ConvexHullList> ConvexHullLists = new List<ConvexHullList>();

        internal Entity? LightViewTarget { get; set; }

        internal readonly List<RoundSound> RoundSounds = new List<RoundSound>();
        internal readonly Dictionary<string, RoundSound> RoundSoundByPath = new Dictionary<string, RoundSound>();
    }
}
