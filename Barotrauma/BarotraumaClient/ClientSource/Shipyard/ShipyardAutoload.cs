// MODIFIED: "two worlds" fork. This file is not part of the original Barotrauma source.
#nullable enable
using System;
using System.Collections.Immutable;
using System.Linq;

namespace Barotrauma
{
    /// <summary>
    /// Playtest shortcut, only active with launch arguments (nothing changes without them):
    ///   -shipyardautoload ["save name"]   load this single player save (the newest one if no name) as soon as the game has loaded,
    ///                                     and skip the "press any key" waits of the loading screens;
    ///   -shipyardautorun "cmd;cmd"        run these console commands once, when the round is on screen;
    ///   -shipyardkeepdlc                  keep a DLC rebuilt from source enabled (no "custom code" prompt at startup).
    /// Use with -skipintro to skip the splash videos.
    /// </summary>
    internal static class ShipyardAutoload
    {
        private const string AutoloadArgument = "-shipyardautoload";
        private const string AutorunArgument = "-shipyardautorun";

        public static bool IsEnabled(ImmutableArray<string> args) => args.Contains(AutoloadArgument, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// -shipyardkeepdlc: a DLC rebuilt from source (new hash) stays enabled instead of being disabled with the
        /// "custom code" warning at startup, as in the game's own debug builds. DLC packages only, ownership checks untouched.
        /// </summary>
        public static bool KeepDlcEnabled =>
            GameMain.Instance?.ConsoleArguments.Contains("-shipyardkeepdlc", StringComparer.OrdinalIgnoreCase) ?? false;

        private static string? ValueOf(ImmutableArray<string> args, string argument)
        {
            int index = args.IndexOf(argument, StringComparer.OrdinalIgnoreCase);
            if (index < 0 || index + 1 >= args.Length || args[index + 1].StartsWith('-')) { return null; }
            return args[index + 1];
        }

        /// <summary>Loads the save named by -shipyardautoload. Called once, when the first loading screen is done.</summary>
        public static void LoadSave(ImmutableArray<string> args)
        {
            string? name = ValueOf(args, AutoloadArgument);
            var saveFiles = SaveUtil.GetSaveFiles(SaveUtil.SaveType.Singleplayer);
            var save = string.IsNullOrWhiteSpace(name)
                ? saveFiles.OrderBy(static file => file.SaveTime).LastOrDefault()
                : saveFiles.FirstOrDefault(file =>
                    string.Equals(System.IO.Path.GetFileNameWithoutExtension(file.FilePath), name, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(file.FilePath, name, StringComparison.OrdinalIgnoreCase));
            if (save.FilePath == null)
            {
                DebugConsole.ThrowError($"Shipyard autoload: no single player save \"{name ?? "(newest)"}\" found.");
                return;
            }
            DebugConsole.NewMessage($"Shipyard autoload: loading \"{save.FilePath}\".", Microsoft.Xna.Framework.Color.Lime);
            try
            {
                SaveUtil.LoadGame(CampaignDataPath.CreateRegular(save.FilePath));
            }
            catch (Exception e)
            {
                DebugConsole.ThrowError($"Shipyard autoload: loading \"{save.FilePath}\" failed.", e);
            }
        }

        /// <summary>True when the round is on screen and the -shipyardautorun commands can run.</summary>
        public static bool RoundIsReady() =>
            Screen.Selected == GameMain.GameScreen && GameMain.GameSession is { IsRunning: true } && Character.Controlled != null;

        /// <summary>Runs the commands of -shipyardautorun, separated by ';'.</summary>
        public static void RunCommands(ImmutableArray<string> args)
        {
            string? commands = ValueOf(args, AutorunArgument);
            if (string.IsNullOrWhiteSpace(commands)) { return; }
            foreach (string command in commands.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                DebugConsole.NewMessage($"Shipyard autorun: {command}", Microsoft.Xna.Framework.Color.Lime);
                DebugConsole.ExecuteCommand(command);
            }
        }
    }
}
