using System;
using System.Collections.Generic;
using System.Text;

namespace BlackBox
{
    /// <summary>
    /// The most recent lines of one log, as UTF-8 in chunks of up to 64 KB; the oldest chunk goes when the ring or its
    /// budget is full. Sizes count the chunks themselves, so they are the memory really used. Safe from any thread.
    /// </summary>
    internal sealed class ByteRing
    {
        internal struct Record
        {
            /// <summary>When it was written, in UTC ticks; 0 when the writer gave none.</summary>
            public long Ticks;
            public string Text;
            public bool Header;
            /// <summary>Above 0: not a line, but how many more times the line before it came.</summary>
            public int Repeats;
        }

        private sealed class Chunk
        {
            public byte[] Data;
            public int Used;
            public int HeaderAt = -1;
        }

        private struct Part
        {
            public byte[] Data;
            public int Used;
        }

        private const int RecordHead = 13; // length, flags, ticks
        private const int SmallestChunk = 4 * 1024;
        private const int LargestChunk = 64 * 1024;
        private const int LongestLine = 256 * 1024;
        private const byte FlagHeader = 1, FlagRepeat = 2;

        private readonly MemoryBudget _budget;
        private readonly bool _countRepeats;
        private readonly Queue<Chunk> _chunks = new Queue<Chunk>();
        private Chunk _last;
        private long _capacity;
        private Record? _droppedHeader;
        private string _lastText;
        private int _repeats;
        private long _repeatTicks;

        /// <param name="countRepeats">Count a line equal to the one before it instead of keeping it again.</param>
        internal ByteRing(long capacityBytes, MemoryBudget budget, bool countRepeats = false)
        {
            _capacity = Math.Max(0, capacityBytes);
            _budget = budget;
            _countRepeats = countRepeats;
            budget.Join(this);
        }

        /// <summary>The most this ring may hold, in bytes. 0 keeps nothing.</summary>
        internal long Capacity
        {
            get { lock (_budget.Lock) return _capacity; }
            set
            {
                lock (_budget.Lock)
                {
                    _capacity = Math.Max(0, value);
                    if (_capacity == 0)
                        ClearLocked();
                    Trim();
                }
            }
        }

        internal long Size { get { lock (_budget.Lock) return SizeLocked; } }

        /// <summary>Lines written since the start, those counted as repeats or since dropped included.</summary>
        internal long Written { get; private set; }

        /// <summary>True once older lines have been dropped to make room.</summary>
        internal bool Dropped { get; private set; }

        internal long SizeLocked { get; private set; }
        internal bool CanDrop => _chunks.Count > 1;

        internal void Add(string text, bool header = false, long ticks = 0)
        {
            if (text == null)
                return;
            if (text.Length > LongestLine)
                text = text.Substring(0, LongestLine) + " [... cut, " + text.Length + " characters]";
            lock (_budget.Lock)
            {
                if (_capacity <= 0)
                    return;
                Written++;
                if (_countRepeats)
                {
                    if (!header && text == _lastText)
                    {
                        _repeats++;
                        _repeatTicks = ticks;
                        return;
                    }
                    if (_repeats > 0)
                        Append(_repeats.ToString(), FlagRepeat, _repeatTicks);
                    _repeats = 0;
                    _lastText = text;
                }
                Append(text, header ? FlagHeader : (byte)0, ticks);
            }
        }

        internal void Clear()
        {
            lock (_budget.Lock)
                ClearLocked();
        }

        /// <summary>
        /// The lines kept right now, oldest first, led by the last header line that was dropped. Only the list of chunks
        /// is copied here; lines are read out of them as they are enumerated, on any thread and as often as needed.
        /// </summary>
        internal IEnumerable<Record> Snapshot()
        {
            var parts = new List<Part>();
            Record? header;
            int repeats;
            long repeatTicks;
            lock (_budget.Lock)
            {
                // Chunks are only ever appended to, so what is before Used stays as it is.
                foreach (var c in _chunks)
                    parts.Add(new Part { Data = c.Data, Used = c.Used });
                header = _droppedHeader;
                repeats = _repeats;
                repeatTicks = _repeatTicks;
            }
            return Read(parts, header, repeats, repeatTicks);
        }

        private static IEnumerable<Record> Read(List<Part> parts, Record? header, int repeats, long repeatTicks)
        {
            bool first = true;
            foreach (var part in parts)
                for (int at = 0; at < part.Used;)
                {
                    var record = Decode(part.Data, ref at);
                    if (first && header.HasValue && !record.Header)
                        yield return header.Value;
                    first = false;
                    yield return record;
                }
            if (repeats > 0)
                yield return new Record { Ticks = repeatTicks, Repeats = repeats, Text = "" };
        }

        private static Record Decode(byte[] data, ref int at)
        {
            int length = BitConverter.ToInt32(data, at);
            byte flags = data[at + 4];
            long ticks = BitConverter.ToInt64(data, at + 5);
            string text = Encoding.UTF8.GetString(data, at + RecordHead, length);
            at += RecordHead + length;
            return (flags & FlagRepeat) != 0
                ? new Record { Ticks = ticks, Repeats = int.Parse(text), Text = "" }
                : new Record { Ticks = ticks, Text = text, Header = (flags & FlagHeader) != 0 };
        }

        // ---------- with the lock held ----------

        private void Append(string text, byte flags, long ticks)
        {
            int length = Encoding.UTF8.GetByteCount(text);
            int needed = RecordHead + length;
            bool grew = _last == null || _last.Data.Length - _last.Used < needed;
            if (grew)
            {
                // Small to begin with: most logs are a few lines, and there may be a hundred of them.
                long size = _last == null ? SmallestChunk : Math.Min(LargestChunk, _last.Data.Length * 2L);
                size = Math.Max(SmallestChunk, Math.Min(size, _capacity / 4));
                _last = new Chunk { Data = new byte[Math.Max(size, needed)] };
                _chunks.Enqueue(_last);
                Resize(_last.Data.Length);
            }

            var c = _last;
            int at = c.Used;
            Put(c.Data, at, length, 4);
            c.Data[at + 4] = flags;
            Put(c.Data, at + 5, ticks, 8);
            Encoding.UTF8.GetBytes(text, 0, text.Length, c.Data, at + RecordHead);
            c.Used = at + needed;
            if ((flags & FlagHeader) != 0)
                c.HeaderAt = at;
            if (grew)
                Trim();
        }

        private static void Put(byte[] data, int at, long value, int bytes)
        {
            for (int i = 0; i < bytes; i++)
                data[at + i] = (byte)(value >> (8 * i));
        }

        // The newest chunk always stays, whatever the limits.
        private void Trim()
        {
            while (SizeLocked > _capacity && CanDrop)
                DropOldest();
            _budget.Fit();
        }

        internal void DropOldest()
        {
            var c = _chunks.Dequeue();
            if (c.HeaderAt >= 0)
            {
                int at = c.HeaderAt;
                _droppedHeader = Decode(c.Data, ref at);
            }
            Dropped = true;
            Resize(-c.Data.Length);
        }

        private void ClearLocked()
        {
            Resize(-SizeLocked);
            _chunks.Clear();
            _last = null;
            _droppedHeader = null;
            _lastText = null;
            _repeats = 0;
        }

        private void Resize(long delta)
        {
            SizeLocked += delta;
            _budget.Resized(delta);
        }
    }
}
