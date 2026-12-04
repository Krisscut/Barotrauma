#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.

namespace Barotrauma
{
    public sealed partial class WorldContext
    {
        /// <summary>
        /// True when this world is edited in the submarine editor.
        /// Use it instead of <c>Screen.Selected == GameMain.SubEditorScreen</c> / <c>Screen.Selected is SubEditorScreen</c>
        /// when the check is about the world (how entities behave), not about the UI being displayed.
        /// For the default context this is exactly <c>Screen.Selected is SubEditorScreen</c>.
        /// </summary>
        public bool IsBeingEdited => Kind == WorldContextKind.Editor;

        /// <summary>
        /// True when this world is the one simulated as a game: a round, or a submarine test from the editor.
        /// Use it instead of <c>Screen.Selected == GameMain.GameScreen</c> / <c>Screen.Selected is GameScreen</c>
        /// when the check is about the world (how entities behave), not about the UI being displayed.
        /// For the default context this is exactly <c>Screen.Selected is GameScreen</c>
        /// (which only differs from <c>Screen.Selected == GameMain.GameScreen</c> before the game screen is created, when both are null).
        /// For a context with an explicit kind: true for Game and Test worlds. Wave 4 may refine this (e.g. a game world with no round running).
        /// </summary>
        public bool IsBeingPlayed => fixedKind is WorldContextKind kind
            ? kind != WorldContextKind.Editor
            : Screen.Selected is GameScreen;
    }
}
