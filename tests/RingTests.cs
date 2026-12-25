using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace BlackBox.Tests
{
    public class RingTests
    {
        private static MemoryBudget Plenty() => new MemoryBudget(1L << 40);

        private static string[] Lines(ByteRing ring) => ring.Snapshot().Select(r => r.Text).ToArray();

        [Test]
        public void KeepsLinesInOrderWithAccentsAndEmptyOnes()
        {
            var ring = new ByteRing(100000, Plenty());
            foreach (var line in new[] { "one", "", "Señorita ⚓ 船", "two\nlines" }) ring.Add(line);
            ring.Add(null);
            Assert.AreEqual(new[] { "one", "", "Señorita ⚓ 船", "two\nlines" }, Lines(ring));
        }

        [Test]
        public void KeepsTheNewestWithinItsCapacityOfRealMemory()
        {
            var ring = new ByteRing(256 * 1024, Plenty());
            for (int i = 0; i < 50000; i++) ring.Add("line number " + i);
            var lines = Lines(ring);
            Assert.LessOrEqual(ring.Size, 256 * 1024);
            Assert.Greater(ring.Size, 128 * 1024, "uses what it is given");
            Assert.AreEqual("line number 49999", lines.Last());
            Assert.AreEqual(lines.Length, 50000 - int.Parse(lines[0].Split(' ')[2]), "no gaps");
            Assert.IsTrue(ring.Dropped);
            Assert.AreEqual(50000, ring.Written);
        }

        [Test]
        public void ALogOfAFewLinesTakesLittle()
        {
            var ring = new ByteRing(2 << 20, Plenty());
            ring.Add("hello");
            Assert.AreEqual(4096, ring.Size);
        }

        [Test]
        public void TheLastDroppedHeaderLeads()
        {
            var ring = new ByteRing(16 * 1024, Plenty());
            ring.Add("header 1", header: true);
            for (int i = 0; i < 2000; i++) ring.Add("a" + i);
            ring.Add("header 2", header: true);
            Assert.AreEqual("header 1", Lines(ring)[0]);
            for (int i = 0; i < 5000; i++) ring.Add("b" + i);
            Assert.AreEqual("header 2", Lines(ring)[0]);
            Assert.AreEqual(1, Lines(ring).Count(l => l.StartsWith("header")));
        }

        [Test]
        public void AVeryLongLineIsCutAndOneOverTheCapacityIsStillKept()
        {
            var ring = new ByteRing(8 * 1024, Plenty());
            ring.Add("before");
            ring.Add(new string('x', 1000000));
            StringAssert.Contains("cut, 1000000 characters", Lines(ring).Single());
            ring.Add("after");
            Assert.AreEqual("after", Lines(ring).Last());
        }

        [Test]
        public void NoCapacityKeepsNothing()
        {
            var ring = new ByteRing(0, Plenty());
            ring.Add("x");
            Assert.IsEmpty(Lines(ring));
            ring.Capacity = 100000;
            ring.Add("y");
            ring.Capacity = 0;
            Assert.AreEqual(0, ring.Size);
        }

        [Test]
        public void RepeatsAreCountedNotKept()
        {
            var ring = new ByteRing(100000, Plenty(), countRepeats: true);
            for (int i = 0; i < 1000; i++) ring.Add("again", ticks: i);
            var pending = ring.Snapshot().ToList();
            Assert.AreEqual(2, pending.Count);
            Assert.AreEqual(999, pending[1].Repeats, "even while it is still going on");
            Assert.AreEqual(999, pending[1].Ticks, "when the last of them came");
            ring.Add("other");
            ring.Add("again");
            CollectionAssert.AreEqual(new[] { 0, 999, 0, 0 }, ring.Snapshot().Select(r => r.Repeats));
        }

        [Test]
        public void ASnapshotStaysAsItWas()
        {
            var ring = new ByteRing(16 * 1024, Plenty());
            ring.Add("first");
            var snapshot = ring.Snapshot();
            for (int i = 0; i < 10000; i++) ring.Add("later " + i);
            Assert.AreEqual(new[] { "first" }, snapshot.Select(r => r.Text).ToArray());
            Assert.AreEqual(1, snapshot.Count(), "and can be read again");
        }

        [Test]
        public void TheLargestRingGivesWayWhenAllAreFull()
        {
            var budget = new MemoryBudget(512 * 1024);
            var quiet = new ByteRing(1 << 20, budget);
            var noisy = new ByteRing(1 << 20, budget);
            for (int i = 0; i < 500; i++) quiet.Add("worth keeping " + i);
            for (int i = 0; i < 100000; i++) noisy.Add("spam " + i);
            Assert.LessOrEqual(budget.Size, 512 * 1024);
            Assert.AreEqual(budget.Size, quiet.Size + noisy.Size);
            Assert.AreEqual(500, Lines(quiet).Length);
        }

        [Test]
        public void OneModsLimitHoldsWithinTheLimitForAll()
        {
            var all = new MemoryBudget(1 << 20);
            var mod = new MemoryBudget(200 * 1024, all);
            var a = new ByteRing(1 << 20, mod);
            var b = new ByteRing(1 << 20, mod);
            for (int i = 0; i < 20000; i++) { a.Add("a line " + i); b.Add("b line " + i); }
            Assert.LessOrEqual(mod.Size, 200 * 1024);
            Assert.AreEqual(mod.Size, all.Size);
            mod.Limit = 64 * 1024;
            Assert.LessOrEqual(all.Size, 2 * 64 * 1024);
        }

        [Test]
        public void ManyThreadsCanWriteWhileOneReads()
        {
            var budget = new MemoryBudget(300 * 1024);
            var rings = Enumerable.Range(0, 4).Select(_ => new ByteRing(1 << 20, budget)).ToArray();
            var threads = rings.Select((ring, n) => new Thread(() => { for (int i = 0; i < 20000; i++) ring.Add("ring " + n + " line " + i); })).ToArray();
            foreach (var t in threads) t.Start();
            while (threads.Any(t => t.IsAlive))
                for (int n = 0; n < 4; n++)
                    Assert.IsTrue(rings[n].Snapshot().All(r => r.Text.StartsWith("ring " + n + " line ")));
            Assert.AreEqual(budget.Size, rings.Sum(r => r.Size));
            Assert.LessOrEqual(budget.Size, 300 * 1024);
        }
    }
}
