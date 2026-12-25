using System;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// Records what every mod logs, in memory, and packs it into one zip when the player has a problem to report.
    /// Other mods can record more through <see cref="Reports"/>.
    /// </summary>
    [BepInPlugin(Guid, Name, Version)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.johngilb.blackbox";
        public const string Name = "Black Box";
        public const string Version = "0.1.0";

        private static BepInEx.Logging.ManualLogSource _log;

        private ConfigEntry<KeyboardShortcut> _key;
        private ConfigEntry<bool> _pauseButton;
        private ConfigEntry<int> _perLog, _allLogs, _perMod, _allMods, _sessions, _ship, _sleep, _player, _events;
        private Harmony _harmony;
        private ReportWindow _window;

        private void Awake()
        {
            _log = Logger;
            // First: whatever is logged from here on is recorded.
            BepInEx.Logging.Logger.Listeners.Add(Recorder.Log);

            _key = Config.Bind("Report", "ReportKey", new KeyboardShortcut(KeyCode.F12, KeyCode.LeftControl),
                "Opens the report window, to write a problem report: a zip in SailwindReports in the save folder, to post with a bug report.");
            _pauseButton = Config.Bind("Report", "PauseMenuButton", true,
                "Show \"Report Issue\" in the corner while the settings menu is open.");
            _sessions = Config.Bind("Report", "SessionsKept", 3, new ConfigDescription(
                "How many earlier sessions to keep on disk, so a problem can be reported after the game was closed. 0 keeps none.",
                new AcceptableValueRange<int>(0, 10)));
            _perLog = Megabytes("LogMB", 2, 0, 64, "The most memory for one mod's log lines. The oldest go first. 0 records no logs.");
            _allLogs = Megabytes("AllLogsMB", 16, 1, 256, "The most memory for all mods' log lines together. The largest gives way first.");
            _perMod = Megabytes("ModMB", 32, 1, 256, "The most memory for the recordings one mod makes for itself.");
            _allMods = Megabytes("AllModsMB", 64, 1, 512, "The most memory for the recordings all mods make for themselves.");
            _ship = Recording("ShipMB", 5, "Your ship: place, speed, heel, wind, rudder, sails and water aboard, twice a second. About 3 MB an hour under way.");
            _sleep = Recording("SleepMB", 12, "Your ship in every frame and physics step, only while you sleep aboard. About 5 to 10 MB a night.");
            _player = Recording("PlayerMB", 2, "Where you are, food, water and sleep, and the frame rate, every two seconds.");
            _events = Recording("EventsMB", 2, "What happens: boarding, picking things up, mooring, saving, money, weather, stutters.");
            Config.SettingChanged += (s, e) => Apply();
            Apply();
            GameRecorder.Start();

            _window = gameObject.AddComponent<ReportWindow>();
            Reports.Opener = _window.Show;
            _harmony = new Harmony(Guid);
            foreach (var patch in new[] { typeof(MenuPatch), typeof(EscapePatch), typeof(PointerPatch), typeof(GameKeysPatch),
                typeof(SlotKeysPatch), typeof(ModKeysPatch), typeof(LoadPatch), typeof(SavePatch),
                typeof(PhysicsStepPatch), typeof(OverflowPatch), typeof(RecoveryPatch) })
                try
                {
                    _harmony.CreateClassProcessor(patch).Patch();
                }
                catch (Exception e)
                {
                    // An update of the game may take one of these away; the hotkey and the recording go on.
                    Logger.LogError(patch.Name + " could not be applied: " + e);
                }
        }

        private ConfigEntry<int> Megabytes(string key, int value, int least, int most, string text) =>
            Config.Bind("Memory", key, value, new ConfigDescription(text, new AcceptableValueRange<int>(least, most)));

        private ConfigEntry<int> Recording(string key, int value, string text) =>
            Config.Bind("Recording the game", key, value, new ConfigDescription(text
                + " The most memory for it, the oldest going first; 0 turns it off.", new AcceptableValueRange<int>(0, 100)));

        private void Apply()
        {
            GameRecorder.Limit(GameRecorder.Ship, _ship.Value);
            GameRecorder.Limit(GameRecorder.Sleep, _sleep.Value);
            GameRecorder.Limit(GameRecorder.Player, _player.Value);
            GameRecorder.Limit(GameRecorder.Events, _events.Value);
            Recorder.Log.PerSourceBytes = _perLog.Value * Recorder.Megabyte;
            Recorder.LogBudget.Limit = _allLogs.Value * Recorder.Megabyte;
            Recorder.PerModBytes = _perMod.Value * Recorder.Megabyte;
            Recorder.ModBudget.Limit = _allMods.Value * Recorder.Megabyte;
            SessionRecord.Kept = _sessions.Value;
        }

        private void Update()
        {
            ReportWriter.Poll();
            SessionRecord.Tick();
            GameRecorder.Tick();
            if (_key.Value.IsDown())
                _window.Toggle();
            _window.Tick(_pauseButton.Value);
        }

        private void OnApplicationQuit() => SessionRecord.Finish();

        private void OnDestroy()
        {
            BepInEx.Logging.Logger.Listeners.Remove(Recorder.Log);
            Reports.Opener = null;
            _harmony?.UnpatchSelf();
        }

        internal static void Warn(string text) => _log?.LogWarning(Scrubber.Clean(text, Scrubber.UserProfile()));

        internal static void Error(string text) => _log?.LogError(Scrubber.Clean(text, Scrubber.UserProfile()));
    }
}
