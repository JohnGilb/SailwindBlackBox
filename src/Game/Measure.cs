using System.Text;
using UnityEngine;

namespace BlackBox
{
    /// <summary>Readings the recorders share.</summary>
    internal static class Measure
    {
        /// <summary>Game time in hours since the first day began.</summary>
        internal static double GameHours => GameState.day * 24.0 + (Sun.sun != null ? Sun.sun.globalTime : 0f);

        /// <summary>A place in the world, whatever the game has moved the world by to keep the player near its middle.</summary>
        internal static Vector3 RealPosition(Vector3 position) =>
            FloatingOriginManager.instance != null ? FloatingOriginManager.instance.ShiftingPosToRealPos(position) : position;

        internal static float Heading(Transform t) => Compass(t.forward);

        /// <summary>Degrees from vertical, + down to starboard.</summary>
        internal static float Heel(Transform t) => Mathf.Asin(Mathf.Clamp(-t.right.y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>Degrees, + bow up.</summary>
        internal static float Pitch(Transform t) => Mathf.Asin(Mathf.Clamp(t.forward.y, -1f, 1f)) * Mathf.Rad2Deg;

        /// <summary>The way a vector points, 0 to 360.</summary>
        internal static float Compass(Vector3 v) => Mathf.Repeat(Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg, 360f);

        internal static float Flat(Vector3 v) => new Vector3(v.x, 0f, v.z).magnitude;

        internal static string Vector(Vector3 v, int decimals)
        {
            var sb = new StringBuilder("[");
            Json.AppendNumber(sb, v.x, decimals); sb.Append(',');
            Json.AppendNumber(sb, v.y, decimals); sb.Append(',');
            Json.AppendNumber(sb, v.z, decimals);
            return sb.Append(']').ToString();
        }

        internal static string Number(float value, int decimals)
        {
            var sb = new StringBuilder();
            Json.AppendNumber(sb, value, decimals);
            return sb.ToString();
        }

        /// <summary>What Unity calls an object, without what it adds to copies.</summary>
        internal static string Name(Object o) => o ? o.name.Replace("(Clone)", "").Trim() : null;
    }

    /// <summary>The frame rate since it was last read.</summary>
    internal struct FrameMeter
    {
        private int _frames;
        private float _seconds, _longest;

        /// <summary>Call every frame.</summary>
        internal void Add(float seconds)
        {
            _frames++;
            _seconds += seconds;
            if (seconds > _longest)
                _longest = seconds;
        }

        /// <summary>Adds "fps" and "slow" (the longest frame, ms), and starts again.</summary>
        internal void Write(Json json)
        {
            json.Num("fps", _seconds > 0f ? _frames / _seconds : 0f, 1).Num("slow", _longest * 1000f, 0);
            this = default(FrameMeter);
        }
    }
}
