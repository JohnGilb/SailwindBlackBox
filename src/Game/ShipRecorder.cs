using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// The ship's own motion, for working out how she handles: twice a second, of game time when it is sped up (see
    /// <see cref="RecorderPace"/>). She is the boat the player is aboard, or was last. A sample the same as the last is
    /// skipped, for up to <see cref="MostSkipped"/> seconds.
    ///
    /// Records, one JSON object a line:
    ///  - "hdr": boat, id (the game's sceneIndex), wall clock (UTC), and the sails ("i", "id", "n", and
    ///    what <see cref="SailReadings.Describe"/> adds), the rudders ("i", "n",
    ///    "power", "max") and the places on her rail where the game lets water in ("rails": "i", "n", "x" + to starboard,
    ///    "z" + forward) the samples list in that order. Written again whenever they change.
    ///  - "m": g (game hours), rt (real seconds), pos [x, z] (m, real position), hdg (degrees), rot (turning, deg/s, + to
    ///    starboard), fwd / side (m/s ahead / to starboard), heel (degrees, + down to starboard), pitch (degrees, + bow up),
    ///    twd / tws (true wind from, degrees; m/s), awa / aws (apparent wind off the bow, + from starboard; m/s),
    ///    rud (each rudder's angle, degrees, as the game's Rudder.currentAngle), rq (each rudder's turning push, kN·m, the
    ///    game's outAppliedForce), helm (the rudder the wheel asks for, degrees; null without a wheel), sl (each sail: how far
    ///    set and its sheets out, %, see <see cref="SailReadings"/>), ha (each sail's hinge angle), ts (time scale; 0 while the
    ///    game is paused), y / up (m above the sea's resting level; m/s rising), sea (the waves' height at her middle above
    ///    that level, m), wl (bilge, %), rail (how deep each rail place is under now, m, - when clear of the water), railp (the
    ///    deepest each has been in any frame since the last sample), who (where the player is: aboard, asleep aboard, elsewhere),
    ///    fps (frame rate since the last sample), slow (the longest frame in that time, ms).
    ///    Wave heights are as the game's splash zones read them, so a frame or more late; null while there is none.
    /// </summary>
    internal static class ShipRecorder
    {
        internal const float Every = 0.5f;
        private const float MostSkipped = 10f, HeaderEvery = 5f, SearchEvery = 1f;

        private static readonly RecorderPace _pace = new RecorderPace();
        private static float _headerIn, _lastWritten;
        private static string _header, _lastSignature;
        private static Transform _boat;
        private static Rigidbody _body;
        private static BoatDamage _damage;
        private static List<SailReadings> _sails = new List<SailReadings>();
        private static List<Rudder> _rudders = new List<Rudder>();
        private static List<GPButtonSteeringWheel> _wheels = new List<GPButtonSteeringWheel>();
        private static List<RailPlace> _rails = new List<RailPlace>();
        private static WaterSampler _middle;
        private static float? _seaAtMiddle;
        private static FrameMeter _frames;

        internal static void Reset()
        {
            _boat = null;
            _body = null;
            _header = null;
            _headerIn = 0f;
        }

        internal static void Tick()
        {
            _headerIn -= Time.unscaledDeltaTime;
            if (_headerIn <= 0f)
            {
                RefreshHeader();
                _headerIn = _boat ? HeaderEvery : SearchEvery;
            }
            if (!_boat || !_body)
                return;
            _frames.Add(Time.unscaledDeltaTime);
            // Every frame: a wave over the rail can come and go between two samples.
            if (Time.timeScale > 0f)
            {
                _seaAtMiddle = _middle.Height(_boat.position);
                foreach (var rail in _rails)
                    rail.Watch();
            }
            if (_pace.Due(Time.unscaledDeltaTime, Time.timeScale, Every))
                Sample();
        }

        private static void RefreshHeader()
        {
            Rigidbody body = Boats.Current();
            if (!body)
            {
                Reset();
                return;
            }

            var sails = SailReadings.Of(body);
            var rudders = body.GetComponentsInChildren<Rudder>().Where(r => r.shipRigidbody == body && r.isActiveAndEnabled).ToList();
            var zones = body.GetComponentsInChildren<WaveSplashZone>().Where(z => z.isActiveAndEnabled).ToList();
            // Without where they are, which can waver: that is only added when the header is written for another reason.
            string sailsJson = List(sails.Count, i => sails[i].Describe(i, null));
            string ruddersJson = List(rudders.Count, i =>
            {
                var hinge = rudders[i].GetComponent<HingeJoint>();
                return Json.Object().Int("i", i).Str("n", rudders[i].name).Num("power", rudders[i].rudderPower, 0).Num("max", hinge ? hinge.limits.max : 0f, 0);
            });
            string railsJson = List(zones.Count, i =>
            {
                Vector3 place = body.transform.InverseTransformPoint(zones[i].transform.position);
                return Json.Object().Int("i", i).Str("n", zones[i].name).Num("x", place.x, 1).Num("z", place.z, 1);
            });
            string all = sailsJson + ruddersJson + railsJson;
            if (body == _body && all == _header)
                return;

            _boat = body.transform;
            _body = body;
            _sails = sails;
            _rudders = rudders;
            _wheels = body.GetComponentsInChildren<GPButtonSteeringWheel>().Where(w => w.attachedRudder).ToList();
            _rails = zones.Select(z => new RailPlace(z)).ToList();
            _middle = new WaterSampler();
            _seaAtMiddle = null;
            _damage = body.GetComponent<BoatDamage>();
            _header = all;
            _lastSignature = null;
            _frames = default(FrameMeter);

            var saveable = body.GetComponent<SaveableObject>();
            var json = Json.Record("hdr", Measure.GameHours)
                .Int("v", 2).Str("box", Plugin.Version)
                .Str("wall", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ"))
                .Str("boat", Measure.Name(body));
            if (saveable) json.Int("id", saveable.sceneIndex); else json.Null("id");
            GameRecorder.Ship.Buffer.Write(json.Num("every", Every, 2)
                .Raw("sails", List(sails.Count, i => sails[i].Describe(i, body.transform))).Raw("rudders", ruddersJson).Raw("rails", railsJson).ToString(), true);
        }

        private static string List(int count, Func<int, Json> item) =>
            "[" + string.Join(",", Enumerable.Range(0, count).Select(i => item(i).ToString()).ToArray()) + "]";

        private static void Sample()
        {
            Transform boat = _boat;
            Vector3 forward = boat.forward, right = boat.right, velocity = _body.velocity;
            float heading = Measure.Heading(boat), heel = Measure.Heel(boat), turning = _body.angularVelocity.y * Mathf.Rad2Deg;
            Vector3 at = Measure.RealPosition(boat.position);

            Vector3 wind = Wind.currentWind;
            float twd = Measure.Compass(-wind), tws = Measure.Flat(wind);
            Vector3 apparent = wind - velocity;

            var rud = new StringBuilder("[");
            var rq = new StringBuilder("[");
            foreach (var r in _rudders)
            {
                Next(rud);
                Next(rq);
                Json.AppendNumber(rud, r ? r.currentAngle : float.NaN, 1);
                Json.AppendNumber(rq, r ? r.outAppliedForce / 1000f : float.NaN, 1);
            }
            string rudders = rud.Append(']').ToString();

            var wheel = _wheels.FirstOrDefault(w => w && w.isActiveAndEnabled);
            float? helm = wheel && wheel.gearRatio != 0f ? wheel.currentInput / wheel.gearRatio : (float?)null;

            var sl = new StringBuilder("[");
            var ha = new StringBuilder("[");
            foreach (var sail in _sails)
            {
                Next(sl);
                Next(ha);
                sail.Append(sl);
                Json.AppendNumber(ha, sail.Hinge ? sail.Hinge.angle : float.NaN, 1);
            }
            string sails = sl.Append(']').ToString(), hinges = ha.Append(']').ToString();
            string who = Boats.Aboard() == boat ? GameState.sleeping ? "asleep" : "aboard" : "elsewhere";

            float now = Time.realtimeSinceStartup;
            string signature = Measure.Number(at.x, 1) + Measure.Number(at.z, 1) + Measure.Number(heading, 1) + Measure.Number(heel, 0)
                + Measure.Number(turning, 1) + rudders + (helm.HasValue ? Measure.Number(helm.Value, 0) : "-") + sails + hinges
                + Measure.Number(twd, 0) + Measure.Number(tws, 0) + who + (Time.timeScale == 0f ? "paused" : "");
            if (signature == _lastSignature && now - _lastWritten < MostSkipped)
                return;
            _lastSignature = signature;
            _lastWritten = now;

            var rail = new StringBuilder("[");
            var peak = new StringBuilder("[");
            foreach (var place in _rails)
            {
                Next(rail);
                Next(peak);
                Json.AppendNumber(rail, place.Depth ?? float.NaN, 2);
                Json.AppendNumber(peak, place.Deepest ?? float.NaN, 2);
                place.Deepest = null;
            }
            float level = WaterSampler.SeaLevel;

            var json = Json.Record("m", Measure.GameHours)
                .Num("rt", now, 2)
                .Raw("pos", "[" + Measure.Number(at.x, 1) + "," + Measure.Number(at.z, 1) + "]")
                .Num("hdg", heading, 1).Num("rot", turning, 2)
                .Num("fwd", Vector3.Dot(velocity, new Vector3(forward.x, 0f, forward.z).normalized), 2)
                .Num("side", Vector3.Dot(velocity, new Vector3(right.x, 0f, right.z).normalized), 2)
                .Num("heel", heel, 1).Num("pitch", Measure.Pitch(boat), 1)
                .Num("twd", twd, 0).Num("tws", tws, 1)
                .Num("awa", Mathf.DeltaAngle(heading, Measure.Compass(-apparent)), 0).Num("aws", Measure.Flat(apparent), 1)
                .Raw("rud", rudders).Raw("rq", rq.Append(']').ToString())
                .Num("helm", helm ?? float.NaN, 1)
                .Raw("sl", sails).Raw("ha", hinges)
                .Num("ts", Time.timeScale, 1).Num("y", _body.position.y - level, 2).Num("up", velocity.y, 2)
                .Num("sea", _seaAtMiddle - level ?? float.NaN, 2)
                .Num("wl", _damage ? _damage.waterLevel * 100f : float.NaN, 2)
                .Raw("rail", rail.Append(']').ToString()).Raw("railp", peak.Append(']').ToString())
                .Str("who", who);
            _frames.Write(json);
            GameRecorder.Ship.Buffer.Write(json.ToString());
        }

        // A number that isn't one is written as null.
        private static void Next(StringBuilder list)
        {
            if (list.Length > 1)
                list.Append(',');
        }
    }
}
