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
            : Screen.Selected is GameScreen || DefaultWorldRunsInBackground;

        /// <summary>
        /// True when this world is shown in any editor screen (submarine, character, level, particle, sprite, event editors).
        /// Use it instead of <c>Screen.Selected.IsEditor</c> / <c>Screen.Selected is { IsEditor: true }</c>
        /// when the check is about the world (how entities behave), not about the UI being displayed.
        /// For the default context this is exactly <c>Screen.Selected is { IsEditor: true }</c>, except while the default world
        /// is a round running in the background of the in-round editor (then false: the round is not in an editor).
        /// For a context with an explicit kind: true for Editor worlds.
        /// </summary>
        public bool IsInEditorScreen => fixedKind is WorldContextKind kind
            ? kind == WorldContextKind.Editor
            : Screen.Selected is { IsEditor: true } && !DefaultWorldRunsInBackground;

        /// <summary>
        /// True while the default world is a game round that keeps running in the background,
        /// while another screen (e.g. the in-round submarine editor) is displayed in another world.
        /// The default world then stays a game world being played, whatever screen is selected.
        /// </summary>
        public static bool DefaultWorldRunsInBackground { get; internal set; }

        /// <summary>
        /// The world a screen works in: the world it updates, draws, and is selected/deselected in.
        /// Returns <see cref="Current"/> unless another world is attached to that screen (in-round submarine editor).
        /// </summary>
        public static WorldContext ForScreen(Screen? screen) => (screen == null ? null : ResolveScreenContext(screen)) ?? Current;

        private static partial WorldContext? ResolveScreenContext(Screen screen);
    }
}
