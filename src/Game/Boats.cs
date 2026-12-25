using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BlackBox
{
    /// <summary>Finds the player's ship.</summary>
    internal static class Boats
    {
        private const float SearchEvery = 30f;
        private static float _nextSearch;

        /// <summary>The boat the player is aboard, or was last; ashore after loading a game, the nearest of their own. Null when there is none.</summary>
        internal static Rigidbody Current()
        {
            Transform boat = GameState.currentBoat ? GameState.currentBoat : GameState.lastBoat ? GameState.lastBoat : GameState.lastOwnedBoat;
            if (!boat && GameState.playing && Time.realtimeSinceStartup >= _nextSearch && Camera.main)
            {
                _nextSearch = Time.realtimeSinceStartup + SearchEvery; // It looks through the whole scene.
                Vector3 player = Camera.main.transform.position;
                boat = Owned().OrderBy(b => (b.position - player).sqrMagnitude).FirstOrDefault();
                _found = boat;
            }
            if (!boat)
                boat = GameState.playing ? _found : null;
            return boat ? boat.GetComponentInParent<Rigidbody>() : null;
        }

        private static Transform _found;

        internal static IEnumerable<Transform> Owned() => Object.FindObjectsOfType<PurchasableBoat>()
            .Where(b => !b.isHouse && b.isPurchased()).Select(b => b.transform);

        /// <summary>The boat the player stands on now, if any.</summary>
        internal static Transform Aboard() => GameState.currentBoat ? GameState.currentBoat.parent ? GameState.currentBoat.parent : GameState.currentBoat : null;
    }
}
