using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using BlackBoxReports;
using NUnit.Framework;

namespace BlackBox.Tests
{
    public class ReportTests
    {
        private string _folder;

        [SetUp]
        public void SetUp()
        {
            _folder = Path.Combine(Path.GetTempPath(), "BlackBoxTests-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_folder);
            GameInfo.SaveFolderOverride = _folder;
            Reports.Forget();
            Saves.Current = new Saves.History();
        }

        [TearDown]
        public void TearDown()
        {
            GameInfo.SaveFolderOverride = null;
            GameInfo.PlayerLogOverride = null;
            Directory.Delete(_folder, true);
        }

        private Dictionary<string, string> Write(Package package)
        {
            string path = Path.Combine(_folder, "out.zip");
            package.Write(path);
            Assert.IsFalse(File.Exists(path + ".tmp"));
            using (var zip = new ZipArchive(File.OpenRead(path), ZipArchiveMode.Read))
                return zip.Entries.ToDictionary(e => e.FullName, e => { using (var r = new StreamReader(e.Open())) return r.ReadToEnd(); });
        }

        private Dictionary<string, string> Report(string note = null) => Write(ReportWriter.Gather(note, null));

        private ConfigFile Settings()
        {
            string path = Path.Combine(_folder, "mod.cfg");
            File.WriteAllText(path, "[Net]\nOldToken = left-behind-by-an-old-version\nKey = my-private-value\nPort = 81\n");
            var config = new ConfigFile(path, false);
            config.Bind("Net", "Key", "", "");
            config.Bind("Net", "Port", 80, "");
            config.Bind("Net", "Host", "local", "");
            return config;
        }

        [Test]
        public void EveryModsLogIsMergedInOrder()
        {
            var recorder = new LogRecorder(new MemoryBudget(1 << 20), 1 << 20);
            var a = new ManualLogSource("Mod A");
            var b = new ManualLogSource("Mod B");
            recorder.LogEvent(a, new LogEventArgs("one", LogLevel.Debug, a));
            System.Threading.Thread.Sleep(20);
            recorder.LogEvent(b, new LogEventArgs("two", LogLevel.Error, b));
            System.Threading.Thread.Sleep(20);
            for (int i = 0; i < 5; i++) recorder.LogEvent(a, new LogEventArgs(null, LogLevel.Info, a));
            var lines = LogRecorder.Merge(recorder.Snapshot()).ToList();
            Assert.AreEqual(4, lines.Count);
            StringAssert.IsMatch(@"^\d\d:\d\d:\d\d\.\d{3} D \[Mod A\] one$", lines[0]);
            StringAssert.EndsWith(" E [Mod B] two", lines[1]);
            StringAssert.EndsWith(" I [Mod A] ", lines[2]);
            StringAssert.Contains("[Mod A] (its last line came 4 more times", lines[3]);
        }

        [Test]
        public void SourcesWithoutEndShareARing()
        {
            var recorder = new LogRecorder(new MemoryBudget(1 << 24), 1 << 20);
            for (int i = 0; i < 1000; i++) recorder.Add("source " + i, 'I', "x");
            Assert.LessOrEqual(recorder.Snapshot().Count, 251);
        }

        [Test]
        public void AReportHoldsWhatModsRecorded()
        {
            var mod = Reports.Register("com.test.mod");
            var buffer = mod.Buffer("deep/log.jsonl", 1);
            buffer.Write("{\"a\":1}");
            string heard = "nothing";
            mod.OnReport(note => { heard = note; buffer.Write("last"); });
            mod.AddFile("state.txt", () => "state");
            mod.AddFile("nothing.txt", () => null);
            mod.AddBinaryFile("raw.bin", () => new byte[] { 65, 66 });
            mod.AddSummary(() => "all\nwell");
            mod.Mark("storm");
            var files = Report("the note");
            Assert.AreEqual("the note", heard);
            Assert.AreEqual("{\"a\":1}\nlast\n", files["mods/com.test.mod/deep/log.jsonl"]);
            Assert.AreEqual("state", files["mods/com.test.mod/state.txt"]);
            Assert.AreEqual("AB", files["mods/com.test.mod/raw.bin"]);
            Assert.IsFalse(files.ContainsKey("mods/com.test.mod/nothing.txt"));
            StringAssert.Contains("note: the note", files["summary.txt"]);
            StringAssert.Contains("    all", files["summary.txt"]);
            StringAssert.Contains("[com.test.mod] Mark: storm", files["log.txt"]);
        }

        [Test]
        public void RegisteringAgainCarriesOn()
        {
            Reports.Register("com.test.mod").Buffer("a.txt").Write("before");
            Reports.Register("com.test.mod").AddFile("f.txt", () => "old");
            Reports.Register("COM.test.mod").Buffer("A.txt").Write("after");
            Reports.Register("com.test.mod").AddFile("f.txt", () => "new");
            var files = Report();
            Assert.AreEqual("before\nafter\n", files["mods/com.test.mod/a.txt"]);
            Assert.AreEqual("new", files["mods/com.test.mod/f.txt"]);
        }

        [Test]
        public void ACallbackThatThrowsCostsOnlyItsOwnFile()
        {
            var mod = Reports.Register("com.test.mod");
            mod.AddFile("bad.txt", () => throw new InvalidOperationException("my mistake"));
            mod.AddFile("good.txt", () => "good");
            mod.AddSummary(() => throw new InvalidOperationException("another"));
            mod.OnReport(_ => throw new InvalidOperationException("a third"));
            var files = Report();
            Assert.AreEqual("good", files["mods/com.test.mod/good.txt"]);
            foreach (string text in new[] { "bad.txt failed", "my mistake", "another", "a third" })
                StringAssert.Contains(text, files["summary.txt"]);
        }

        [Test]
        public void SettingsStayOutUnlessTheModAsks()
        {
            Settings();
            Reports.Register("com.test.mod").Buffer("a.txt").Write("x");
            var files = Report();
            Assert.IsFalse(files.Keys.Any(k => k.EndsWith(".cfg")));
            Assert.IsFalse(files.Values.Any(v => v.Contains("my-private-value")));
            StringAssert.Contains("com.test.mod: settings not included", files["summary.txt"]);
        }

        [Test]
        public void SettingsAModIncludesLeaveOutWhatItNamesAndWhatItNeverDeclared()
        {
            var mod = Reports.Register("com.test.mod");
            mod.IncludeConfig(Settings(), "net.key");
            var files = Report();
            string text = files["config/com.test.mod.cfg"];
            StringAssert.Contains("# changed; default: 80\nPort = 81\n", text);
            StringAssert.Contains("Host = local", text);
            StringAssert.Contains("# Key (left out by the mod)", text);
            Assert.IsFalse(files.Values.Any(v => v.Contains("my-private-value") || v.Contains("left-behind")));
            mod.IncludeConfig(null);
            Assert.IsFalse(Report().ContainsKey("config/com.test.mod.cfg"));
        }

        [TestCase("..\\..\\evil.txt", "unnamed/unnamed/evil.txt")]
        [TestCase("/abs/x.txt", "abs/x.txt")]
        [TestCase("C:\\x.txt", "C_/x.txt")]
        [TestCase("", "unnamed")]
        [TestCase(null, "unnamed")]
        public void NamesCannotLeadOutOfTheFolder(string name, string expected) => Assert.AreEqual(expected, Names.File(name));

        [Test]
        public void ASessionCanBeReportedLater()
        {
            var mod = Reports.Register("com.test.mod");
            mod.Buffer("a.txt").Write("from then");
            mod.IncludeConfig(Settings(), "Key");
            mod.AddFile("always.txt", () => "yes", inSessions: true);
            mod.AddFile("report-only.txt", () => "no");
            string path = Path.Combine(_folder, "session-20260102-030405.zip");
            var start = new DateTime(2026, 1, 2, 3, 4, 5);
            ReportWriter.GatherSession(SessionRecord.Describe(start, start.AddHours(1), false, "slot2.save")).Write(path);
            var info = SessionRecord.Read(path);
            Assert.AreEqual(start, info.Start);
            Assert.AreEqual("slot2.save", info.Save);
            StringAssert.Contains("didn't close normally", info.Label);

            File.WriteAllText(Path.Combine(_folder, "slot2.save"), "the save");
            var files = Write(ReportWriter.Gather("later", info));
            Assert.AreEqual("from then\n", files["session/mods/com.test.mod/a.txt"]);
            StringAssert.Contains("Port = 81", files["session/config/com.test.mod.cfg"]);
            Assert.IsFalse(files.Values.Any(v => v.Contains("my-private-value")));
            Assert.AreEqual("yes", files["session/mods/com.test.mod/always.txt"]);
            Assert.IsFalse(files.Keys.Any(k => k.Contains("report-only")));
            Assert.IsFalse(files.ContainsKey("log.txt"), "this session's log would only mislead");
            Assert.AreEqual("the save", files["gamesave/slot2.save"]);
            StringAssert.Contains("REPORTED FOR AN EARLIER SESSION", files["summary.txt"]);
        }

        // As the game does it: SaveSlots.PushBackups, then the new file.
        private string Save(int slot, string content)
        {
            string Backup(int i) => Path.Combine(_folder, "slot" + slot + "_backup" + i + ".save");
            string main = Path.Combine(_folder, "slot" + slot + ".save");
            File.Delete(Backup(5));
            for (int i = 4; i > 0; i--)
                if (File.Exists(Backup(i))) File.Move(Backup(i), Backup(i + 1));
            if (File.Exists(main)) File.Move(main, Backup(1));
            File.WriteAllText(main, content);
            // Minutes apart, as if played.
            _clock = _clock.AddMinutes(10);
            File.SetLastWriteTimeUtc(main, _clock);
            return main;
        }

        private DateTime _clock = new DateTime(2026, 1, 2, 3, 0, 0, DateTimeKind.Utc);

        private SessionRecord.Info EndSession()
        {
            string path = Path.Combine(_folder, "session-20260102-030405.zip");
            ReportWriter.GatherSession(SessionRecord.Describe(_clock, _clock, true, "slot2.save", Saves.Current)).Write(path);
            Saves.Current = new Saves.History();
            return SessionRecord.Read(path);
        }

        [Test]
        public void AnEarlierSessionIsReportedWithItsOwnSaves()
        {
            Saves.Loading(Save(2, "start"));
            Saves.Made(Save(2, "first"));
            Saves.Made(Save(2, "last"));
            var info = EndSession();
            // Played on since: the names have moved, and another slot is being played.
            Save(2, "later");
            Save(2, "even later");
            Saves.Loading(Save(1, "another game"));
            var files = Write(ReportWriter.Gather(null, info));
            Assert.AreEqual("last", files["gamesave/slot2_backup2.save"]);
            Assert.AreEqual("start", files["session/gamesave/start/slot2.save"]);
            Assert.AreEqual(2, files.Keys.Count(k => k.EndsWith(".save")));
            string summary = files["summary.txt"];
            StringAssert.Contains("gamesave/slot2_backup2.save: the last save made in the session", summary);
            StringAssert.Contains("not sent, but still there to ask for:\r\n    slot2.save, written", summary);
            StringAssert.DoesNotContain("slot1", summary);
        }

        [Test]
        public void TheSaveASessionStartedFromOutlivesTheGamesBackups()
        {
            Saves.Loading(Save(2, "start"));
            for (int i = 0; i < 8; i++) Saves.Made(Save(2, "save " + i));
            var info = EndSession();
            for (int i = 0; i < 5; i++) Save(2, "later " + i);
            var files = Write(ReportWriter.Gather(null, info));
            Assert.AreEqual("start", files["session/gamesave/start/slot2.save"]);
            Assert.AreEqual("save 7", files["gamesave/slot2_backup5.save"]);
        }

        [Test]
        public void ASessionThatNeverSavedSendsOnlyWhereItStarted()
        {
            Save(2, "older");
            Saves.Loading(Save(2, "start"));
            var info = EndSession();
            Save(2, "later");
            var files = Write(ReportWriter.Gather(null, info));
            CollectionAssert.AreEqual(new[] { "session/gamesave/start/slot2.save" }, files.Keys.Where(k => k.EndsWith(".save")));
            StringAssert.Contains("the game was not saved in the session", files["summary.txt"]);
        }

        [Test]
        public void WhenNoSaveMatchesTheCurrentOneIsSentAndTheSummarySaysSo()
        {
            Saves.Loading(Save(2, "start"));
            Saves.Made(Save(2, "last"));
            var info = EndSession();
            foreach (string file in Directory.GetFiles(_folder, "slot2*.save")) File.SetLastWriteTimeUtc(file, _clock.AddDays(3)); // restored by some tool
            var files = Write(ReportWriter.Gather(null, info));
            Assert.AreEqual("last", files["gamesave/slot2.save"]);
            StringAssert.Contains("as of now, as none of the session's saves was found", files["summary.txt"]);
        }

        // The log the game kept of the launch before this one, reported for the session of 2 January, 03:04:05.
        private Dictionary<string, string> ReportWithPreviousLog(string previous)
        {
            GameInfo.PlayerLogOverride = Path.Combine(_folder, "Player.log");
            File.WriteAllText(GameInfo.PlayerLogOverride, "at the last save\n");
            var info = EndSession();
            File.WriteAllText(GameInfo.PlayerLogOverride, "this launch\n");
            if (previous != null)
                File.WriteAllText(GameInfo.PreviousPlayerLog, previous);
            return Write(ReportWriter.Gather(null, info));
        }

        [Test]
        public void ACrashedSessionIsReportedWithTheEndOfItsLog()
        {
            var files = ReportWithPreviousLog("Loading\nBlack Box session-20260102-030405\nat the last save\nthe crash\n");
            StringAssert.EndsWith("the crash\n", files["logs/Player-prev.log"]);
            Assert.AreEqual("at the last save\n", files["session/logs/Player.log"]);
            Assert.IsFalse(files.ContainsKey("logs/Player.log"), "this session's log would only mislead");
            StringAssert.Contains("logs/Player-prev.log is the game's log of it", files["summary.txt"]);
        }

        [TestCase("Black Box session-20260102-040506\n", TestName = "TheLogOfAnotherSessionIsLeftOut")]
        [TestCase("a launch without Black Box\n", TestName = "ALogOfNoKnownSessionIsLeftOut")]
        [TestCase(null, TestName = "ThereMayBeNoPreviousLog")]
        public void OnlyItsOwnLogGoesWithASession(string previous)
        {
            var files = ReportWithPreviousLog(previous);
            Assert.IsFalse(files.Keys.Any(k => k.StartsWith("logs/")));
            StringAssert.DoesNotContain("Player-prev.log", files["summary.txt"]);
        }

        [Test]
        public void AFileThatIsNoSessionIsPassedOver()
        {
            string path = Path.Combine(_folder, "session-x.zip");
            File.WriteAllText(path, "not a zip");
            Assert.IsNull(SessionRecord.Read(path));
        }

        [Test]
        public void OnlyTheEndOfAHugeLogIsTaken()
        {
            string log = Path.Combine(_folder, "Player.log");
            using (var w = new StreamWriter(log))
                for (int i = 0; i < 400000; i++) w.WriteLine("a line of the player log, number " + i + " of a great many");
            var package = new Package(null);
            using (File.Open(log, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite)) // as the game holds it
            {
                package.AddLog("logs/Player.log", log);
                package.AddLog("logs/none.log", log + ".none");
                var files = Write(package);
                StringAssert.StartsWith("[... first ", files["logs/Player.log"]);
                StringAssert.EndsWith("number 399999 of a great many\n", files["logs/Player.log"]);
                Assert.AreEqual(1, files.Count);
            }
        }

        [Test]
        public void TheClientWorksWithAndWithoutBlackBox()
        {
            foreach (string assembly in new[] { "BlackBox", "NotInstalled" })
            {
                Reports.Forget();
                var box = BlackBoxClient.Register("com.test.client", assembly);
                bool installed = assembly == "BlackBox";
                Assert.AreEqual(installed, box.Installed);
                var buffer = box.Buffer("a.txt", 1, false);
                Assert.AreEqual(installed, buffer.Enabled);
                buffer.Write("gone");
                buffer.Clear();
                buffer.Write("columns", header: true);
                CollectionAssert.AreEqual(installed ? new[] { "columns" } : new string[0], buffer.Lines());
                Assert.AreEqual(installed, buffer.Size > 0);
                Assert.IsFalse(box.OpenWindow()); // no window here
                Reports.Opener = () => true;
                Assert.AreEqual(installed, box.OpenWindow());
                Reports.Opener = null;
                box.AddFile("f.txt", () => "file");
                box.AddBinaryFile("b.bin", () => new byte[] { 67 });
                box.AddSummary(() => "client summary");
                string heard = null;
                box.OnReport(note => heard = note);
                box.IncludeConfig(Settings(), "Key");
                box.Mark("client mark");
                var files = Report("n");
                Assert.AreEqual(installed, files.ContainsKey("mods/com.test.client/a.txt"));
                Assert.AreEqual(installed ? "n" : null, heard);
                if (!installed)
                    continue;
                Assert.AreEqual("columns\n", files["mods/com.test.client/a.txt"]);
                Assert.AreEqual("file", files["mods/com.test.client/f.txt"]);
                Assert.AreEqual("C", files["mods/com.test.client/b.bin"]);
                StringAssert.Contains("client summary", files["summary.txt"]);
                StringAssert.Contains("Port = 81", files["config/com.test.client.cfg"]);
                StringAssert.DoesNotContain("my-private-value", files["config/com.test.client.cfg"]);
                StringAssert.Contains("client mark", files["log.txt"]);
            }
        }

        /// <summary>A copy of Black Box under another name, as it is before it has been loaded.</summary>
        private static byte[] Renamed(string name)
        {
            using (var module = Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(Reports).Assembly.Location))
            using (var copy = new MemoryStream())
            {
                module.Name.Name = name;
                module.MainModule.Name = name + ".dll";
                module.Write(copy);
                return copy.ToArray();
            }
        }

        [Test]
        public void WhatAModDidBeforeBlackBoxLoadedIsPassedOn()
        {
            var box = BlackBoxClient.Register("com.a.early", "LateBox");
            var buffer = box.Buffer("a.csv", 1);
            buffer.Write("columns", header: true);
            buffer.Write("1");
            box.AddSummary(() => "early");
            Assert.AreSame(buffer, box.Buffer("a.csv", 1));
            Assert.IsFalse(box.Installed || buffer.Enabled);

            var late = System.Reflection.Assembly.Load(Renamed("LateBox"));
            Assert.IsTrue(box.Installed && buffer.Enabled);
            buffer.Write("2");
            CollectionAssert.AreEqual(new[] { "columns", "1", "2" }, buffer.Lines());
            var report = late.GetType("BlackBox.Reports").GetMethod("Register").Invoke(null, new object[] { "com.a.early" });
            var summary = (Func<string>)report.GetType().GetProperty("Summary", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(report);
            Assert.AreEqual("early", summary());
        }

        [Test]
        public void WithoutBlackBoxTheClientHoldsOnToLittle()
        {
            var box = BlackBoxClient.Register("com.a.alone", "NeverBox");
            var buffer = box.Buffer("a.csv");
            for (int i = 0; i < 1000; i++)
                buffer.Write(i.ToString());
            Assert.IsFalse(box.Waits);
            System.Reflection.Assembly.Load(Renamed("NeverBox"));
            CollectionAssert.AreEqual(Enumerable.Range(0, 99).Select(i => i.ToString()), buffer.Lines(), "the first ones, after the buffer itself");
        }

        [Test]
        public void ACallThatFailsIsLoggedOnceAndNotThrown()
        {
            var heard = new List<string>();
            var listener = new Listener { Heard = heard };
            BepInEx.Logging.Logger.Listeners.Add(listener);
            try
            {
                var box = BlackBoxClient.Register("com.a.failing", "BlackBox");
                for (int i = 0; i < 3; i++)
                    box.Do("Something", () => throw new InvalidOperationException("oh no"));
            }
            finally
            {
                BepInEx.Logging.Logger.Listeners.Remove(listener);
            }
            Assert.AreEqual(1, heard.Count);
            StringAssert.Contains("com.a.failing: Something failed. System.InvalidOperationException: oh no", heard[0]);
        }

        private sealed class Listener : BepInEx.Logging.ILogListener
        {
            public List<string> Heard;
            public void LogEvent(object sender, BepInEx.Logging.LogEventArgs e) => Heard.Add(e.Data.ToString());
            public void Dispose() { }
        }
    }
}
