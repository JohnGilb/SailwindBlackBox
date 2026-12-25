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

        private static BlueprintData Blueprint(string boat = "dhow", string hash = "1")
        {
            var data = new BlueprintData { Boat = boat, Hash = hash, Reason = "boarded", Captured = System.DateTime.UtcNow };
            var top = new BlueprintData.Node { Name = "dhow(Clone)", Parent = -1, Scale = UnityEngine.Vector3.one };
            var mast = new BlueprintData.Node { Name = "mast", Parent = 0, Off = true, Tag = "Boat", Position = new UnityEngine.Vector3(0f, 1.23456f, -2f) };
            var sail = new BlueprintData.Node { Name = "sail \"a\"", Parent = 1 };
            sail.Components.Add(new BlueprintData.Component { Type = typeof(Sail), Own = new BlueprintData.Fields()
                .With("price", 5).With("category", SailCategory.gaff).With("nothing", null).With("squareSail", true).With("x", float.NaN)
                .With("list", new BlueprintData.Items { Count = 30, First = new object[] { 1f, 2.5f } }) });
            sail.Components.Add(new BlueprintData.Component());
            sail.Components.Add(new BlueprintData.Component { Type = typeof(UnityEngine.MeshCollider), Figures = new BlueprintData.Fields().With("mesh", 0) });
            data.Hull.Nodes.AddRange(new[] { top, mast, sail });
            data.Meshes.Add(new BlueprintData.Shape { Name = "deck", VertexCount = 3, Triangles = new[] { 0, 1, 12 },
                Vertices = new[] { UnityEngine.Vector3.zero, new UnityEngine.Vector3(-1.5f, 0.0004f, 10f) } });
            data.Meshes.Add(new BlueprintData.Shape { Name = "unread", VertexCount = 9 });
            return data;
        }

        [Test]
        public void ABlueprintIsJsonWithPathsShapesAndFields()
        {
            var writer = new System.IO.StringWriter();
            Blueprint().Write(writer);
            string text = writer.ToString();
            StringAssert.Contains("{\"p\":\"mast/sail \\\"a\\\"\"", text);
            StringAssert.Contains("{\"p\":\"mast\",\"off\":true,\"l\":0,\"tag\":\"Boat\",\"x\":[[0,1.235,-2],[0,0,0,0],[0,0,0]]", text);
            StringAssert.Contains("\"f\":{\"price\":5,\"category\":\"gaff\",\"nothing\":null,\"squareSail\":true,\"x\":null,\"list\":{\"n\":30,\"items\":[1,2.5]}}", text);
            StringAssert.Contains("(missing script)", text);
            StringAssert.Contains("{\"n\":\"deck\",\"vc\":3,\"tc\":1,\"v\":[0,0,0,-1.5,0,10],\"t\":[0,1,12]}", text);
            StringAssert.Contains("{\"n\":\"unread\",\"vc\":9}", text);
            using (var reader = System.Runtime.Serialization.Json.JsonReaderWriterFactory.CreateJsonReader(System.Text.Encoding.UTF8.GetBytes(text), System.Xml.XmlDictionaryReaderQuotas.Max))
                while (reader.Read()) { } // throws when it isn't JSON
        }

        [Test]
        public void BlueprintNumbersAreWrittenAsEverywhereElse()
        {
            var random = new System.Random(1);
            foreach (double value in Enumerable.Range(0, 20000).Select(i => (random.NextDouble() - 0.5) * System.Math.Pow(10, random.Next(-5, 9)))
                .Concat(new[] { 0, 1, -1, 10, 100, 0.5, -0.00001, 0.001, 0.010, 1e15, double.NaN, double.PositiveInfinity, 99.9999 }))
                foreach (int decimals in new[] { 0, 3, 4 })
                {
                    var fast = new System.Text.StringBuilder();
                    var slow = new System.Text.StringBuilder();
                    BlueprintData.Number(fast, value, decimals);
                    Json.AppendNumber(slow, value, decimals);
                    string expected = slow.ToString() == "-0" ? "0" : slow.ToString();
                    if (fast.ToString() != expected)
                        Assert.AreEqual(double.Parse(expected, System.Globalization.CultureInfo.InvariantCulture),
                            double.Parse(fast.ToString(), System.Globalization.CultureInfo.InvariantCulture), 1.01 * System.Math.Pow(10, -decimals), value + " to " + decimals);
                }
        }

        [Test]
        public void AnUnchangedBoatTakesThePlaceOfHerEarlierBlueprint()
        {
            var store = new BlueprintStore { Limit = 1 << 20 };
            store.Finish(store.Add(Blueprint()));
            store.Finish(store.Add(Blueprint(hash: "2")));
            store.Finish(store.Add(Blueprint("cog")));
            var again = store.Add(Blueprint());
            CollectionAssert.AreEqual(new[] { "dhow 2", "cog 1", "dhow 1" }, store.Snapshot().Select(e => e.Boat + " " + e.Hash).ToArray());
            StringAssert.EndsWith("-dhow.json", again.FileName);
            Assert.Greater(again.Gzip().Length, 100, "written when asked for");
        }

        [Test]
        public void BlueprintsKeepTheNewestWithinTheirLimit()
        {
            var store = new BlueprintStore { Limit = 1 << 20 };
            foreach (string hash in new[] { "1", "2", "3" })
                store.Finish(store.Add(Blueprint(hash: hash)));
            store.Limit = store.Size - 1;
            CollectionAssert.AreEqual(new[] { "2", "3" }, store.Snapshot().Select(e => e.Hash).ToArray());
            store.Limit = 1;
            Assert.AreEqual(1, store.Snapshot().Count, "the newest stays, whatever its size");
            store.Limit = 0;
            Assert.AreEqual(0, store.Snapshot().Count);
            store.Finish(store.Add(Blueprint()));
            Assert.AreEqual(0, store.Snapshot().Count, "off");
        }

        [Test]
        public void TheRecordersPrivateFieldsExist()
        {
            foreach (var (type, name) in new List<(System.Type, string)> { (typeof(GoPointer), "stickyClickedButton"), (typeof(GoPointer), "clickedButton"), (typeof(GPButtonSteeringWheel), "locked"), (typeof(RegionBlender), "currentTargetRegion") })
                Assert.IsNotNull(HarmonyLib.AccessTools.Field(type, name), name);
        }
    }
}
