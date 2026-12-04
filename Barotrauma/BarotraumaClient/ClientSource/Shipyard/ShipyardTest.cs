#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Lights;
using Barotrauma.Particles;
using System.Collections.Generic;

namespace Barotrauma
{
    /// <summary>What a submarine test started from the in-round editor needs (taken in the editor's world, when "Test" is clicked).</summary>
    internal sealed class ShipyardTestRequest
    {
        /// <summary>A snapshot of the edited design. The editor keeps its own copy, which a test never changes.</summary>
        public SubmarineInfo Design { get; }

        /// <summary>For outpost modules: a second snapshot, to generate an entire outpost around it.</summary>
        public SubmarineInfo? OutpostModule { get; }

        /// <summary>Layers of the editor and whether each is shown (enabled in the test).</summary>
        public IReadOnlyList<(Identifier Layer, bool Enabled)> Layers { get; }

        public ShipyardTestRequest(SubmarineInfo design, SubmarineInfo? outpostModule, IReadOnlyList<(Identifier Layer, bool Enabled)> layers)
        {
            Design = design;
            OutpostModule = outpostModule;
            Layers = layers;
        }
    }

    /// <summary>
    /// A submarine test run from the in-round editor, in a third world (kind Test) with its own game session,
    /// light manager, particle manager and camera. The round of the campaign keeps running in the background world,
    /// and the editor's world is left alone. Created and ended by <see cref="ShipyardSession"/>.
    /// </summary>
    internal sealed class ShipyardTest
    {
        /// <summary>The world of the test. It has a game session of its own (see WorldContext.Session.cs).</summary>
        public WorldContext Context { get; }

        /// <summary>The camera of the game screen while the test is displayed.</summary>
        public Camera Camera { get; }

        /// <summary>The camera of the round, which the game screen used before the test. Swapped back in while the round is updated.</summary>
        public Camera RoundCamera { get; }

        public ShipyardTest(Camera roundCamera)
        {
            Context = new WorldContext("Shipyard test", WorldContextKind.Test) { OverridesGameSession = true };
            Camera = new Camera();
            Camera.Translate(new Microsoft.Xna.Framework.Vector2(-10.0f, 50.0f)); // same start as the camera of the game screen
            RoundCamera = roundCamera;
        }

        /// <summary>
        /// Starts the test round in the test world and selects the game screen, which works in that world while the test runs
        /// (<see cref="ShipyardSession.ContextFor"/>). Same steps as the test of the main editor (SubEditorScreen.TestSubmarine).
        /// Returns false when the round could not start.
        /// </summary>
        public bool Begin(ShipyardTestRequest request)
        {
            using (WorldContext.Enter(Context))
            {
                GameMain.LightManager = new LightManager(GameMain.Instance.GraphicsDevice);
                GameMain.ParticleManager = new ParticleManager(Camera);

                // the constructor sets GameMain.GameSession: in the test world, that is the session of the test world, not the campaign
                GameSession gameSession = new GameSession(request.Design, CampaignDataPath.Empty, GameModePreset.TestMode, CampaignSettings.Empty, null);
                if (request.OutpostModule != null)
                {
                    gameSession.ForceOutpostModule = request.OutpostModule;
                }

                // deselects the editor in its own world, see Screen.Select
                GameMain.GameScreen.Select();

                gameSession.StartRound(null, false);
                if (!gameSession.IsRunning || Submarine.MainSub == null) { return false; }

                foreach (var (layer, enabled) in request.Layers)
                {
                    Submarine.MainSub.SetLayerEnabled(layer, enabled);
                }

                if (gameSession.GameMode is TestGameMode testGameMode)
                {
                    // the test is ended between two update steps, see ShipyardSession.ProcessRequests
                    testGameMode.OnRoundEnd = ShipyardSession.RequestEndTest;
                }
            }
            return true;
        }

        /// <summary>Ends the round of the test if it still runs (closing the shipyard during a test, or a test that failed late).</summary>
        public void EndRoundIfRunning()
        {
            using (WorldContext.Enter(Context))
            {
                if (GameMain.GameSession is { IsRunning: true } gameSession)
                {
                    gameSession.EndRound("");
                }
            }
        }

        /// <summary>
        /// Removes the entities of the test world (physics, lights, characters...), but not its session, light manager
        /// and particle manager yet: the game screen is deselected in this world afterwards.
        /// </summary>
        public void UnloadEntities()
        {
            Context.Unload();
        }

        /// <summary>Releases what the test world owns outside of its entity lists. The world is disposed by the caller afterwards.</summary>
        public void ReleaseResources()
        {
            using (WorldContext.Enter(Context))
            {
                GameMain.GameSession = null; // clears the session of the test world only, the campaign's session is not touched
                // each world loads its own sounds, so this does not touch the round's sounds
                RoundSound.RemoveAllRoundSounds();
                GameMain.LightManager?.Dispose();
                GameMain.LightManager = null;
                GameMain.ParticleManager = null;
            }
        }
    }
}
