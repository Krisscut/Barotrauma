#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        /// <summary>Backing storage of Character.Controlled.</summary>
        internal Character? ControlledCharacter { get; set; }

        /// <summary>Character entity created by the test screen.</summary>
        internal Character? TestScreenDummyCharacter { get; set; }
    }
}
