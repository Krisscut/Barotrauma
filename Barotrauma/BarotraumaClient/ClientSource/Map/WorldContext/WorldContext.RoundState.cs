// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable disable
using System.Collections.Generic;

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        internal readonly HashSet<StatusEffect> ActiveLoopingSounds = new HashSet<StatusEffect>();

        internal Hull HullSoundSource { get; set; }

        internal List<SpeechBubble> SpeechBubbles { get; set; } = [];
    }
}
