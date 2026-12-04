#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Particles;
using System.Xml.Linq;

namespace Barotrauma
{
    /// <summary>
    /// In-round submarine editing: the round keeps running in its own world (updated every frame, not drawn)
    /// while the submarine editor runs, is drawn and receives input in a world of its own.
    /// Opening and closing are requested, then done at the start of the next update step,
    /// so that a frame never runs partly in one world and partly in the other.
    /// </summary>
    internal sealed class ShipyardSession
    {
        /// <summary>The open session, or null.</summary>
        public static ShipyardSession? Active { get; private set; }

        private static bool openRequested, closeRequested;

        /// <summary>
        /// True while the round's world is being updated in the background of the editor.
        /// The round must not read player input then (T41).
        /// </summary>
        public static bool IsRoundInBackground => Active is { } session && WorldContext.Current == session.GameContext;

        /// <summary>The world of the round, which keeps running in the background.</summary>
        public WorldContext GameContext { get; }

        /// <summary>The world of the editor.</summary>
        public WorldContext EditorContext { get; }

        /// <summary>The design of the submarine when the session was opened (as saved in the round world).</summary>
        public XElement InitialDesign { get; }

        private ShipyardSession(WorldContext gameContext, WorldContext editorContext, XElement initialDesign)
        {
            GameContext = gameContext;
            EditorContext = editorContext;
            InitialDesign = initialDesign;
        }

        /// <summary>
        /// Checks whether the in-round editor can be opened now. Single player only for now.
        /// </summary>
        public static bool CanOpen(out string reason)
        {
            if (Active != null || openRequested) { reason = "The shipyard is already open."; return false; }
            if (GameMain.NetworkMember != null) { reason = "The shipyard is only available in single player for now."; return false; }
            if (GameMain.GameSession == null || Screen.Selected != GameMain.GameScreen) { reason = "The shipyard can only be opened during a round."; return false; }
            if (Submarine.MainSub == null) { reason = "There is no submarine to edit."; return false; }
            if (GameMain.GameSession.GameMode is TestGameMode) { reason = "The shipyard cannot be opened while testing a submarine."; return false; }
            reason = string.Empty;
            return true;
        }

        public static void RequestOpen()
        {
            if (!CanOpen(out string reason))
            {
                DebugConsole.ThrowError(reason);
                return;
            }
            openRequested = true;
        }

        public static void RequestClose()
        {
            if (Active == null) { return; }
            closeRequested = true;
        }

        /// <summary>
        /// Opens or closes the session if requested. Called by the main loop at the start of each update step,
        /// outside of any world scope.
        /// </summary>
        public static void ProcessRequests()
        {
            if (closeRequested)
            {
                closeRequested = false;
                Active?.Close();
            }
            if (openRequested)
            {
                openRequested = false;
                if (CanOpen(out string reason)) { Open(); } else { DebugConsole.ThrowError(reason); }
            }
        }

        /// <summary>
        /// The world a screen works in while the session is open: the editor screen works in the editor world,
        /// the game screen in the round's world.
        /// </summary>
        public WorldContext? ContextFor(Screen screen)
        {
            if (screen == GameMain.SubEditorScreen) { return EditorContext; }
            if (screen == GameMain.GameScreen) { return GameContext; }
            return null;
        }

        /// <summary>Updates the round's world, which keeps running while the editor is displayed.</summary>
        public void UpdateGameWorld(double deltaTime)
        {
            using (WorldContext.Enter(GameContext))
            {
                GameMain.GameScreen.Update(deltaTime);
            }
        }

        private static void Open()
        {
            var gameContext = WorldContext.Current;
            SubmarineInfo design;
            using (WorldContext.Enter(gameContext))
            {
                design = new SubmarineInfo(Submarine.MainSub);
            }

            var session = new ShipyardSession(gameContext, new WorldContext("Shipyard", WorldContextKind.Editor), new XElement(design.SubmarineElement));
            Active = session;
            WorldContext.DefaultWorldRunsInBackground = gameContext == WorldContext.Default;
            DebugConsole.NewMessage($"Shipyard: editing \"{design.Name}\" in world \"{session.EditorContext.Name}\" while the round keeps running.");

            using (WorldContext.Enter(session.EditorContext))
            {
                GameMain.LightManager = new Lights.LightManager(GameMain.Instance.GraphicsDevice);
                GameMain.ParticleManager = new ParticleManager(GameMain.SubEditorScreen.Cam);
                GameMain.SubEditorScreen.Select(enableAutoSave: false, useBackupSubmarineInfo: false);
                GameMain.SubEditorScreen.LoadSub(design);
            }
        }

        private void Close()
        {
            using (WorldContext.Enter(GameContext))
            {
                // deselects the editor in the editor world (see Screen.Select and WorldContext.ForScreen)
                GameMain.GameScreen.Select();
            }

            Active = null;
            WorldContext.DefaultWorldRunsInBackground = false;

            using (WorldContext.Enter(EditorContext))
            {
                GameMain.LightManager?.Dispose();
                GameMain.LightManager = null;
                GameMain.ParticleManager = null;
            }
            EditorContext.Dispose();
            DebugConsole.NewMessage("Shipyard closed, back to the round.");
        }
    }
}
