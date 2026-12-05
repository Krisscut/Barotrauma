#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Particles;
using System;
using System.Collections.Generic;
using System.Linq;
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

        /// <summary>
        /// True while the editor is shown (not a submarine test) and the current world is not the round's: cameras then
        /// leave the sound listener alone, and <see cref="UpdateGameWorld"/> keeps it on the round's controlled character.
        /// </summary>
        public static bool KeepsRoundListener => Active is { } session && session.test == null && WorldContext.Current != session.GameContext;

        /// <summary>
        /// True if a GUI element created in <paramref name="world"/> (a message box, for example) is shown and receives input:
        /// always without a session; with one, only if it belongs to the world of the selected screen. Otherwise a dialog of the
        /// round (an NPC conversation) would be drawn over the editor and take its mouse input.
        /// </summary>
        public static bool IsShownInSelectedWorld(WorldContext? world) =>
            Active == null || world == null || world == WorldContext.ForScreen(Screen.Selected);

        /// <summary>The world of the round, which keeps running in the background.</summary>
        public WorldContext GameContext { get; }

        /// <summary>The world of the editor.</summary>
        public WorldContext EditorContext { get; }

        /// <summary>The design of the submarine when the session was opened (as saved in the round world).</summary>
        public XElement InitialDesign { get; }

        /// <summary>
        /// The items of the editor world right after the design was loaded in it (T75). Entity IDs can change between the round's world
        /// and the editor's (<see cref="IdRemap"/> makes the loaded IDs contiguous, so a gap left by an item removed during the round shifts
        /// the IDs after it), so the editor tells existing items apart by reference.
        /// </summary>
        public IReadOnlyCollection<Item> InitialEditorItems => initialEditorItems;
        private HashSet<Item> initialEditorItems = new HashSet<Item>();

        /// <summary>
        /// The design as the editor saved it right after loading it, with the editor world's entity IDs (T75): what the editor's
        /// balance checks compare against. Null if it could not be saved.
        /// </summary>
        public XElement? InitialEditorDesign { get; private set; }

        /// <summary>
        /// The submarine test that is running, if any. It runs in a third world, in the game screen,
        /// while the round keeps running in the background and the editor's world is left alone.
        /// </summary>
        private ShipyardTest? test;

        private ShipyardTestRequest? pendingTest;
        private bool testEndRequested;
        private bool? pendingQuitToMainMenu;

        /// <summary>The world of the submarine test that is running, or null.</summary>
        public WorldContext? TestContext => test?.Context;

        /// <summary>Name of the submarine being edited, and the key of its local draft (<see cref="ShipyardDrafts"/>).</summary>
        public string SubmarineName { get; }
        public string DraftKey { get; }
        /// <summary>True once this session wrote (or restored) the draft file of <see cref="DraftKey"/>.</summary>
        public bool DraftWritten { get; set; }
        private DateTime nextDraftAutosave = DateTime.Now.AddSeconds(ShipyardDrafts.AutosaveSeconds);

        private ShipyardSession(WorldContext gameContext, WorldContext editorContext, XElement initialDesign, string submarineName)
        {
            GameContext = gameContext;
            EditorContext = editorContext;
            InitialDesign = initialDesign;
            SubmarineName = submarineName;
            DraftKey = ShipyardDrafts.KeyFor(submarineName);
        }

        /// <summary>
        /// Checks whether the in-round editor can be opened now. In multiplayer the server also has its say (T51, see <see cref="RequestOpen"/>).
        /// </summary>
        public static bool CanOpen(out string reason)
        {
            if (Active != null || openRequested) { reason = "The shipyard is already open."; return false; }
            // T51: no "single player only" rule any more; a multiplayer client asks the server, which checks the permissions (RequestOpen)
            if (GameMain.GameSession == null || Screen.Selected != GameMain.GameScreen) { reason = "The shipyard can only be opened during a round."; return false; }
            if (Submarine.MainSub == null) { reason = "There is no submarine to edit."; return false; }
            if (GameMain.GameSession.GameMode is TestGameMode) { reason = "The shipyard cannot be opened while testing a submarine."; return false; }
            reason = string.Empty;
            return true;
        }

        /// <summary>
        /// Asks to open the shipyard. In multiplayer (T51) the request goes to the server, which answers with the design to edit
        /// (<see cref="RequestOpenGranted"/>) or a reason; with the -shipyardallowmp debug switch the client opens it locally.
        /// </summary>
        public static void RequestOpen()
        {
            if (!CanOpen(out string reason))
            {
                DebugConsole.ThrowError(reason);
                return;
            }
            if (ShipyardNetwork.UsesServer)
            {
                ShipyardNetwork.RequestOpenFromServer();
                return;
            }
            openRequested = true;
        }

        /// <summary>The server granted the shipyard (T51): opens it on the design it sent (<see cref="ShipyardNetwork.TakeGrantedDesign"/>).</summary>
        public static void RequestOpenGranted()
        {
            if (!CanOpen(out string reason))
            {
                DebugConsole.ThrowError(reason);
                ShipyardNetwork.TakeGrantedDesign();
                ShipyardNetwork.OnSessionClosed();
                return;
            }
            openRequested = true;
        }

        public static void RequestClose()
        {
            if (Active == null) { return; }
            closeRequested = true;
        }

        /// <summary>Asks to test a submarine in a third world. Done between two update steps. Does nothing while a test is running or requested.</summary>
        public static void RequestTest(ShipyardTestRequest request)
        {
            if (Active == null || Active.test != null || Active.pendingTest != null) { return; }
            // T52: no test in multiplayer without the dev switch (T50 open point 2)
            if (!ShipyardTerminal.CanTest(out string reason)) { new GUIMessageBox("Shipyard", reason); return; }
            Active.pendingTest = request;
        }

        /// <summary>Asks to end the submarine test and go back to the editor. Done between two update steps.</summary>
        public static void RequestEndTest()
        {
            if (Active?.test == null) { return; }
            Active.testEndRequested = true;
        }

        /// <summary>
        /// While a session is open, quitting to the main menu first ends the test and closes the session (between two update steps),
        /// then quits. Returns true when the quit has been deferred, false when no session is open (quit right away).
        /// </summary>
        public static bool RequestQuitToMainMenu(bool save)
        {
            if (Active == null) { return false; }
            Active.pendingQuitToMainMenu = save;
            closeRequested = true;
            return true;
        }

        /// <summary>
        /// The world in which input, sounds, pausing and the pause menu work: the world of the submarine test while one is running,
        /// otherwise the current world (nothing changes without a test).
        /// </summary>
        public static WorldContext.Scope EnterForegroundWorld() => WorldContext.Enter(Active?.test?.Context ?? WorldContext.Current);

        /// <summary>
        /// Opens or closes the session if requested. Called by the main loop at the start of each update step,
        /// outside of any world scope.
        /// </summary>
        public static void ProcessRequests()
        {
            if (Active is { } session)
            {
                // local draft of the changes, in case the round ends, the client leaves or the game crashes
                if (!closeRequested && DateTime.Now >= session.nextDraftAutosave)
                {
                    session.nextDraftAutosave = DateTime.Now.AddSeconds(ShipyardDrafts.AutosaveSeconds);
                    ShipyardDrafts.Save(session, "autosave");
                }
                // a test ends before anything else (when asked, or when the session is closed or the game is quit)
                if (session.test != null && (session.testEndRequested || closeRequested))
                {
                    session.EndTest();
                }
                session.testEndRequested = false;
                if (session.test == null && session.pendingTest != null)
                {
                    var request = session.pendingTest;
                    session.pendingTest = null;
                    if (!closeRequested) { session.StartTest(request); }
                }
            }
            if (closeRequested)
            {
                closeRequested = false;
                bool? quitAfterClose = Active?.pendingQuitToMainMenu;
                Active?.Close();
                if (quitAfterClose.HasValue) { GameMain.QuitToMainMenu(quitAfterClose.Value); }
            }
            if (openRequested)
            {
                openRequested = false;
                if (CanOpen(out string reason))
                {
                    Open();
                }
                else
                {
                    DebugConsole.ThrowError(reason);
                    // T51: a design granted by the server is dropped, and the server told the shipyard is not in use
                    if (ShipyardNetwork.TakeGrantedDesign() != null) { ShipyardNetwork.OnSessionClosed(); }
                }
            }
        }

        /// <summary>
        /// The world a screen works in while the session is open: the editor screen works in the editor world,
        /// the game screen in the round's world.
        /// </summary>
        public WorldContext? ContextFor(Screen screen)
        {
            if (screen == GameMain.SubEditorScreen) { return EditorContext; }
            // while a submarine is tested, the game screen displays the test world, not the round
            if (screen == GameMain.GameScreen) { return test?.Context ?? GameContext; }
            return null;
        }

        /// <summary>Updates the round's world, which keeps running while the editor (or a submarine test) is displayed.</summary>
        public void UpdateGameWorld(double deltaTime)
        {
            using (WorldContext.Enter(GameContext))
            {
                if (test == null)
                {
                    GameMain.GameScreen.Update(deltaTime);
                    // the editor's camera does not move the listener (KeepsRoundListener): voice chat and the round's sounds
                    // are heard from the player's character in the round, as if the editor were not open
                    GameMain.GameScreen.Cam.UpdateListener();
                    return;
                }
                // the game screen shows the test: the round is updated with the camera it had before the test,
                // so that it never moves the camera of the test
                var testCamera = GameMain.GameScreen.SwapCamera(test.RoundCamera);
                try
                {
                    GameMain.GameScreen.Update(deltaTime);
                }
                finally
                {
                    GameMain.GameScreen.SwapCamera(testCamera);
                }
            }
        }

        private void StartTest(ShipyardTestRequest request)
        {
            var roundCamera = GameMain.GameScreen.Cam;
            var newTest = new ShipyardTest(roundCamera);
            GameMain.GameScreen.SwapCamera(newTest.Camera);
            test = newTest; // from now on the game screen works in the test world
            DebugConsole.NewMessage($"Shipyard: testing \"{request.Design.Name}\" in world \"{newTest.Context.Name}\" while the round keeps running.");

            bool started = false;
            try
            {
                started = newTest.Begin(request);
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError("Failed to start the submarine test.", e);
            }
            if (!started)
            {
                DebugConsole.ThrowError("The submarine test could not be started, going back to the editor.");
                EndTest();
            }
            else
            {
                ShipyardNetwork.OnTestStateChanged(testing: true); // T51: other players see "Testing a submarine"
            }
        }

        /// <summary>
        /// Ends the submarine test: back to the editor (with its design as it was), the campaign's round untouched.
        /// <paramref name="backToEditor"/> false (T51, <see cref="Abort"/>): the test's game screen is deselected and no screen is selected.
        /// </summary>
        private void EndTest(bool backToEditor = true)
        {
            var endedTest = test;
            if (endedTest == null) { return; }

            try { endedTest.EndRoundIfRunning(); }
            catch (Exception e) { DebugConsole.ThrowError("Error while ending the submarine test round.", e); }

            try { endedTest.UnloadEntities(); }
            catch (Exception e) { DebugConsole.ThrowError("Error while unloading the submarine test world.", e); }

            try
            {
                // the game screen is deselected in the test world (still set, see ContextFor), the editor is selected in its own world.
                // Its design is not reloaded: the test never touched it.
                if (backToEditor)
                {
                    using (WorldContext.Enter(EditorContext))
                    {
                        GameMain.SubEditorScreen.Select(enableAutoSave: false, useBackupSubmarineInfo: false);
                    }
                }
                else if (Screen.Selected == GameMain.GameScreen)
                {
                    using (WorldContext.Enter(endedTest.Context))
                    {
                        GameMain.GameScreen.Deselect();
                    }
                    Screen.SelectNull();
                }
            }
            catch (Exception e) { DebugConsole.ThrowError("Error while going back to the editor.", e); }

            try { endedTest.ReleaseResources(); }
            catch (Exception e) { DebugConsole.ThrowError("Error while releasing the submarine test world.", e); }

            test = null;
            testEndRequested = false;
            if (backToEditor) { ShipyardNetwork.OnTestStateChanged(testing: false); } // T51: other players see "In the shipyard" again
            GameMain.GameScreen.SwapCamera(endedTest.RoundCamera);
            endedTest.Context.Dispose();

            // ending the test round cleared the effects of all afflictions (GameSession.EndRound), which the round of the campaign still needs
            using (WorldContext.Enter(GameContext))
            {
                AfflictionPrefab.LoadAllEffectsAndTreatmentSuitabilities();
            }
            DebugConsole.NewMessage("Submarine test ended, back to the editor.");
        }

        private static void Open()
        {
            var gameContext = WorldContext.Current;
            SubmarineInfo design;
            using (WorldContext.Enter(gameContext))
            {
                design = new SubmarineInfo(Submarine.MainSub);
            }
            var initialDesign = new XElement(design.SubmarineElement);
            // T51: in multiplayer the editor opens on the design the server sent (the campaign's plan, or its submarine)
            if (ShipyardNetwork.TakeGrantedDesign() is XElement granted)
            {
                design = new SubmarineInfo(design.FilePath, element: new XElement(granted));
            }

            // the editor world has no game session, as in the original editor: otherwise the editor's copy of the submarine
            // (same ID as the round's) registers on the campaign's UpgradeManager and collides with the round's submarine
            var editorContext = new WorldContext("Shipyard", WorldContextKind.Editor) { OverridesGameSession = true };
            var session = new ShipyardSession(gameContext, editorContext, initialDesign, design.Name);
            Active = session;
            WorldContext.DefaultWorldRunsInBackground = gameContext == WorldContext.Default;
            DebugConsole.NewMessage($"Shipyard: editing \"{design.Name}\" in world \"{session.EditorContext.Name}\" while the round keeps running.");

            using (WorldContext.Enter(session.EditorContext))
            {
                GameMain.LightManager = new Lights.LightManager(GameMain.Instance.GraphicsDevice);
                GameMain.ParticleManager = new ParticleManager(GameMain.SubEditorScreen.Cam);
                GameMain.SubEditorScreen.Select(enableAutoSave: false, useBackupSubmarineInfo: false);
                GameMain.SubEditorScreen.LoadSub(design);
                session.CaptureInitialEditorState();
                ShipyardDrafts.OfferRestore(session);
            }
        }

        /// <summary>
        /// Replaces the design in the editor with a restored draft (<see cref="ShipyardDrafts.OfferRestore"/>). The design the session
        /// opened on stays the reference (<see cref="InitialEditorDesign"/>, costs and rules). The draft was saved in another session,
        /// so its IDs differ: the items of the restored design matched to an item of that design (<see cref="Shipyard.ShipyardEntityMatch"/>,
        /// same identifier) count as existing ones.
        /// </summary>
        public void RestoreDraft(XElement draftDesign)
        {
            using (WorldContext.Enter(EditorContext))
            {
                string? filePath = Submarine.MainSub?.Info?.FilePath;
                GameMain.SubEditorScreen.LoadSub(new SubmarineInfo(filePath ?? string.Empty, element: new XElement(draftDesign)));
                initialEditorItems = new HashSet<Item>();
                if (InitialEditorDesign != null && Submarine.MainSub != null)
                {
                    try
                    {
                        var restored = new SubmarineInfo(Submarine.MainSub).SubmarineElement;
                        var match = Shipyard.ShipyardEntityMatch.Compute(InitialEditorDesign, restored);
                        var opened = InitialEditorDesign.Elements("Item")
                            .Where(e => ushort.TryParse(e.Attribute("ID")?.Value, out _))
                            .ToDictionary(e => ushort.Parse(e.Attribute("ID")!.Value), e => (e.Attribute("identifier")?.Value ?? string.Empty).ToLowerInvariant());
                        initialEditorItems = new HashSet<Item>(Item.ItemList.Where(item =>
                            match.TryGetOldId(item.ID, out ushort oldId) && opened.TryGetValue(oldId, out string? identifier) &&
                            identifier == item.Prefab.Identifier.Value.ToLowerInvariant()));
                    }
                    catch (Exception e)
                    {
                        DebugConsole.ThrowError("Shipyard: could not match the restored design with the opened one.", e);
                    }
                }
            }
            DraftWritten = true;
            DebugConsole.NewMessage($"Shipyard: restored the draft of \"{SubmarineName}\".");
        }

        /// <summary>Called in the editor world right after the design was loaded (T75, see <see cref="InitialEditorItems"/>).</summary>
        private void CaptureInitialEditorState()
        {
            initialEditorItems = new HashSet<Item>(Item.ItemList);
            try
            {
                InitialEditorDesign = Submarine.MainSub == null ? null : new XElement(new SubmarineInfo(Submarine.MainSub).SubmarineElement);
            }
            catch (Exception e)
            {
                InitialEditorDesign = null;
                DebugConsole.ThrowError("Shipyard: could not save the design as loaded in the editor.", e);
            }
        }

        private void Close()
        {
            ShipyardDrafts.Save(this, "editor closed");
            EndTest();

            using (WorldContext.Enter(GameContext))
            {
                // deselects the editor in the editor world (see Screen.Select and WorldContext.ForScreen)
                GameMain.GameScreen.Select();
            }

            ReleaseWorlds();
            DebugConsole.NewMessage("Shipyard closed, back to the round.");
            ShipyardNetwork.OnSessionClosed(); // T51: the server stops showing this player in the shipyard
        }

        /// <summary>
        /// Closes the session at once, without going back to the round's game screen (T51): the client leaves the server or the
        /// round (disconnect, kick, read error) and selects a menu itself right after. The test, if any, is ended; the editor is
        /// deselected in its own world and no screen is left selected. Pending requests are dropped. Does nothing without a session.
        /// </summary>
        public static void Abort()
        {
            openRequested = false;
            closeRequested = false;
            if (Active is not { } session) { return; }
            session.pendingTest = null;
            session.pendingQuitToMainMenu = null;
            ShipyardDrafts.Save(session, "left the round");
            session.EndTest(backToEditor: false);
            if (Screen.Selected == GameMain.SubEditorScreen)
            {
                try
                {
                    using (WorldContext.Enter(session.EditorContext))
                    {
                        GameMain.SubEditorScreen.Deselect();
                    }
                }
                catch (Exception e) { DebugConsole.ThrowError("Error while leaving the editor.", e); }
                Screen.SelectNull();
            }
            session.ReleaseWorlds();
            DebugConsole.NewMessage("Shipyard closed: the client left the round.");
        }

        /// <summary>Forgets the session and disposes the editor world (the end of <see cref="Close"/> and <see cref="Abort"/>).</summary>
        private void ReleaseWorlds()
        {
            Active = null;
            WorldContext.DefaultWorldRunsInBackground = false;

            // the editor world's entities are unloaded first, while its light manager still exists:
            // removing an item removes its light sources from GameMain.LightManager (LightSource.Remove), which must not be null then
            Lights.LightManager? editorLightManager;
            using (WorldContext.Enter(EditorContext))
            {
                editorLightManager = GameMain.LightManager;
            }
            EditorContext.Dispose(); // the context is never entered again, its light and particle managers go with it
            editorLightManager?.Dispose();
        }
    }
}
