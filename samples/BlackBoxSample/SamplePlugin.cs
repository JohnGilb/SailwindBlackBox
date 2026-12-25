using BepInEx;
using BepInEx.Configuration;
using BlackBoxReports;
using UnityEngine;

namespace BlackBoxSample
{
    /// <summary>Everything a mod can do with Black Box. Works the same, and records nothing, without it.</summary>
    [BepInPlugin(Guid, "Black Box Sample", "1.0.0")]
    // Optional: only so that box.Installed is already right in Awake.
    [BepInDependency("com.johngilb.blackbox", BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class SamplePlugin : BaseUnityPlugin
    {
        private const string Guid = "com.johngilb.blackbox.sample";

        private BlackBoxClient.Buffer _speeds;
        private float _next;

        private void Awake()
        {
            ConfigEntry<float> interval = Config.Bind("Sample", "Interval", 5f, "Seconds between records.");
            Config.Bind("Sample", "ServerPassword", "", "A setting that must never be in a report.");

            BlackBoxClient.Mod box = BlackBoxClient.Register(Guid);
            _speeds = box.Buffer("speed.csv", maxMegabytes: 0.5);
            _speeds.Write("time,frame,fps", header: true);
            box.AddFile("scene.txt", () => "cameras: " + Camera.allCamerasCount);
            box.AddSummary(() => "recording every " + interval.Value + " s");
            box.OnReport(note => _speeds.Write("# reported: " + (note ?? "no note")));
            box.IncludeConfig(Config, "ServerPassword");
            box.Mark("sample started");
            Logger.LogInfo(box.Installed ? "Black Box found." : "No Black Box: nothing is recorded.");
        }

        private void Update()
        {
            if (Time.realtimeSinceStartup < _next || !_speeds.Enabled)
                return;
            _next = Time.realtimeSinceStartup + 5f;
            _speeds.Write(Time.realtimeSinceStartup.ToString("0.0") + "," + Time.frameCount + "," + (1f / Time.unscaledDeltaTime).ToString("0"));
        }
    }
}
