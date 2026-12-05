#nullable enable
// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
using Barotrauma.Networking;
using Barotrauma.Shipyard;
using System;
using System.IO;
using System.Xml.Linq;

namespace Barotrauma
{
    /// <summary>
    /// Local recovery of shipyard edits (<see cref="ShipyardDraft"/>): the design being edited is written to
    /// <see cref="FolderName"/> next to the game every <see cref="AutosaveSeconds"/> while it differs from the design the editor
    /// opened on, and when the session closes or is aborted. When the shipyard opens again on the same campaign and submarine,
    /// a draft that differs from the opened design is offered for restoring. Without a session nothing is read or written.
    /// </summary>
    internal static class ShipyardDrafts
    {
        public const string FolderName = "shipyard_drafts";
        public const double AutosaveSeconds = 60.0;

        /// <summary>The draft key of a campaign and submarine: the single player save's name, or the server's name in multiplayer.</summary>
        public static string KeyFor(string submarineName)
        {
            string campaign = GameMain.Client is GameClient client
                ? "mp-" + client.ServerName
                : "sp-" + Path.GetFileNameWithoutExtension(GameMain.GameSession?.DataPath.SavePath ?? "none");
            return ShipyardDraft.MakeKey(campaign, submarineName);
        }

        private static string PathFor(string key) => Path.Combine(FolderName, key + ".draft.gz");

        public static ShipyardDraft? Load(string key)
        {
            string path = PathFor(key);
            if (!File.Exists(path)) { return null; }
            try
            {
                using var stream = File.OpenRead(path);
                return ShipyardDraft.Read(stream);
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard: could not read the draft {path}.", e);
                return null;
            }
        }

        /// <summary>Removes the draft; with <paramref name="keepBackup"/>, renames it to ".discarded" instead (one backup per key).</summary>
        public static void Delete(string key, bool keepBackup)
        {
            string path = PathFor(key);
            if (!File.Exists(path)) { return; }
            try
            {
                if (keepBackup)
                {
                    string backup = path + ".discarded";
                    if (File.Exists(backup)) { File.Delete(backup); }
                    File.Move(path, backup);
                }
                else
                {
                    File.Delete(path);
                }
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard: could not remove the draft {path}.", e);
            }
        }

        /// <summary>
        /// Writes the design of the session's editor if it differs from the design the editor opened on; removes this session's
        /// draft if the edits were all undone. Never throws: a failed draft must not break closing the shipyard.
        /// </summary>
        public static void Save(ShipyardSession session, string reason)
        {
            try
            {
                if (session.InitialEditorDesign is not XElement baseDesign) { return; }
                XElement? design = null;
                using (WorldContext.Enter(session.EditorContext))
                {
                    if (Submarine.MainSub != null) { design = new XElement(new SubmarineInfo(Submarine.MainSub).SubmarineElement); }
                }
                if (design == null) { return; }
                if (!ShipyardDraft.Differs(baseDesign, design))
                {
                    if (session.DraftWritten) { Delete(session.DraftKey, keepBackup: false); session.DraftWritten = false; }
                    return;
                }
                var draft = new ShipyardDraft(session.DraftKey, session.SubmarineName, DateTime.UtcNow, reason, baseDesign, design);
                Directory.CreateDirectory(FolderName);
                string path = PathFor(session.DraftKey);
                string temporary = path + ".tmp";
                using (var stream = File.Create(temporary))
                {
                    draft.Write(stream);
                }
                if (File.Exists(path)) { File.Delete(path); }
                File.Move(temporary, path);
                session.DraftWritten = true;
                if (reason != "autosave") { DebugConsole.NewMessage($"Shipyard: changes kept in {path} ({reason})."); }
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard: could not keep a draft of the changes ({reason}).", e);
            }
        }

        /// <summary>
        /// Right after the editor opened: if the edits of a draft of this campaign and submarine still change the opened design,
        /// asks whether to restore them (Restore: replayed on the opened design, <see cref="ShipyardDraft.Rebase"/>) or set the draft
        /// aside (Discard, kept as ".discarded"). A draft with nothing new is removed silently.
        /// Call in the editor world, so that the message box belongs to it.
        /// </summary>
        public static void OfferRestore(ShipyardSession session)
        {
            if (session.InitialEditorDesign is not XElement opened) { return; }
            if (Load(session.DraftKey) is not ShipyardDraft draft) { return; }
            bool worthOffering, baseChanged;
            XElement rebased;
            int skipped;
            try
            {
                // only the draft's own edits are replayed on the opened design: what the round changed since is kept
                rebased = draft.Rebase(opened, out skipped);
                worthOffering = ShipyardDraft.Differs(opened, rebased);
                baseChanged = draft.BaseChanged(opened);
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError("Shipyard: could not compare the draft with the submarine.", e);
                return;
            }
            if (!worthOffering)
            {
                Delete(session.DraftKey, keepBackup: false);
                return;
            }

            string when = draft.SavedUtc == default ? "an earlier session" : draft.SavedUtc.ToLocalTime().ToString("g");
            string text = $"Shipyard changes to {draft.SubmarineName} that were not committed were found ({when}, {draft.Reason}). Restore them?";
            if (baseChanged) { text += "\nThe submarine changed in the round since: only your edits are replayed on it."; }
            if (skipped > 0) { text += $"\n{skipped} edit(s) can no longer be applied (the part is gone) and are left out."; }
            var box = new GUIMessageBox("Unsaved shipyard changes", text, new LocalizedString[] { "Restore", "Discard" });
            box.Buttons[0].OnClicked = (button, obj) =>
            {
                box.Close();
                if (ShipyardSession.Active == session) { session.RestoreDraft(rebased); }
                return true;
            };
            box.Buttons[1].OnClicked = (button, obj) =>
            {
                box.Close();
                Delete(session.DraftKey, keepBackup: true);
                DebugConsole.NewMessage($"Shipyard: draft set aside as {PathFor(session.DraftKey)}.discarded.");
                return true;
            };
        }
    }
}
