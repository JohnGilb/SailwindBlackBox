using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// What the reports say about the game. Each is asked separately and a failure is an answer, because the game may
    /// be in any state, or changed by an update. Replaced in tests, which have no game.
    /// </summary>
    internal static class GameInfo
    {
        internal static string SaveFolderOverride;

        internal static string SaveFolder => SaveFolderOverride ?? GameSaveFolder();

        // Apart, so that tests never reach Unity.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static string GameSaveFolder() => Application.persistentDataPath;

        internal static string PlayerLogOverride;

        internal static string PlayerLog => PlayerLogOverride ?? Try(() => Application.consoleLogPath, null);

        /// <summary>The game's log of its launch before this one, which it renames as it starts.</summary>
        internal static string PreviousPlayerLog
        {
            get
            {
                string player = PlayerLog;
                return string.IsNullOrEmpty(player) ? null : Path.Combine(Path.GetDirectoryName(player), "Player-prev.log");
            }
        }

        internal static string BepInExLog => Try(() => Path.Combine(BepInEx.Paths.BepInExRootPath, "LogOutput.log"), null);

        internal static string Versions => Try(() => Application.version + ", Unity " + Application.unityVersion, "?");

        /// <summary>The save being played, or null in the main menu, where the game's current slot means nothing.</summary>
        internal static string SavePath => Try(() => GameState.playing ? SaveSlots.GetCurrentSavePath() : null, null);

        internal static string GameTime => Try(() => GameState.playing
            ? "day " + GameState.day + ", " + Sun.sun.globalTime.ToString("0.000") + " h, " + Time.realtimeSinceStartup.ToString("0") + " s since start"
            : "in the main menu", "?");

        internal static IEnumerable<string> Plugins => Try(() => BepInEx.Bootstrap.Chainloader.PluginInfos.Values
            .OrderBy(i => i.Metadata.Name, StringComparer.OrdinalIgnoreCase)
            .Select(i => i.Metadata.Name + " " + i.Metadata.Version + " (" + i.Metadata.GUID + ")").ToList(), new List<string>());

        /// <summary>Whether any mod but this one is installed. If that can't be told, one is likely.</summary>
        internal static bool Modded => Try(() => WhereToPost.IsModded(BepInEx.Bootstrap.Chainloader.PluginInfos.Keys), true);

        private static T Try<T>(Func<T> ask, T otherwise)
        {
            try { return ask(); }
            catch (Exception) { return otherwise; }
        }
    }
}
