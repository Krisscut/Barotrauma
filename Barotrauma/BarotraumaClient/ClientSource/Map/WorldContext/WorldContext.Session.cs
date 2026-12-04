#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        /// <summary>
        /// True when this world has a game session of its own (a submarine test started from the in-round editor),
        /// or deliberately none (the in-round editor, like the original editor that runs without a session).
        /// GameMain.GameSession then reads and writes <see cref="GameSessionOverride"/> instead of the process-wide session
        /// (the campaign), whatever its value is, including null.
        /// A separate flag is needed because the GameSession constructor assigns GameMain.GameSession before the override has a value.
        /// </summary>
        internal bool OverridesGameSession { get; set; }

        /// <summary>The game session of this world, only used when <see cref="OverridesGameSession"/> is true.</summary>
        internal GameSession? GameSessionOverride { get; set; }
    }
}
