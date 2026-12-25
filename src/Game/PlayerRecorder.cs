using System;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// The player and the frame rate, every two seconds, of game time when it is sped up. A sample the same as the last is
    /// skipped, for up to <see cref="MostSkipped"/> seconds.
    ///
    /// Records, one JSON object a line, all "p": g (game hours), rt (real seconds), pos [x, y, z] (m, real position of the
    /// player's eyes, y above the resting sea), look [heading, up] (degrees), on (the boat they stand on, or null), at (their
    /// place on her, [starboard, up, forward], m), swim (true while swimming), needs (food, water, sleep, vitamins, protein,
    /// alcohol), land (m to land as the game reckons it), ts (time scale; 0 while paused), fps (frame rate since the last
    /// sample), slow (the longest frame in that time, ms), mem (MB of managed memory).
    /// </summary>
    internal static class PlayerRecorder
    {
        internal const float Every = 2f;
        private const float MostSkipped = 30f;

        private static readonly RecorderPace _pace = new RecorderPace();
        private static FrameMeter _frames;
        private static string _lastSignature;
        private static float _lastWritten;

        internal static void Reset() => _lastSignature = null;

        internal static void Tick()
        {
            _frames.Add(Time.unscaledDeltaTime);
            if (!_pace.Due(Time.unscaledDeltaTime, Time.timeScale, Every) || !GameState.playing || !Camera.main)
                return;
            Transform eyes = Camera.main.transform;
            Vector3 at = Measure.RealPosition(eyes.position);
            at.y = eyes.position.y - WaterSampler.SeaLevel;
            Transform boat = Boats.Aboard();
            float heading = Measure.Heading(eyes);
            Vector3 place = boat ? boat.InverseTransformPoint(eyes.position) : at;

            float now = Time.realtimeSinceStartup;
            string signature = Measure.Vector(place, 1) + Measure.Number(heading, 0) + (boat ? "aboard" : "") + (Time.timeScale == 0f ? "paused" : "");
            if (signature == _lastSignature && now - _lastWritten < MostSkipped)
                return;
            _lastSignature = signature;
            _lastWritten = now;

            var json = Json.Record("p", Measure.GameHours).Num("rt", now, 2)
                .Raw("pos", Measure.Vector(at, 1))
                .Raw("look", "[" + Measure.Number(heading, 0) + "," + Measure.Number(Measure.Pitch(eyes), 0) + "]")
                .Str("on", Measure.Name(boat));
            if (boat) json.Raw("at", Measure.Vector(place, 2));
            json.Bool("swim", PlayerSwimming.swimming)
                .Raw("needs", "[" + string.Join(",", Array.ConvertAll(new[] { PlayerNeeds.food, PlayerNeeds.water, PlayerNeeds.sleep,
                    PlayerNeeds.vitamins, PlayerNeeds.protein, PlayerNeeds.alcohol }, n => Measure.Number(n, 0))) + "]")
                .Num("land", GameState.distanceToLand, 0).Num("ts", Time.timeScale, 1);
            _frames.Write(json);
            json.Num("mem", GC.GetTotalMemory(false) / 1048576.0, 0);
            GameRecorder.Player.Buffer.Write(json.ToString());
        }
    }
}
