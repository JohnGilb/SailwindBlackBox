using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// The height of the waves as drawn, from Crest, by the call the game's own splashes use (OceanHeight.GetHeight). It
    /// answers a frame or more late, so each thing followed across the water needs a sampler of its own.
    /// </summary>
    internal sealed class WaterSampler
    {
        private static readonly Type Helper = AccessTools.TypeByName("Crest.SampleHeightHelper");
        private static readonly MethodInfo GetHeight = Helper == null ? null
            : AccessTools.Method(AccessTools.TypeByName("OceanHeight"), "GetHeight", new[] { Helper, typeof(Vector3), typeof(float) });
        private static readonly Type Ocean = AccessTools.TypeByName("Crest.OceanRenderer");
        private static readonly PropertyInfo Instance = Ocean == null ? null : AccessTools.Property(Ocean, "Instance");
        private static readonly PropertyInfo Level = Ocean == null ? null : AccessTools.Property(Ocean, "SeaLevel");

        private object _helper;
        private float? _last;

        /// <summary>The water's height here now, or the last there was; null while there has been none.</summary>
        internal float? Height(Vector3 position)
        {
            if (GetHeight == null)
                return null;
            if (_helper == null)
                _helper = Activator.CreateInstance(Helper);
            float height = (float)GetHeight.Invoke(null, new object[] { _helper, position, 0.2f });
            if (height != 0f) // 0 is how it says that there is no answer yet.
                _last = height;
            return _last;
        }

        /// <summary>The height of the sea at rest.</summary>
        internal static float SeaLevel
        {
            get
            {
                object ocean = Instance?.GetValue(null, null);
                return ocean == null || Level == null ? 0f : (float)Level.GetValue(ocean, null);
            }
        }
    }

    /// <summary>A place on the rail where the game lets water in (its WaveSplashZone), and how deep under it has been.</summary>
    internal sealed class RailPlace
    {
        internal readonly WaveSplashZone Zone;
        private readonly WaterSampler _water = new WaterSampler();

        /// <summary>How deep it is under now (m, - when clear of the water); null while Crest has no answer.</summary>
        internal float? Depth;
        /// <summary>The deepest <see cref="Watch"/> has seen since this was last cleared.</summary>
        internal float? Deepest;

        internal RailPlace(WaveSplashZone zone)
        {
            Zone = zone;
        }

        /// <summary>Call every frame: a wave over the rail can come and go in a few.</summary>
        internal void Watch()
        {
            Depth = null;
            if (!Zone)
                return;
            // As WaveSplashZone.Update works out what to hand BoatDamage.Overflow.
            Vector3 at = Zone.transform.position;
            Depth = _water.Height(at) + Zone.verticalOffset - at.y;
            if (Depth.HasValue && !(Deepest >= Depth))
                Deepest = Depth;
        }
    }
}
