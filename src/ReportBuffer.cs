using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace BlackBox
{
    /// <summary>A mod's own record in memory. Get it from <see cref="ModReport.Buffer"/>. Write from any thread.</summary>
    public sealed class ReportBuffer
    {
        internal readonly ByteRing Ring;
        internal volatile bool Timestamps;

        internal ReportBuffer(string name, ByteRing ring)
        {
            Name = name;
            Ring = ring;
        }

        /// <summary>Its file's name in the zip.</summary>
        public string Name { get; }

        /// <summary>False when nothing written is kept, so the work of describing something can be skipped.</summary>
        public bool Enabled => Ring.Capacity > 0;

        /// <summary>The memory it holds now, in bytes.</summary>
        public long Size => Ring.Size;

        /// <summary>Adds a line; the oldest go when there is no more room.</summary>
        /// <param name="header">For a line the ones after it can't be read without, such as the names of columns. The
        /// last header is kept when it is old enough to go, and leads the file.</param>
        public void Write(string line, bool header = false)
        {
            if (line == null)
                return;
            if (Timestamps && !header)
                line = DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + line;
            Ring.Add(line, header);
        }

        /// <summary>Forgets everything written so far.</summary>
        public void Clear() => Ring.Clear();

        /// <summary>
        /// The lines it holds now, oldest first, as they will be in the report. A copy, and slow for a full buffer:
        /// for tests and tools rather than every frame.
        /// </summary>
        public List<string> Lines() => Snapshot().ToList();

        internal IEnumerable<string> Snapshot() => Ring.Snapshot().Select(r => r.Text);
    }
}
