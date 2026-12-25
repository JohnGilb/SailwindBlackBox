using System.Collections.Generic;

namespace BlackBox
{
    /// <summary>
    /// A ceiling on what a group of rings may hold together. When it is passed, the largest ring gives up its oldest
    /// chunk, so a noisy mod pays for its own noise. Budgets nest (one mod within all mods); every ring under the same
    /// outermost budget shares one lock, which writes hold only while copying a line.
    /// </summary>
    internal sealed class MemoryBudget
    {
        private readonly List<ByteRing> _rings = new List<ByteRing>();
        private readonly MemoryBudget _parent;
        private long _limit;

        internal readonly object Lock;

        internal MemoryBudget(long limitBytes, MemoryBudget parent = null)
        {
            _limit = limitBytes;
            _parent = parent;
            Lock = parent != null ? parent.Lock : new object();
        }

        internal long Size { get; private set; }

        internal long Limit
        {
            get { lock (Lock) return _limit; }
            set { lock (Lock) { _limit = value; Fit(); } }
        }

        internal void Join(ByteRing ring)
        {
            lock (Lock)
                for (var b = this; b != null; b = b._parent)
                    b._rings.Add(ring);
        }

        // ---- called by rings, which hold the lock

        internal void Resized(long delta)
        {
            for (var b = this; b != null; b = b._parent)
                b.Size += delta;
        }

        internal void Fit()
        {
            for (var b = this; b != null; b = b._parent)
                while (b.Size > b._limit)
                {
                    ByteRing largest = null;
                    foreach (var ring in b._rings)
                        if (ring.CanDrop && (largest == null || ring.SizeLocked > largest.SizeLocked))
                            largest = ring;
                    if (largest == null)
                        break;
                    largest.DropOldest();
                }
        }
    }
}
