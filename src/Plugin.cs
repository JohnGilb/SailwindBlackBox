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
        public const string Version = "0.1.1";

        private static BepInEx.Logging.ManualLogSource _log;

        private Setting<KeyboardShortcut> _key;
        private Setting<bool> _pauseButton, _pcDetails, _chose;
        private Setting<int> _perLog, _allLogs, _perMod, _allMods, _sessions, _ship, _sleep, _player, _events, _blueprints;
        private Harmony _harmony;
        private ReportWindow _window;
        private ChoiceWindow _choice;
        private bool _windowFailed;

        private void Awake()
        {
            _log = Logger;
            // First: whatever is logged from here on is recorded.
            BepInEx.Logging.Logger.Listeners.Add(Recorder.Log);

            // Each step apart: one that fails costs only itself.
            // By Unity, as BepInEx can be set to keep its own lines out of the game's log.
            Step("mark the game's log", () => Debug.Log(SessionRecord.Mark));
            // BepInEx would write the file for each setting it reads, and lose the player's value when it can't.
            Config.SaveOnConfigSet = false;
            Step("read the settings", ReadSettings);
            Config.SaveOnConfigSet = true;
            Step("save the settings", Config.Save);
            Step("start recording the game", GameRecorder.Start);
            Step("make the report window", () =>
            {
                _window = gameObject.AddComponent<ReportWindow>();
                Reports.Opener = _window.Show;
            });
            Step("make the choice window", () =>
            {
                _choice = gameObject.AddComponent<ChoiceWindow>();
                _choice.Chosen = Choose;
            });
            Step("change the game", Patch);
        }

        private static void Step(string what, Action step)
        {
            try { step(); }
            catch (Exception e) { Error("Could not " + what + ": " + e); }
        }

        private void ReadSettings()
        {
            _key = new Setting<KeyboardShortcut>(Config, "Report", "ReportKey", new KeyboardShortcut(KeyCode.F12, KeyCode.LeftControl),
                "Opens the report window, to write a problem report: a zip in SailwindReports in the save folder, to post with a bug report.");
            _pauseButton = new Setting<bool>(Config, "Report", "PauseMenuButton", true,
                "Show \"Report Issue\" in the corner while the settings menu is open.");
            _pcDetails = new Setting<bool>(Config, "Report", "IncludePcDetails", false,
                "Include details of your PC in reports and session records: " + string.Join("; ", PcDetails.List) + ". When off, none of "
                + "these are read. The game's own log, which reports include, names your graphics card and its driver either way, and "
                + "session records already on disk keep what they have.");
            _chose = new Setting<bool>(Config, "Report", "PlayerChoseCollectionLevel", false,
                "Whether you have chosen if details of your PC may be included. While false, Black Box asks at the main menu.");
            _sessions = new Setting<int>(Config, "Report", "SessionsKept", 3,
                "How many earlier sessions to keep on disk, so a problem can be reported after the game was closed. 0 keeps none.",
                new AcceptableValueRange<int>(0, 10));
            _perLog = Megabytes("LogMB", 2, 0, 64, "The most memory for one mod's log lines. The oldest go first. 0 records no logs.");
            _allLogs = Megabytes("AllLogsMB", 16, 1, 256, "The most memory for all mods' log lines together. The largest gives way first.");
            _perMod = Megabytes("ModMB", 32, 1, 256, "The most memory for the recordings one mod makes for itself.");
            _allMods = Megabytes("AllModsMB", 64, 1, 512, "The most memory for the recordings all mods make for themselves.");
            _ship = Recording("ShipMB", 5, "Your ship: place, speed, heel, wind, rudder, sails and water aboard, twice a second. About 3 MB an hour under way.");
            _sleep = Recording("SleepMB", 12, "Your ship in every frame and physics step, only while you sleep aboard. About 5 to 10 MB a night.");
            _player = Recording("PlayerMB", 2, "Where you are, food, water and sleep, and the frame rate, every two seconds.");
            _events = Recording("EventsMB", 2, "What happens: boarding, picking things up, mooring, saving, money, weather, stutters.");
            _blueprints = Recording("BlueprintsMB", 8, "How each boat you sail is built: decks, colliders, parts, sails and rigging, not her look. About 0.3 MB a boat.");
            Config.SettingChanged += (s, e) => Apply();
            Apply();
        }

        private void Patch()
        {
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

        private Setting<int> Megabytes(string key, int value, int least, int most, string text) =>
            new Setting<int>(Config, "Memory", key, value, text, new AcceptableValueRange<int>(least, most));

        private Setting<int> Recording(string key, int value, string text) =>
            new Setting<int>(Config, "Recording the game", key, value,
                text + " The most memory for it, the oldest going first; 0 turns it off.", new AcceptableValueRange<int>(0, 100));

        private void Apply()
        {
            GameRecorder.Limit(GameRecorder.Ship, _ship.Value);
            GameRecorder.Limit(GameRecorder.Sleep, _sleep.Value);
            GameRecorder.Limit(GameRecorder.Player, _player.Value);
            GameRecorder.Limit(GameRecorder.Events, _events.Value);
            GameRecorder.BlueprintPart.Store.Limit = _blueprints.Value * Recorder.Megabyte;
            Recorder.Log.PerSourceBytes = _perLog.Value * Recorder.Megabyte;
            Recorder.LogBudget.Limit = _allLogs.Value * Recorder.Megabyte;
            Recorder.PerModBytes = _perMod.Value * Recorder.Megabyte;
            Recorder.ModBudget.Limit = _allMods.Value * Recorder.Megabyte;
            SessionRecord.Kept = _sessions.Value;
            PcDetails.Allowed = _pcDetails.Value;
        }

        // The player's answer to the choice window.
        private void Choose(bool allow)
        {
            // Both in one write of the file. If that fails, the answer still holds for this session.
            Config.SaveOnConfigSet = false;
            _pcDetails.Value = allow;
            _chose.Value = true;
            Config.SaveOnConfigSet = true;
            Apply();
            Step("save the settings", Config.Save);
        }

        private void Update()
        {
            ReportWriter.Poll();
            SessionRecord.Tick();
            GameRecorder.Tick();
            try
            {
                if (_key.Value.IsDown())
                    if (_window)
                        _window.Toggle();
                    else // It could not be made. A report can still be.
                        ReportWriter.Begin(null, null, path => _log.LogMessage("Report: " + (path ?? "failed")));
                if (_window)
                    _window.Tick(_pauseButton.Value);
                if (_choice)
                    _choice.Tick(_chose.Value);
            }
            catch (Exception e)
            {
                if (!_windowFailed)
                    Error("The report window failed: " + e);
                _windowFailed = true;
            }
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
