using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace BlackBox
{
    /// <summary>One sail as the ship recorder reads it: how far it is set, how far its sheets are out, and its angle.</summary>
    internal sealed class SailReadings
    {
        private readonly RopeController _reef, _mid, _left, _right;
        private readonly Sail _sail;

        internal readonly HingeJoint Hinge;
        internal readonly string Id, Name;

        private SailReadings(Mast mast, Sail sail, SailConnections ropes)
        {
            _sail = sail;
            Name = sail.sailName;
            Id = Measure.Name(mast) + " " + sail.sailName + " @" + sail.GetCurrentInstallHeight().ToString("F1", CultureInfo.InvariantCulture);
            Hinge = sail.GetComponent<HingeJoint>();
            _reef = ropes.reefController;
            // A square topsail turns with the sail below it, whose sheets are its own.
            var mirror = sail.GetComponent<SquareTopsailAngleMirror>();
            for (int i = 0; i < 8 && mirror && mirror.sailBelow && mirror.sailBelow.GetComponent<SailConnections>(); i++)
            {
                ropes = mirror.sailBelow.GetComponent<SailConnections>();
                mirror = mirror.sailBelow.GetComponent<SquareTopsailAngleMirror>();
            }
            _mid = ropes.angleControllerMid;
            _left = ropes.angleControllerLeft;
            _right = ropes.angleControllerRight;
        }

        internal static List<SailReadings> Of(Rigidbody body)
        {
            var found = new List<SailReadings>();
            var refs = body.GetComponent<BoatRefs>();
            if (!refs || refs.masts == null)
                return found;
            foreach (var mast in refs.masts)
            {
                if (!mast || mast.sails == null)
                    continue;
                foreach (var hung in mast.sails)
                {
                    var sail = hung ? hung.GetComponent<Sail>() : null;
                    var ropes = hung ? hung.GetComponent<SailConnections>() : null;
                    if (sail && ropes)
                        found.Add(new SailReadings(mast, sail, ropes));
                }
            }
            return found;
        }

        /// <summary>
        /// The sail as the header has it: cat (the game's category), rig ("square", "jib" with a sheet on each side, or
        /// "single" with one sheet), area (m²), amp (the game's force multiplier), ue (upwindEfficiency), h (height up the
        /// mast), rev (its reefing rope works backwards), min and max (how far it can swing, degrees), close (how close its
        /// sheet can haul it, degrees; for a jib and some single sails), sheet (which way a single sheet limits it: both,
        /// max or min), at ([starboard, up, forward] on the boat, m).
        /// </summary>
        internal Json Describe(int number, Transform boat)
        {
            var jib = (_left ? _left : _right) as RopeControllerSailAngleJib;
            var single = _mid as RopeControllerSailAngle;
            var json = Json.Object().Int("i", number).Str("id", Id).Str("n", Name).Str("cat", _sail.category.ToString())
                .Str("rig", _mid ? "single" : jib ? "jib" : "square")
                .Num("area", _sail.sailArea, 1).Num("amp", _sail.sailAmplifier, 2).Num("ue", _sail.upwindEfficiency, 3)
                .Num("h", _sail.GetCurrentInstallHeight(), 1).Bool("rev", _reef is RopeControllerSailReef reef && reef.reverseReefing)
                .Num("min", _sail.minAngle, 1).Num("max", _sail.maxAngle, 1);
            if (jib)
                json.Num("close", jib.closestAngle, 1);
            if (single)
            {
                if (single.limitBoth)
                    json.Num("close", single.limitBothClosestAngle, 1);
                json.Str("sheet", single.limitBoth ? "both" : single.limitMax ? "max" : "min");
            }
            if (boat)
                json.Raw("at", Measure.Vector(boat.InverseTransformPoint(_sail.transform.position), 1));
            return json;
        }

        /// <summary>[set, sheet] or [set, port sheet, starboard sheet], in %.</summary>
        internal void Append(StringBuilder sb)
        {
            sb.Append('[');
            float set = _reef ? _reef.currentLength : float.NaN;
            if (_reef is RopeControllerSailReef reef && reef.reverseReefing)
                set = 1f - set;
            Json.AppendNumber(sb, set * 100f, 0);
            foreach (var sheet in _mid ? new[] { _mid } : new[] { _left, _right })
            {
                sb.Append(',');
                Json.AppendNumber(sb, sheet ? sheet.currentLength * 100f : float.NaN, 0);
            }
            sb.Append(']');
        }
    }
}
