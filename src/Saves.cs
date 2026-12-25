using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace BlackBox
{
    /// <summary>
    /// Which of the game's saves belong to a session: the one it was loaded from, and those made in it. The game renames
    /// a slot's files each time it saves (slot0.save becomes slot0_backup1.save, up to 5), so a save is known again by
    /// when it was written and its size, not by its name.
    /// </summary>
    internal static class Saves
    {
        internal sealed class Stamp
        {
            public string Name; // when noted
            public DateTime Written; // UTC
            public long Size;

            internal static Stamp Of(string path)
            {
                var file = new FileInfo(path);
                return new Stamp { Name = file.Name, Written = file.LastWriteTimeUtc, Size = file.Length };
            }

            // Whole seconds apart are allowed for: not every disk or copying tool keeps finer times.
            internal bool Is(Stamp other) => Size == other.Size && Math.Abs((Written - other.Written).TotalSeconds) <= 2;

            internal string Line() => Name + "|" + Written.ToString("o", CultureInfo.InvariantCulture) + "|" + Size.ToString(CultureInfo.InvariantCulture);

            internal static Stamp Parse(string line)
            {
                var parts = line.Split('|');
                return new Stamp
                {
                    Name = Path.GetFileName(parts[0]),
                    Written = DateTime.Parse(parts[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    Size = long.Parse(parts[2], CultureInfo.InvariantCulture),
                };
            }

            public override string ToString() => Name + ", written " + Written.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + ", " + (Size + 1023) / 1024 + " KB";
        }

        internal sealed class History
        {
            /// <summary>The save the session was loaded from; null for a new game.</summary>
            public Stamp Loaded;
            /// <summary>A copy of it, gzipped. Null for an earlier session, whose record has it.</summary>
            public byte[] Copy;
            /// <summary>Saves made since, the newest last. Only as many as could still be there.</summary>
            public readonly List<Stamp> Made = new List<Stamp>();
        }

        private const int MostKept = 10; // the game keeps 6 a slot

        internal static History Current = new History();

        /// <summary>The game is about to load a save. A copy is kept, as six saves later the file is gone.</summary>
        internal static void Loading(string path)
        {
            Current = new History();
            if (!File.Exists(path))
                return;
            byte[] save = File.ReadAllBytes(path);
            using (var output = new MemoryStream())
            {
                using (var gzip = new GZipStream(output, CompressionLevel.Fastest))
                    gzip.Write(save, 0, save.Length);
                Current.Copy = output.ToArray();
            }
            Current.Loaded = Stamp.Of(path);
        }

        /// <summary>The game has finished writing a save.</summary>
        internal static void Made(string path)
        {
            if (!File.Exists(path))
                return;
            Current.Made.Add(Stamp.Of(path));
            if (Current.Made.Count > MostKept)
                Current.Made.RemoveAt(0);
        }

        /// <summary>Puts the save this session was loaded from in its record.</summary>
        internal static void AddToSession(Package package)
        {
            if (Current.Loaded != null)
                package.AddGzip(StartName(Current.Loaded), Current.Copy);
        }

        /// <summary>
        /// Puts the saves of a session in a report: the one it was loaded from and the last one made in it. Gives the
        /// lines about them for the summary.
        /// </summary>
        /// <param name="session">The session's saves.</param>
        /// <param name="earlier">Its record is in the report, with the save it was loaded from.</param>
        /// <param name="slot">The path of the main save of the slot it played, or null when no save was played.</param>
        internal static List<string> AddToReport(Package package, History session, bool earlier, string slot)
        {
            var lines = new List<string>();
            if (session.Loaded == null && session.Made.Count == 0 && slot == null)
                return lines;
            if (session.Loaded != null)
            {
                string name = StartName(session.Loaded);
                if (!earlier)
                    package.AddGzip(name, session.Copy);
                lines.Add((earlier ? "session/" : "") + name + ": what the session was loaded from (" + session.Loaded + ")");
            }

            var there = Files(slot);
            KeyValuePair<string, Stamp> sent = default(KeyValuePair<string, Stamp>);
            for (int i = session.Made.Count - 1; i >= 0 && sent.Key == null; i--)
            {
                sent = there.FirstOrDefault(f => f.Value.Is(session.Made[i]));
                if (sent.Key != null)
                    lines.Add("gamesave/" + sent.Value.Name + ": " + (i == session.Made.Count - 1 ? "the last save made in the session" : "the latest of the session's saves still there")
                        + " (" + sent.Value + ")");
            }
            if (sent.Key == null && (session.Made.Count > 0 || session.Loaded == null))
            {
                // None noted, or none left as it was: a restored backup or a syncing tool may have changed the times.
                sent = there.FirstOrDefault();
                string why = session.Made.Count > 0 ? "none of the session's saves was found" : "the session noted no saves";
                lines.Add(sent.Key == null ? why + ", and the slot is empty" : "gamesave/" + sent.Value.Name + ": the slot's save as of now, as " + why + " (" + sent.Value + ")");
            }
            else if (session.Made.Count == 0)
                lines.Add("the game was not saved in the session");
            if (sent.Key != null)
                package.AddCopy("gamesave/" + sent.Value.Name, sent.Key);

            var left = there.Where(f => f.Key != sent.Key && (session.Loaded == null || !f.Value.Is(session.Loaded))).ToList();
            if (left.Count > 0)
                lines.Add("not sent, but still there to ask for:");
            foreach (var file in left)
                lines.Add("  " + file.Value);
            return lines;
        }

        private static string StartName(Stamp save) => "gamesave/start/" + save.Name;

        // The slot's save and its backups, by path, newest first.
        private static List<KeyValuePair<string, Stamp>> Files(string slot)
        {
            var files = new List<KeyValuePair<string, Stamp>>();
            if (slot == null)
                return files;
            string bare = Path.GetFileNameWithoutExtension(slot), folder = Path.GetDirectoryName(slot);
            if (File.Exists(slot))
                files.Add(new KeyValuePair<string, Stamp>(slot, Stamp.Of(slot)));
            if (Directory.Exists(folder))
                foreach (string path in Directory.GetFiles(folder, bare + "_backup*.save").OrderBy(p => p.Length).ThenBy(p => p, StringComparer.OrdinalIgnoreCase))
                    files.Add(new KeyValuePair<string, Stamp>(path, Stamp.Of(path)));
            return files;
        }
    }
}
