#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        private static partial WorldContextKind DeriveKindFromGameState() => WorldContextKind.Game;

        private static partial WorldContext? ResolveScreenContext(Screen screen) => null;
    }
}
