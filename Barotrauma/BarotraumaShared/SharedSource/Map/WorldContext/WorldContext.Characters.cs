#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal List<Character> CharacterList { get; } = new List<Character>();

        internal List<Ragdoll> Ragdolls { get; } = new List<Ragdoll>();

        internal List<AITarget> AITargets { get; set; } = new List<AITarget>();

        internal List<Barotrauma.MapCreatures.Behavior.BallastFloraBehavior> BallastFloraBehaviors { get; } = new List<Barotrauma.MapCreatures.Behavior.BallastFloraBehavior>();

        internal Dictionary<Character, double> FindThievesLastInspectionTimes { get; } = new Dictionary<Character, double>();
    }
}
