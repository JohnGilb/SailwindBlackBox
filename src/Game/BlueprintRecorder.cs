using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// Takes the blueprint (<see cref="BlueprintData"/>) of the player's ship when they change boat, and when her parts
    /// change or she leaves a shipyard: at once, and again a little later, as some parts and other mods' additions arrive
    /// after the boat. The player's other boats are taken once each, when first near. Opening the report window has it take
    /// her afresh, so that it is ready by the time the report is written.
    ///
    /// It costs the game about <see cref="Slice"/> ms a frame for a second or so; another thread does the writing out.
    /// </summary>
    internal static class BlueprintRecorder
    {
        private const double Slice = 1;
        private const float CheckEvery = 1f, FirstLook = 1f, SecondLook = 15f, Fresh = 60f, OthersEvery = 10f, Near = 1000f;

        private static BlueprintStore Store => GameRecorder.BlueprintPart.Store;

        private static readonly HashSet<Transform> _others = new HashSet<Transform>();
        private static BlueprintReader _reader;
        private static Action<BlueprintStore.Entry> _read;
        private static Transform _boat;
        private static string _parts, _reason;
        private static float _next, _nextOthers, _since, _taken;
        private static int _looks;
        private static bool _yard, _asked;
        private static BlueprintStore.Entry _first;

        internal static void Reset()
        {
            _reader = null;
            _boat = null;
            _first = null;
            _asked = false;
            _next = 0f;
            _others.Clear();
        }

        /// <summary>The player may be about to write a report.</summary>
        internal static void Ask() => _asked = true;

        internal static void Tick()
        {
            if (_reader != null)
            {
                if (_reader.Step(Slice))
                    Keep();
                return;
            }
            float now = Time.realtimeSinceStartup;
            if (now < _next && !_asked)
                return;
            _next = now + CheckEvery;
            if (!GameState.playing || GameState.currentlyLoading)
                return;
            // She is being changed. Look when she is out.
            if (GameState.currentShipyard)
            {
                _yard = true;
                _boat = null;
                return;
            }
            var body = Boats.Current();
            if (!body)
                return;

            string parts = Parts(body);
            if (body.transform != _boat || parts != _parts)
            {
                _reason = _yard ? "left the shipyard" : body.transform == _boat ? "parts changed" : "boarded";
                _yard = false;
                _boat = body.transform;
                _parts = parts;
                _since = now;
                _looks = 0;
                _first = null;
            }
            if (_looks == 0 && now - _since >= FirstLook)
            {
                _looks = 1;
                Begin(_boat, _reason, entry => _first = entry);
            }
            else if (_looks == 1 && now - _since >= SecondLook)
            {
                _looks = 2;
                Begin(_boat, _reason, entry =>
                {
                    // Something arrived in between: the first was of a boat half made.
                    if (_first != null && _first.Hash != entry.Hash)
                        Store.Remove(_first);
                    _first = null;
                });
            }
            else if (_asked)
            {
                _asked = false;
                if (now - _taken > FirstLook)
                    Begin(_boat, "report", null);
            }
            else if (_looks == 2 && now >= _nextOthers)
            {
                _nextOthers = now + OthersEvery;
                LookForOthers();
            }
        }

        private static void Begin(Transform boat, string reason, Action<BlueprintStore.Entry> read)
        {
            _reader = new BlueprintReader(boat, reason);
            _read = read;
            if (boat == _boat)
                _taken = Time.realtimeSinceStartup;
        }

        private static void Keep()
        {
            var data = _reader.Result;
            var read = _read;
            _reader = null;
            if (data == null)
                return;
            var entry = Store.Add(data);
            read?.Invoke(entry);
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { Store.Finish(entry); }
                catch (Exception e)
                {
                    Store.Remove(entry);
                    Plugin.Warn("A blueprint of " + entry.Boat + " could not be written: " + e);
                }
            });
        }

        /// <summary>For a report: what is held, with the player's ship as she is now, read at once if that hasn't been done.</summary>
        internal static void AddTo(Package package, bool fresh)
        {
            if (fresh && Store.Limit > 0 && !GameRecorder.Blueprints.Stopped && GameState.playing && !GameState.currentlyLoading)
            {
                Complete();
                var body = Boats.Current();
                if (body && (body.transform != _boat || Time.realtimeSinceStartup - _taken > Fresh))
                {
                    Begin(body.transform, "report", null);
                    if (body.transform == _boat)
                        _taken = Time.realtimeSinceStartup;
                    Complete();
                }
                _asked = false;
            }
            foreach (var entry in Store.Snapshot())
                package.AddGzip(GameRecorder.Folder + "/" + entry.FileName, entry.Gzip);
        }

        private static void Complete()
        {
            if (_reader == null)
                return;
            _reader.Step(double.MaxValue);
            Keep();
        }

        private static void LookForOthers()
        {
            if (!SaveLoadManager.instance || !Camera.main)
                return;
            Vector3 player = Camera.main.transform.position;
            foreach (var saved in SaveLoadManager.instance.GetCurrentObjects())
            {
                if (!saved || saved.transform == _boat || _others.Contains(saved.transform)
                    || (saved.transform.position - player).sqrMagnitude > Near * Near)
                    continue;
                var boat = saved.GetComponent<PurchasableBoat>();
                if (!boat || boat.isHouse || !boat.isPurchased())
                    continue;
                _others.Add(saved.transform);
                Begin(saved.transform, "own boat nearby", null);
                return;
            }
        }

        // The game switches between the options of each part without a word.
        private static string Parts(Rigidbody body)
        {
            var custom = body.GetComponent<BoatCustomParts>();
            if (!custom || custom.availableParts == null)
                return "";
            var sb = new System.Text.StringBuilder(custom.availableParts.Count * 3);
            foreach (var part in custom.availableParts)
                sb.Append(part.activeOption).Append(',');
            return sb.ToString();
        }
    }
}
