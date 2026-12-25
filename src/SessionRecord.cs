using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using HarmonyLib;

namespace BlackBox
{
    /// <summary>
    /// Keeps the recordings of the last few sessions on disk, in SailwindReports/Sessions, so a problem can still be
    /// reported after the game has been closed. Written when the game quits, and when it saves in case it crashes.
    /// </summary>
    internal static class SessionRecord
    {
        internal const string InfoFile = "session.txt";
        private const string Prefix = "session-";
        private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss";
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(2);

        internal sealed class Info
        {
            public string Path;
            public DateTime Start, End;
            public bool Ended;
            /// <summary>The file name of the save that was played, or null.</summary>
            public string Save;
            public readonly Saves.History Saves = new Saves.History();

            public string Label
            {
                get
                {
                    string end = End.Date == Start.Date ? End.ToString("HH:mm") : End.ToString("ddd d MMM, HH:mm");
                    return Start.ToString("ddd d MMM, HH:mm") + " - " + end + (Ended ? "" : " (didn't close normally)");
                }
            }
        }

        internal static readonly DateTime Started = ProcessStart();

        /// <summary>How many sessions before this one to keep; 0 writes none at all.</summary>
        internal static int Kept = 3;

        private static Thread _worker;
        private static DateTime _last = DateTime.MinValue;
        private static string _save;
        private static SaveLoadManager _saving;
        private static int _savingFrame;

        internal static string Folder => Path.Combine(ReportWriter.Folder, "Sessions");

        private static string CurrentPath => Path.Combine(Folder, Prefix + Started.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".zip");

        private const int MarkWithin = 8 * 1024 * 1024; // characters

        /// <summary>Said in the game's own log as we start, to tell later which session a log is of.</summary>
        internal static string Mark => MarkOf(CurrentPath);

        // Named as its record is.
        private static string MarkOf(string path) => "Black Box " + Path.GetFileNameWithoutExtension(path);

        /// <summary>
        /// Whether this is the game's log of that session. Times wouldn't tell: launches without a record come between,
        /// as when nothing was saved in them, or Black Box was taken out.
        /// </summary>
        internal static bool IsLogOf(string log, Info session)
        {
            if (string.IsNullOrEmpty(log) || !File.Exists(log))
                return false;
            try
            {
                string mark = MarkOf(session.Path);
                using (var reader = new StreamReader(Package.Open(log)))
                {
                    int read = 0;
                    for (string line = reader.ReadLine(); line != null && read < MarkWithin; line = reader.ReadLine())
                    {
                        if (line.Contains(mark))
                            return true;
                        read += line.Length + 1;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Warn("Could not read " + Path.GetFileName(log) + ": " + e);
            }
            return false;
        }

        /// <summary>The game is saving. It writes the file right after this, within the frame.</summary>
        internal static void Saving(SaveLoadManager manager)
        {
            _saving = manager;
            _savingFrame = UnityEngine.Time.frameCount;
        }

        /// <summary>Called every frame: takes note of a save once it is written.</summary>
        internal static void Tick()
        {
            if (!(_saving is null) && UnityEngine.Time.frameCount > _savingFrame)
            {
                NoteSave();
                Checkpoint();
            }
        }

        private static void NoteSave()
        {
            var manager = _saving;
            _saving = null;
            try
            {
                // Still busy, a frame later: saving failed, and the file is whatever had been written by then.
                if (!(manager is null) && !(AccessTools.Field(typeof(SaveLoadManager), "busy")?.GetValue(manager) is true))
                {
                    Saves.Made(SaveSlots.GetCurrentSavePath());
                    GameRecorder.Event("saved", Path.GetFileName(SaveSlots.GetCurrentSavePath()));
                }
            }
            catch (Exception e)
            {
                Plugin.Error("Could not note the save: " + e);
            }
        }

        /// <summary>Writes what there is, in the background, at most every couple of minutes.</summary>
        private static void Checkpoint()
        {
            if (Kept <= 0 || DateTime.UtcNow - _last < Interval || _worker != null && _worker.IsAlive)
                return;
            _last = DateTime.UtcNow;
            try
            {
                var package = ReportWriter.GatherSession(Describe(ended: false));
                string path = CurrentPath;
                _worker = new Thread(() => Write(package, path)) { IsBackground = true, Name = "Black Box session" };
                _worker.Start();
            }
            catch (Exception e)
            {
                Plugin.Error("Could not record the session: " + e);
            }
        }

        /// <summary>The game is quitting: write it all now.</summary>
        internal static void Finish()
        {
            NoteSave();
            if (Kept <= 0)
                return;
            try
            {
                if (_worker != null && _worker.IsAlive && !_worker.Join(TimeSpan.FromSeconds(10)))
                    return; // still writing the same file
                Write(ReportWriter.GatherSession(Describe(ended: true)), CurrentPath);
            }
            catch (Exception e)
            {
                Plugin.Error("Could not record the session: " + e);
            }
        }

        private static void Write(Package package, string path)
        {
            try
            {
                package.Write(path);
                foreach (string old in Files().Where(p => !Same(p, path)).Skip(Kept))
                    File.Delete(old);
            }
            catch (Exception e)
            {
                Plugin.Error("Could not record the session: " + e);
            }
        }

        /// <summary>The sessions kept from before this one, newest first.</summary>
        internal static List<Info> Earlier()
        {
            string current = CurrentPath;
            return Files().Where(p => !Same(p, current)).Select(Read).Where(i => i != null).ToList();
        }

        private static List<string> Files() => Directory.Exists(Folder)
            ? Directory.GetFiles(Folder, Prefix + "*.zip").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).ToList()
            : new List<string>();

        private static bool Same(string a, string b) => string.Equals(Path.GetFileName(a), Path.GetFileName(b), StringComparison.OrdinalIgnoreCase);

        private static string Describe(bool ended)
        {
            string save = GameInfo.SavePath;
            if (save != null)
                _save = Path.GetFileName(save);
            return Describe(Started, DateTime.Now, ended, _save, Saves.Current);
        }

        internal static string Describe(DateTime start, DateTime end, bool ended, string save, Saves.History saves = null) =>
            "start: " + start.ToString(TimeFormat, CultureInfo.InvariantCulture) + "\n"
            + "end: " + end.ToString(TimeFormat, CultureInfo.InvariantCulture) + "\n"
            + "ended: " + (ended ? "yes" : "no") + "\n"
            + (save == null ? "" : "save: " + save + "\n")
            + (saves?.Loaded == null ? "" : "loaded: " + saves.Loaded.Line() + "\n")
            + (saves == null ? "" : string.Concat(saves.Made.Select(s => "saved: " + s.Line() + "\n").ToArray()));

        internal static Info Read(string path)
        {
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
                using (var reader = new StreamReader(zip.GetEntry(InfoFile).Open()))
                {
                    var info = new Info { Path = path };
                    for (string line = reader.ReadLine(); line != null; line = reader.ReadLine())
                    {
                        int colon = line.IndexOf(": ", StringComparison.Ordinal);
                        if (colon < 0)
                            continue;
                        string value = line.Substring(colon + 2);
                        switch (line.Substring(0, colon))
                        {
                            case "start": info.Start = Time(value); break;
                            case "end": info.End = Time(value); break;
                            case "ended": info.Ended = value == "yes"; break;
                            case "save": info.Save = Path.GetFileName(value); break;
                            case "loaded": info.Saves.Loaded = Saves.Stamp.Parse(value); break;
                            case "saved": info.Saves.Made.Add(Saves.Stamp.Parse(value)); break;
                        }
                    }
                    return info;
                }
            }
            catch
            {
                return null; // cut short, or not one of ours
            }
        }

        private static DateTime Time(string text) => DateTime.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture);

        private static DateTime ProcessStart()
        {
            try { return System.Diagnostics.Process.GetCurrentProcess().StartTime; }
            catch { return DateTime.Now; }
        }
    }
}
