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

        private static int TicksOf(float every, int runs)
        {
            int ticks = 0;
            var part = new GameRecorder.Part("test", () => { ticks++; throw new System.Exception("broken"); }, () => { });
            part.Buffer.Ring.Capacity = 1000;
            for (int i = 0; i < runs; i++)
                part.Run(1000f + i * every);
            part.Buffer.Ring.Capacity = 0;
            Assert.AreEqual(ticks < runs, part.Stopped);
            return ticks;
        }

        [Test]
        public void ARecorderStopsWhenBrokenButNotForGlitchesFarApart()
        {
            Assert.AreEqual(5, TicksOf(every: 20f, runs: 50));
            Assert.AreEqual(50, TicksOf(every: 600f, runs: 50));
        }

        [Test]
        public void AFailedRecorderWaitsBeforeItTriesAgain()
        {
            int ticks = 0;
            var part = new GameRecorder.Part("test", () => { if (ticks++ == 0) throw new System.Exception("glitch"); }, () => { });
            part.Buffer.Ring.Capacity = 1000;
            part.Run(100f);
            part.Run(105f);
            Assert.AreEqual(1, ticks);
            part.Run(111f);
            part.Run(112f);
            Assert.AreEqual(3, ticks);
            StringAssert.Contains("1 errors", part.Status);
            part.Buffer.Ring.Capacity = 0;
        }

        [Test]
        public void ASettingThatCannotBeReadHasItsDefault()
        {
            // A folder where the file should be, so that writing it fails.
            string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "BlackBoxTests-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(path);
            try
            {
                var config = new BepInEx.Configuration.ConfigFile(path, false);
                Assert.Catch(() => config.Bind("A", "Key", 7, ""), "the test needs this to fail");
                Assert.AreEqual(7, new Setting<int>(config, "A", "Other", 7, "").Value);
            }
            finally
            {
                System.IO.Directory.Delete(path, true);
            }
        }

        [Test]
        public void ASettingInAFileThatCannotBeWrittenIsStillThePlayers()
        {
            string path = System.IO.Path.GetTempFileName();
            System.IO.File.WriteAllText(path, "[A]\nKey = 3\n");
            System.IO.File.SetAttributes(path, System.IO.FileAttributes.ReadOnly);
            try
            {
                var config = new BepInEx.Configuration.ConfigFile(path, false) { SaveOnConfigSet = false }; // as Plugin.Awake does
                Assert.AreEqual(3, new Setting<int>(config, "A", "Key", 7, "").Value);
                Assert.AreEqual(7, new Setting<int>(config, "A", "New", 7, "").Value);
            }
            finally
            {
                System.IO.File.SetAttributes(path, System.IO.FileAttributes.Normal);
                System.IO.File.Delete(path);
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
