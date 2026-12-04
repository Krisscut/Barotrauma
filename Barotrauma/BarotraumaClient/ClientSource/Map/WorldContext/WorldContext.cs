#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        private static partial WorldContextKind DeriveKindFromGameState()
        {
            // the round keeps running in the default world while the in-round editor is displayed in its own world
            if (DefaultWorldRunsInBackground) { return WorldContextKind.Game; }
            if (Screen.Selected is SubEditorScreen) { return WorldContextKind.Editor; }
            if (GameMain.GameSession?.GameMode is TestGameMode) { return WorldContextKind.Test; }
            return WorldContextKind.Game;
        }

        private static partial WorldContext? ResolveScreenContext(Screen screen) => ShipyardSession.Active?.ContextFor(screen);
    }
}
