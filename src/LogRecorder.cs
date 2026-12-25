using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Logging;

namespace BlackBox
{
    /// <summary>
    /// Keeps the recent log lines of every mod, at every level, each in a ring of its own. BepInEx hands them over
    /// whatever its own LogLevels settings are, so Debug lines that never reach LogOutput.log are here too.
    /// </summary>
    internal sealed class LogRecorder : ILogListener
    {
        // Sources past this many share one ring: a mod making a new source per object must not grow without end.
        private const int MostSources = 250;
        private const string Overflow = "(other sources)";

        internal sealed class Source
        {
            public string Name;
            public IEnumerable<ByteRing.Record> Records;
            public long Written;
            public bool Dropped;
        }

        private readonly MemoryBudget _budget;
        private readonly Dictionary<string, ByteRing> _rings = new Dictionary<string, ByteRing>();
        private long _perSource;

        internal LogRecorder(MemoryBudget budget, long perSourceBytes)
        {
            _budget = budget;
            _perSource = perSourceBytes;
        }

        internal long PerSourceBytes
        {
            set
            {
                lock (_rings)
                {
                    _perSource = value;
                    foreach (var ring in _rings.Values)
                        ring.Capacity = value;
                }
            }
        }

        public void LogEvent(object sender, LogEventArgs e)
        {
            // Whatever goes wrong here must not reach the mod that was only logging a line.
            try
            {
                Add(e.Source?.SourceName ?? "?", Letter(e.Level), e.Data?.ToString() ?? "");
            }
            catch { }
        }

        public void Dispose() { }

        internal void Add(string source, char level, string text) =>
            RingOf(source).Add(level + " " + text, false, DateTime.UtcNow.Ticks);

        private ByteRing RingOf(string source)
        {
            lock (_rings)
            {
                if (_rings.TryGetValue(source, out var ring))
                    return ring;
                if (_rings.Count >= MostSources && source != Overflow)
                    return RingOf(Overflow);
                return _rings[source] = new ByteRing(_perSource, _budget, countRepeats: true);
            }
        }

        private static char Letter(LogLevel level)
        {
            if ((level & LogLevel.Fatal) != 0) return 'F';
            if ((level & LogLevel.Error) != 0) return 'E';
            if ((level & LogLevel.Warning) != 0) return 'W';
            if ((level & LogLevel.Message) != 0) return 'M';
            if ((level & LogLevel.Info) != 0) return 'I';
            return 'D';
        }

        internal List<Source> Snapshot()
        {
            lock (_rings)
                return _rings.Select(r => new Source { Name = r.Key, Records = r.Value.Snapshot(), Written = r.Value.Written, Dropped = r.Value.Dropped }).ToList();
        }

        /// <summary>Every source's lines in the order they were written, as "HH:mm:ss.fff L [Source] text" in local time.</summary>
        internal static IEnumerable<string> Merge(IEnumerable<Source> sources)
        {
            var open = new List<KeyValuePair<string, IEnumerator<ByteRing.Record>>>();
            foreach (var s in sources)
            {
                var records = s.Records.GetEnumerator();
                if (records.MoveNext())
                    open.Add(new KeyValuePair<string, IEnumerator<ByteRing.Record>>(s.Name, records));
            }
            long offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow).Ticks;
            while (open.Count > 0)
            {
                int next = 0;
                for (int i = 1; i < open.Count; i++)
                    if (open[i].Value.Current.Ticks < open[next].Value.Current.Ticks)
                        next = i;
                var record = open[next].Value.Current;
                yield return Format(open[next].Key, record, offset);
                if (!open[next].Value.MoveNext())
                    open.RemoveAt(next);
            }
        }

        private static string Format(string source, ByteRing.Record r, long offset)
        {
            string time = Clock(r.Ticks, offset);
            if (r.Repeats > 0)
                return time + "   [" + source + "] (its last line came " + r.Repeats + " more time" + (r.Repeats == 1 ? "" : "s") + ", the last of them now)";
            return time + " " + r.Text.Substring(0, 1) + " [" + source + "]" + r.Text.Substring(1);
        }

        internal static string Clock(long utcTicks, long offset) =>
            new DateTime(utcTicks + offset).ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    }
}
