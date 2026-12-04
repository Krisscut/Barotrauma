#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        private static partial WorldContextKind DeriveKindFromGameState()
        {
            if (Screen.Selected is SubEditorScreen) { return WorldContextKind.Editor; }
            if (GameMain.GameSession?.GameMode is TestGameMode) { return WorldContextKind.Test; }
            return WorldContextKind.Game;
        }
    }
}
