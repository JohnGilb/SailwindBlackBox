using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;

namespace BlackBox
{
    /// <summary>
    /// One mod's part of the reports. Get it from <see cref="Reports.Register"/>. Safe from any thread. Nothing here
    /// throws at the mod, and callbacks that throw cost only their own file.
    /// </summary>
    public sealed class ModReport
    {
        internal sealed class FileSource
        {
            public string Name;
            public Func<object> Content; // a string or a byte[]
            public bool InSessions;
        }

        private readonly object _lock = new object();
        private readonly Dictionary<string, ReportBuffer> _buffers = new Dictionary<string, ReportBuffer>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, FileSource> _files = new Dictionary<string, FileSource>(StringComparer.OrdinalIgnoreCase);
        private Func<string> _summary;
        private Action<string> _onReport;
        private ConfigFile _config;
        private HashSet<string> _except;

        internal readonly string Id;
        internal readonly MemoryBudget Budget;

        internal ModReport(string id, MemoryBudget budget)
        {
            Id = id;
            Budget = budget;
        }

        /// <summary>
        /// A buffer in memory for this mod to write lines to. The newest are kept, up to its size; they go into every
        /// report and into the record of earlier sessions. The same name gives the same buffer.
        /// </summary>
        /// <param name="fileName">Its name in the zip, such as "activity.txt" or "ship.jsonl".</param>
        /// <param name="maxMegabytes">The most it may hold. This is real memory, used only as it fills. The player's
        /// limits for one mod and for all mods come first.</param>
        /// <param name="timestamps">Put the local time in front of each line, as in log.txt. Leave off for JSON.</param>
        public ReportBuffer Buffer(string fileName, double maxMegabytes = 2, bool timestamps = false)
        {
            string name = Names.File(fileName);
            long bytes = (long)(Math.Max(0, maxMegabytes) * 1024 * 1024);
            lock (_lock)
            {
                if (_buffers.TryGetValue(name, out var buffer))
                    buffer.Ring.Capacity = bytes;
                else
                    _buffers[name] = buffer = new ReportBuffer(name, new ByteRing(bytes, Budget));
                buffer.Timestamps = timestamps;
                return buffer;
            }
        }

        /// <summary>
        /// A text file made when a report is written. The callback runs on the main thread and holds up the game while
        /// it does. The same name replaces the callback; null takes it away, and a null or empty text leaves the file out.
        /// </summary>
        /// <param name="inSessions">Also make it for the record of this session, which is written each time the game
        /// saves (at most every two minutes) and when it quits.</param>
        public void AddFile(string fileName, Func<string> content, bool inSessions = false) =>
            SetFile(fileName, content == null ? null : (Func<object>)(() => content()), inSessions);

        /// <summary>As <see cref="AddFile"/>, for anything but text. It goes in as it is: nothing is taken out of it.</summary>
        public void AddBinaryFile(string fileName, Func<byte[]> content, bool inSessions = false) =>
            SetFile(fileName, content == null ? null : (Func<object>)(() => content()), inSessions);

        private void SetFile(string fileName, Func<object> content, bool inSessions)
        {
            string name = Names.File(fileName);
            lock (_lock)
                if (content == null)
                    _files.Remove(name);
                else
                    _files[name] = new FileSource { Name = name, Content = content, InSessions = inSessions };
        }

        /// <summary>A few lines for summary.txt, the first thing anyone reads. Runs on the main thread. One per mod.</summary>
        public void AddSummary(Func<string> lines)
        {
            lock (_lock)
                _summary = lines;
        }

        /// <summary>
        /// Called on the main thread just before a report is gathered, with the player's note (or null), so a mod can
        /// write a last record to its buffers. One per mod. Not called for the record of a session.
        /// </summary>
        public void OnReport(Action<string> callback)
        {
            lock (_lock)
                _onReport = callback;
        }

        /// <summary>
        /// Puts this mod's own settings in its reports. Settings are never included otherwise. Don't call it for a file
        /// that holds a token, password or address, or name those entries in <paramref name="except"/>. Null takes the
        /// settings out again.
        /// </summary>
        /// <param name="except">Entries to leave out, as "Key" or "Section.Key". Their values are not read.</param>
        public void IncludeConfig(ConfigFile config, params string[] except)
        {
            lock (_lock)
            {
                _config = config;
                _except = new HashSet<string>(except ?? new string[0], StringComparer.OrdinalIgnoreCase);
            }
        }

        /// <summary>A line in log.txt, among every mod's, to say when something happened. It is not logged anywhere else.</summary>
        public void Mark(string text)
        {
            if (text != null)
                Recorder.Log.Add(Id, 'I', "Mark: " + text);
        }

        // ---------- for the reports ----------

        internal bool SharesConfig { get { lock (_lock) return _config != null; } }

        internal List<ReportBuffer> Buffers { get { lock (_lock) return _buffers.Values.ToList(); } }

        internal List<FileSource> Files { get { lock (_lock) return _files.Values.ToList(); } }

        internal Func<string> Summary { get { lock (_lock) return _summary; } }

        internal Action<string> ReportCallback { get { lock (_lock) return _onReport; } }

        internal string ConfigText()
        {
            ConfigFile config;
            HashSet<string> except;
            lock (_lock)
            {
                config = _config;
                except = _except;
            }
            return config == null ? null : ConfigWriter.Text(config, except);
        }
    }
}
