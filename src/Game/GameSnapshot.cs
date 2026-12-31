using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// state.txt: the PC, if the player allows it, the game's settings and key bindings, and the state of the game at this moment. Each section is
    /// made apart, and one that fails says so in its place. The settings and GameState are listed as they are found, so new
    /// ones appear by themselves.
    /// </summary>
    internal static class GameSnapshot
    {
        private const int MostItems = 300;

        internal static string Text()
        {
            var sb = new StringBuilder();
            Section(sb, "about the PC", b =>
            {
                if (PcDetails.Allowed) Pc(b);
                else b.Append("  not included: the player has not allowed it (IncludePcDetails)\n");
            });
            Section(sb, "graphics and physics", Engine);
            Section(sb, "game settings", b => Fields(b, typeof(Settings)));
            Section(sb, "key bindings (first, second, controller)", KeyBindings.Write);
            if (!GameState.playing)
                return sb.ToString();
            Section(sb, "game state", b => Fields(b, typeof(GameState)));
            Section(sb, "player", Player);
            Section(sb, "missions", Missions);
            Section(sb, "own boats", OwnBoats);
            Section(sb, "ship", Ship);
            Section(sb, "items aboard (weight, [starboard, up, forward] in m)", Items);
            return sb.ToString();
        }

        private static void Section(StringBuilder sb, string title, Action<StringBuilder> write)
        {
            sb.Append(title).Append(":\n");
            try { write(sb); }
            catch (Exception e) { sb.Append("  failed: ").Append(e.GetType().Name + ": " + e.Message).Append('\n'); }
            sb.Append('\n');
        }

        private static void Line(StringBuilder sb, string name, object value) =>
            sb.Append("  ").Append(name).Append(": ").Append(Show(value)).Append('\n');

        // All that is asked of the PC itself. The player is told of it by PcDetails.List: keep them the same.
        // Not the computer's name, which is often its owner's.
        private static void Pc(StringBuilder sb)
        {
            Line(sb, "system", SystemInfo.operatingSystem);
            Line(sb, "processor", SystemInfo.processorType + ", " + SystemInfo.processorCount + " threads");
            Line(sb, "memory", SystemInfo.systemMemorySize + " MB");
            Line(sb, "graphics", SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsMemorySize + " MB, " + SystemInfo.graphicsDeviceVersion);
            Line(sb, "display", Screen.currentResolution);
            Line(sb, "language", Application.systemLanguage + ", numbers as " + 1234.5.ToString("N1"));
            Line(sb, "controllers", string.Join(", ", Input.GetJoystickNames().Where(n => n.Length > 0).ToArray()));
        }

        // The game's own choices.
        private static void Engine(StringBuilder sb)
        {
            Line(sb, "window", Screen.width + "x" + Screen.height + " " + Screen.fullScreenMode);
            Line(sb, "quality", QualitySettings.names.ElementAtOrDefault(QualitySettings.GetQualityLevel()) + ", vsync " + QualitySettings.vSyncCount
                + ", target frame rate " + Application.targetFrameRate + ", shadows " + QualitySettings.shadows + " to " + Show(QualitySettings.shadowDistance) + " m");
            Line(sb, "physics", "step " + Show(Time.fixedDeltaTime) + " s, at most " + Show(Time.maximumDeltaTime) + " s a frame");
        }

        private static void Fields(StringBuilder sb, Type type)
        {
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.Public))
                // modData is whatever mods save, and too long.
                if (field.Name != "modData")
                    Line(sb, field.Name, field.GetValue(null));
        }

        private static void Player(StringBuilder sb)
        {
            foreach (var field in typeof(PlayerNeeds).GetFields(BindingFlags.Static | BindingFlags.Public).Where(f => f.FieldType == typeof(float)))
                Line(sb, field.Name, field.GetValue(null));
            Line(sb, "currency", PlayerGold.currency);
            Line(sb, "reputation", PlayerReputation.GetSaveData());
            Line(sb, "position", Measure.RealPosition(Camera.main.transform.position));
            Line(sb, "globe", FloatingOriginManager.instance.GetGlobeCoords(Camera.main.transform));
            Line(sb, "wind", Show(Measure.Flat(Wind.currentWind)) + " m/s from " + Show(Measure.Compass(-Wind.currentWind)));
        }

        private static void Missions(StringBuilder sb)
        {
            foreach (var m in PlayerMissions.missions.Where(m => m != null))
                Line(sb, m.missionName, m.goodCount + " from " + m.originPort.GetPortName() + ", due day " + m.dueDay);
        }

        private static void OwnBoats(StringBuilder sb)
        {
            foreach (var boat in Boats.Owned())
            {
                var damage = boat.GetComponent<BoatDamage>();
                var ropes = boat.GetComponent<BoatMooringRopes>();
                Line(sb, Measure.Name(boat), "at " + Show(Measure.RealPosition(boat.position)) + ", "
                    + Show((boat.position - Camera.main.transform.position).magnitude) + " m away"
                    + (damage ? ", bilge " + Show(damage.waterLevel * 100f) + "%, hull damage " + Show(damage.hullDamage * 100f) + "%" + (damage.sunk ? ", SUNK" : "") : "")
                    + (ropes ? ", ropes moored " + ropes.ropes.Count(r => r && r.IsMoored()) + (ropes.anchor && ropes.anchor.IsSet() ? ", anchored" : "") : ""));
            }
        }

        private static void Ship(StringBuilder sb)
        {
            var body = Boats.Current();
            if (!body)
                return;
            Line(sb, "name", Measure.Name(body));
            Line(sb, "mass", Show(body.mass) + " kg, centre " + Show(body.centerOfMass));
            Line(sb, "speed", Show(body.velocity.magnitude) + " m/s, heading " + Show(Measure.Heading(body.transform)));
            Line(sb, "heel, pitch", Show(Measure.Heel(body.transform)) + ", " + Show(Measure.Pitch(body.transform)));
            Line(sb, "held still by the game", body.isKinematic);
            foreach (var sail in SailReadings.Of(body))
            {
                var set = new StringBuilder();
                sail.Append(set);
                Line(sb, "sail " + sail.Id, "set and sheets % " + set + ", angle " + Show(sail.Hinge ? sail.Hinge.angle : float.NaN));
            }
        }

        private static void Items(StringBuilder sb)
        {
            var body = Boats.Current();
            if (!body)
                return;
            var items = UnityEngine.Object.FindObjectsOfType<ShipItem>()
                .Where(i => i.currentActualBoat && i.currentActualBoat.IsChildOf(body.transform)).OrderByDescending(i => i.mass).ToList();
            Line(sb, "count", items.Count + ", " + Show(items.Sum(i => i.mass)) + " by the game's figures for weight");
            // What is in a crate is all in one place.
            var lines = items.GroupBy(i => i.name + " " + Show(i.mass) + " " + Show(body.transform.InverseTransformPoint(i.transform.position))
                + (i.held ? " held" : "") + (i.nailed ? " nailed" : "") + (i.sold ? "" : " not bought")).ToList();
            foreach (var same in lines.Take(MostItems))
                sb.Append("  ").Append(same.Key).Append(same.Count() > 1 ? " x" + same.Count() : "").Append('\n');
            if (lines.Count > MostItems)
                sb.Append("  and ").Append(lines.Count - MostItems).Append(" lines more\n");
        }

        private static string Show(object value)
        {
            switch (value)
            {
                case null: return "-";
                case string s: return s;
                case float f: return f.ToString("0.##", CultureInfo.InvariantCulture);
                case Vector3 v: return Measure.Vector(v, 2);
                case UnityEngine.Object o: return o ? Measure.Name(o) : "-";
                case ICollection list:
                    return list.Count > 20 ? list.Count + " entries" : string.Join(", ", list.Cast<object>().Select(Show).ToArray());
                default: return Convert.ToString(value, CultureInfo.InvariantCulture);
            }
        }
    }
}
