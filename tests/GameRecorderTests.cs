using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Change = BlackBox.SleepWindow.Change;

namespace BlackBox.Tests
{
    /// <summary>The parts of the game's recorders that need no game.</summary>
    public class GameRecorderTests
    {
        private static int Records(float timeScale, float every, float realSeconds, int fps = 64)
        {
            var pace = new RecorderPace();
            return Enumerable.Range(0, (int)(realSeconds * fps)).Count(i => pace.Due(1f / fps, timeScale, every));
        }

        [Test]
        public void RecordsKeepPaceWithGameTimeWhenItIsSpedUp()
        {
            Assert.AreEqual(20, Records(1f, 0.5f, 10f));
            Assert.AreEqual(320, Records(16f, 0.5f, 10f));
            Assert.AreEqual(20, Records(0f, 0.5f, 10f), "paused");
            Assert.AreEqual(640, Records(100f, 0.5f, 10f), "never more than one a frame");
        }

        [Test]
        public void TheSleepRecordingRunsUntilAMomentAfterWaking()
        {
            var window = new SleepWindow();
            Assert.AreEqual(Change.None, window.Step(false, 1f));
            Assert.AreEqual(Change.Opened, window.Step(true, 10f));
            Assert.AreEqual(Change.None, window.Step(true, 900f));
            Assert.AreEqual(Change.Woke, window.Step(false, 1000f));
            Assert.AreEqual(Change.None, window.Step(false, 1000f + SleepWindow.Tail - 0.1f));
            Assert.IsTrue(window.Open);
            Assert.AreEqual(Change.Closed, window.Step(false, 1000f + SleepWindow.Tail));
            Assert.AreEqual(Change.Opened, window.Step(true, 1010f));
            window.Close();
            Assert.AreEqual(Change.None, window.Step(false, 1011f));
        }

        [Test]
        public void JsonIsWrittenTheSameInEveryLanguage()
        {
            var before = System.Threading.Thread.CurrentThread.CurrentCulture;
            try
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
                Assert.AreEqual("{\"k\":\"a\",\"g\":1.5,\"n\":null,\"s\":\"\\\"x\\\"\\n\",\"b\":true}",
                    Json.Record("a", 1.5).Num("n", double.NaN).Str("s", "\"x\"\n").Bool("b", true).ToString());
            }
            finally
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void TheRecordersPrivateFieldsExist()
        {
            foreach (var (type, name) in new List<(System.Type, string)> { (typeof(GoPointer), "stickyClickedButton"), (typeof(GoPointer), "clickedButton"), (typeof(GPButtonSteeringWheel), "locked"), (typeof(RegionBlender), "currentTargetRegion") })
                Assert.IsNotNull(HarmonyLib.AccessTools.Field(type, name), name);
        }
    }
}
