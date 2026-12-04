// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable disable
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal float AchievementUpdateTimer { get; set; }

        internal AchievementManager.RoundData AchievementRoundData { get; set; }

        internal PathFinder AchievementPathFinder { get; set; }

        internal readonly Dictionary<Character, CachedDistance> AchievementCachedDistances = new Dictionary<Character, CachedDistance>();

        internal readonly List<DelayedListElement> DelayList = new List<DelayedListElement>();

        internal readonly List<DurationListElement> DurationList = new List<DurationListElement>();
    }
}
