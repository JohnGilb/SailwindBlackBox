using System;
using System.Collections.Generic;

namespace BlackBox
{
    /// <summary>
    /// The blueprints of this session, compressed, within a limit that drops the oldest first but always keeps the newest.
    /// A boat that hasn't changed takes the place of her earlier blueprint. Safe from any thread.
    /// </summary>
    internal sealed class BlueprintStore
    {
        internal sealed class Entry
        {
            private BlueprintData _data;
            private byte[] _gzip;

            internal readonly string Boat, Hash;
            internal readonly DateTime First, Last;

            internal Entry(BlueprintData data, Entry earlier)
            {
                _data = data;
                Boat = data.Boat;
                Hash = data.Hash;
                Last = data.Captured.ToLocalTime();
                First = earlier?.First ?? Last;
            }

            internal string FileName => Names.File("blueprints/" + First.ToString("yyyyMMdd-HHmmss") + "-" + Boat + ".json");

            /// <summary>Writes it out if that hasn't been done, or waits for whoever is at it.</summary>
            internal byte[] Gzip()
            {
                lock (this)
                {
                    if (_gzip == null)
                    {
                        _gzip = _data.Gzip();
                        _data = null;
                    }
                    return _gzip;
                }
            }

            internal int Size; // under the store's lock; 0 until written
        }

        private readonly object _lock = new object();
        private readonly List<Entry> _entries = new List<Entry>();
        private long _limit;

        internal long Limit
        {
            get { lock (_lock) return _limit; }
            set { lock (_lock) { _limit = value; Fit(); } }
        }

        internal long Size { get { lock (_lock) return Sum(); } }

        internal List<Entry> Snapshot()
        {
            lock (_lock)
                return new List<Entry>(_entries);
        }

        /// <summary>Holds it from now on. Call <see cref="Finish"/> on another thread next.</summary>
        internal Entry Add(BlueprintData data)
        {
            lock (_lock)
            {
                var same = _entries.Find(e => e.Hash == data.Hash && e.Boat == data.Boat);
                if (same != null)
                    _entries.Remove(same);
                var entry = new Entry(data, same);
                _entries.Add(entry);
                Fit();
                return entry;
            }
        }

        internal void Remove(Entry entry)
        {
            lock (_lock)
                _entries.Remove(entry);
        }

        internal void Finish(Entry entry)
        {
            int size = entry.Gzip().Length;
            lock (_lock)
            {
                entry.Size = size;
                Fit();
            }
        }

        private long Sum()
        {
            long sum = 0;
            foreach (var e in _entries)
                sum += e.Size;
            return sum;
        }

        private void Fit()
        {
            while (_entries.Count > (_limit > 0 ? 1 : 0) && (_limit <= 0 || Sum() > _limit))
                _entries.RemoveAt(0);
        }
    }
}
