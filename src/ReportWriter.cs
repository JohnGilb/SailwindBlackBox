using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace BlackBox
{
    /// <summary>
    /// Makes the reports, and the records of sessions, which are the same without the save and settings. Gathering
    /// happens on the main thread, as it asks other mods for things; reading logs and compressing happen on another.
    ///
    /// A report holds:
    ///  - summary.txt: the note, versions, mods, the noisiest logs, and what mods had to say;
    ///  - log.txt: every mod's recent log lines, in order;
    ///  - logs/: Player.log, Player-prev.log and LogOutput.log;
    ///  - config/: the settings of the mods that chose to include theirs, and no others;
    ///  - gamesave/: the current save;
    ///  - game/: what we record of the game itself (<see cref="GameRecorder"/>);
    ///  - mods/GUID/: what each registered mod recorded or added;
    ///  - session/: for a problem in an earlier session, that session's record in place of this one's. It ends at the
    ///    last save if the game crashed, so when that was the launch before this one, logs/Player-prev.log has the rest.
    /// </summary>
    internal static class ReportWriter
    {
        private const int SlowMs = 50;
        private const string PreviousLog = "logs/Player-prev.log";

        private static Thread _worker;
        private static volatile bool _finished;
        private static string _result;
        private static Action<string> _done;

        internal static string Folder => Path.Combine(GameInfo.SaveFolder, "SailwindReports");

        internal static bool Busy => _worker != null;

        /// <summary>
        /// Gathers a report now and writes it in the background; <paramref name="done"/> gets its path, or null when it
        /// failed, on the main thread. False when one is being written already.
        /// </summary>
        internal static bool Begin(string note, SessionRecord.Info earlier, Action<string> done)
        {
            if (Busy)
                return false;
            string path = Path.Combine(Folder, "SailwindReport-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip");
            Package package;
            try
            {
                package = Gather(note, earlier);
            }
            catch (Exception e)
            {
                Plugin.Error("Could not gather a report: " + e);
                done?.Invoke(null);
                return true;
            }
            _done = done;
            _finished = false;
            _worker = new Thread(() =>
            {
                try
                {
                    package.Write(path);
                    _result = path;
                }
                catch (Exception e)
                {
                    Plugin.Error("Could not write a report: " + e);
                    _result = null;
                }
                _finished = true;
            }) { IsBackground = true, Name = "Black Box report" };
            _worker.Start();
            return true;
        }

        /// <summary>Called every frame: tells whoever asked that their report is ready.</summary>
        internal static void Poll()
        {
            if (_worker == null || !_finished)
                return;
            _worker = null;
            var done = _done;
            _done = null;
            done?.Invoke(_result);
        }

        internal static Package Gather(string note, SessionRecord.Info earlier)
        {
            var package = new Package(Scrubber.UserProfile());
            var trouble = new List<string>();
            var mods = Reports.All();
            Recorder.Log.Add("Black Box", 'I', "Mark: report" + (earlier != null ? " on the session of " + earlier.Label : "") + (note == null ? "" : ": " + note));

            foreach (var mod in mods)
            {
                var callback = mod.ReportCallback;
                if (callback != null)
                    Ask<object>(mod, "OnReport", trouble, () => { callback(note); return null; });
            }

            // First, so that they are read before the game can save again and rename them.
            string slot = earlier == null ? GameInfo.SavePath : earlier.Save == null ? null : Path.Combine(GameInfo.SaveFolder, earlier.Save);
            bool wholeLog = false;
            var saves = Saves.AddToReport(package, earlier == null ? Saves.Current : earlier.Saves, earlier != null, slot);
            if (earlier != null)
            {
                package.AddZip("session", earlier.Path);
                wholeLog = SessionRecord.IsLogOf(GameInfo.PreviousPlayerLog, earlier);
                if (wholeLog)
                    package.AddLog(PreviousLog, GameInfo.PreviousPlayerLog);
            }
            else
            {
                AddRecordings(package, mods, trouble, session: false);
                AddGameLogs(package, previous: true);
            }
            AddSettings(package, mods, trouble);
            package.AddText("summary.txt", Summary(note, earlier, wholeLog, mods, trouble, saves));
            return package;
        }

        internal static Package GatherSession(string info)
        {
            var package = new Package(Scrubber.UserProfile());
            var trouble = new List<string>();
            var mods = Reports.All();
            package.AddText(SessionRecord.InfoFile, info);
            Saves.AddToSession(package);
            AddRecordings(package, mods, trouble, session: true);
            AddGameLogs(package, previous: false);
            AddSettings(package, mods, trouble);
            package.AddText("summary.txt", Summary(null, null, false, mods, trouble, null));
            return package;
        }

        private static void AddRecordings(Package package, List<ModReport> mods, List<string> trouble, bool session)
        {
            package.AddLines("log.txt", LogRecorder.Merge(Recorder.Log.Snapshot()));
            Ask<object>(GameRecorder.Files, "blueprints", trouble, () => { BlueprintRecorder.AddTo(package, fresh: !session); return null; });
            foreach (var mod in new[] { GameRecorder.Files }.Concat(mods))
            {
                string folder = (mod == GameRecorder.Files ? "" : "mods/") + mod.Id + "/";
                foreach (var buffer in mod.Buffers)
                    if (buffer.Size > 0)
                        package.AddLines(folder + buffer.Name, buffer.Snapshot());
                foreach (var file in mod.Files)
                {
                    if (session && !file.InSessions)
                        continue;
                    object content = Ask(mod, file.Name, trouble, file.Content);
                    if (content is byte[] bytes)
                        package.AddBytes(folder + file.Name, bytes);
                    else if (content is string text && text.Length > 0)
                        package.AddText(folder + file.Name, text);
                }
            }
        }

        // Only of mods that asked for it.
        private static void AddSettings(Package package, List<ModReport> mods, List<string> trouble)
        {
            foreach (var mod in mods)
            {
                string config = Ask(mod, "settings", trouble, mod.ConfigText);
                if (config != null)
                    package.AddText("config/" + mod.Id + ".cfg", config);
            }
        }

        private static void AddGameLogs(Package package, bool previous)
        {
            package.AddLog("logs/Player.log", GameInfo.PlayerLog);
            if (previous)
                package.AddLog(PreviousLog, GameInfo.PreviousPlayerLog);
            package.AddLog("logs/LogOutput.log", GameInfo.BepInExLog);
        }

        // Runs another mod's code: whatever it throws ends up in the summary, as does the time it took if long.
        private static T Ask<T>(ModReport mod, string what, List<string> trouble, Func<T> ask) where T : class
        {
            var watch = Stopwatch.StartNew();
            try
            {
                return ask();
            }
            catch (Exception e)
            {
                trouble.Add(mod.Id + ", " + what + " failed: " + e);
                return null;
            }
            finally
            {
                if (watch.ElapsedMilliseconds >= SlowMs)
                    trouble.Add(mod.Id + ", " + what + " took " + watch.ElapsedMilliseconds + " ms");
            }
        }

        private static string Summary(string note, SessionRecord.Info earlier, bool wholeLog, List<ModReport> mods, List<string> trouble, List<string> saves)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Sailwind Black Box report");
            sb.AppendLine("written: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " local (as are the times in log.txt)");
            if (note != null)
                sb.AppendLine("note: " + note);
            sb.AppendLine("black box: " + Plugin.Version);
            sb.AppendLine("game: " + GameInfo.Versions + (GameInfo.Modded ? ", modded" : ", no other mods"));
            sb.AppendLine("game time: " + GameInfo.GameTime);
            sb.AppendLine("this session: started " + SessionRecord.Started.ToString("yyyy-MM-dd HH:mm:ss") + " local");
            if (earlier != null)
            {
                sb.AppendLine();
                sb.AppendLine("REPORTED FOR AN EARLIER SESSION: " + earlier.Label);
                sb.AppendLine("  its logs, recordings and mods are in session/" + (earlier.Ended ? "" : ", up to the last time they were written") + ".");
                if (wholeLog)
                    sb.AppendLine("  " + PreviousLog + " is the game's log of it, to the very end.");
                sb.AppendLine("  everything else here is as of now.");
            }

            if (saves != null && saves.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("saves:");
                foreach (string line in saves)
                    sb.AppendLine("  " + line);
            }

            sb.AppendLine();
            sb.AppendLine("plugins:");
            foreach (string plugin in GameInfo.Plugins)
                sb.AppendLine("  " + plugin);

            var sources = Recorder.Log.Snapshot().OrderByDescending(s => s.Written).ToList();
            sb.AppendLine();
            sb.AppendLine("busiest logs (of " + sources.Count + ", holding " + Kb(Recorder.LogBudget.Size) + "):");
            foreach (var s in sources.Take(8))
                sb.AppendLine("  " + s.Name + ": " + s.Written + " lines" + (s.Dropped ? ", the oldest no longer held" : ""));

            sb.AppendLine();
            sb.AppendLine("recording the game: " + GameRecorder.Status);
            sb.AppendLine("mods recording here (holding " + Kb(Recorder.ModBudget.Size) + "):" + (mods.Count == 0 ? " none" : ""));
            foreach (var mod in mods)
            {
                sb.AppendLine("  " + mod.Id + ": settings " + (mod.SharesConfig ? "in config/" : "not included")
                    + string.Concat(mod.Buffers.Select(b => ", " + b.Name + " " + Kb(b.Size) + (b.Ring.Dropped ? " (oldest dropped)" : "")).ToArray()));
                var lines = mod.Summary;
                string text = lines == null ? null : Ask(mod, "summary", trouble, lines);
                if (!string.IsNullOrEmpty(text))
                    foreach (string line in text.TrimEnd().Split('\n'))
                        sb.AppendLine("    " + line.TrimEnd('\r'));
            }

            if (trouble.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("trouble making this report:");
                foreach (string line in trouble)
                    sb.AppendLine("  " + line);
            }
            return sb.ToString();
        }

        private static string Kb(long bytes) => (bytes + 1023) / 1024 + " KB";
    }
}
