using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// What happened, and when: a handful of the game's states, looked at a few times a second and written when they
    /// change, and jumps and stutters, looked for in every frame.
    ///
    /// Records, one JSON object a line, all "e": g (game hours), t (local time, as in log.txt), rt (real seconds), e (what),
    /// v (what it is now), was (what it was before, for a state). The states are in <see cref="States"/>; besides those:
    ///  - "saved", "loaded": v is the file; "recovery": the game takes the player back to port, and why;
    ///  - "stutter": a frame of over <see cref="Stutter"/> seconds, in ms;
    ///  - "ship jumped", "player jumped": more than <see cref="Jump"/> m further in one frame than their speed explains.
    /// </summary>
    internal static class EventRecorder
    {
        private const float Every = 0.2f, Stutter = 0.25f, Jump = 5f;

        private sealed class State
        {
            public string Name, Last;
            public Func<string> Read;
            public bool Known, Failed;
        }

        // Each is read apart, so one that an update of the game breaks costs only itself.
        private static readonly List<State> States = new List<State>
        {
            Watch("screen", () => GameState.currentlyLoading ? "loading" : GameState.playing ? "playing" : "main menu"),
            Watch("time scale", () => Time.timeScale == 0f ? "paused" : Measure.Number(Time.timeScale, 1)),
            Watch("day", () => GameState.day.ToString()),
            Watch("aboard", () => Measure.Name(Boats.Aboard())),
            Watch("last own boat", () => Measure.Name(GameState.lastOwnedBoat)),
            Watch("in bed", () => Measure.Name(GameState.inBed)),
            Watch("asleep", () => GameState.sleeping ? GameState.sleepingInTavern ? "in a tavern" : GameState.eyesFullyClosed ? "eyes closed" : "falling asleep" : null),
            Watch("swimming", () => PlayerSwimming.swimming ? "yes" : null),
            Watch("in house", () => Measure.Name(GameState.currentHouse)),
            Watch("shipyard", () => Measure.Name(GameState.currentShipyard)),
            Watch("menu open", () => GameState.inCursorMenu || GameState.inPortMissionList ? "yes" : null),
            Watch("holding", Holding),
            Watch("using", Using),
            Watch("port", () => GameState.lastVisitedPort ? GameState.lastVisitedPort.GetPortName() : null),
            Watch("money", () => PlayerGold.currency == null ? null : string.Join(" ", PlayerGold.currency.Select((n, i) => PlayerGold.GetCurrencySymbol(i) + n).ToArray())),
            Watch("missions", () => PlayerMissions.missions == null ? null
                : string.Join("; ", PlayerMissions.missions.Where(m => m != null).Select(m => m.missionName + " x" + m.goodCount).ToArray())),
            Watch("reputation", () => string.Join(" ", PlayerReputation.GetSaveData().Select(r => r.ToString()).ToArray())),
            Watch("weather", () => WeatherStorms.instance && WeatherStorms.instance.outCurrentWeather != "" ? WeatherStorms.instance.outCurrentWeather : null),
            Watch("region", () => RegionBlender.instance
                ? Measure.Name((Region)AccessTools.Field(typeof(RegionBlender), "currentTargetRegion").GetValue(RegionBlender.instance)) : null),
            Watch("anchor", () => Ropes() && Ropes().anchor ? Ropes().anchor.IsSet() ? "holding" : "not holding" : null),
            Watch("mooring ropes", () => Ropes() ? Ropes().ropes.Count(r => r && r.IsMoored()).ToString() : null),
            Watch("helm locked", () =>
            {
                var wheel = _body ? _body.GetComponentInChildren<GPButtonSteeringWheel>() : null;
                return wheel ? AccessTools.Field(typeof(GPButtonSteeringWheel), "locked").GetValue(wheel).ToString() : null;
            }),
            // Wear is slow; a knock is a step.
            Watch("hull damage %", () => Damage() ? Mathf.Floor(Damage().hullDamage * 100f).ToString("0") : null),
            Watch("sunk", () => Damage() && Damage().sunk ? "yes" : null),
            // The game's own monitor puts a ship back when her physics go wild.
            Watch("physics put back", () =>
            {
                var monitor = _body ? _body.GetComponent<RigidbodySafetyMonitor>() : null;
                return monitor ? monitor.recoveryCount.ToString() : null;
            }),
        };

        private static float _next;
        private static Rigidbody _body;
        private static GoPointer _pointer;
        private static bool _hadShip, _hadPlayer;
        private static Rigidbody _shipBefore;
        private static Vector3 _shipAt, _playerAt, _offset;
        private static int _settle;

        internal static void Reset()
        {
            _hadShip = _hadPlayer = false;
            _body = null;
        }

        internal static void Tick()
        {
            if (GameState.playing && Time.unscaledDeltaTime > Stutter)
                Write("stutter", (Time.unscaledDeltaTime * 1000f).ToString("0") + " ms");
            LookForJumps();
            if (Time.realtimeSinceStartup < _next)
                return;
            _next = Time.realtimeSinceStartup + Every;
            _body = Boats.Current();
            foreach (var state in States)
                if (!state.Failed)
                    Look(state);
        }

        private static void Look(State state)
        {
            string now;
            try
            {
                now = state.Read();
            }
            catch (Exception e)
            {
                // Many of these are null for a while as a game loads.
                if (GameState.currentlyLoading || !GameState.playing)
                    return;
                state.Failed = true;
                Write("can't read", state.Name + ": " + e.Message);
                return;
            }
            if (state.Known && now == state.Last || !state.Known && now == null)
                return;
            GameRecorder.Events.Buffer.Write(Record(state.Name).Str("v", now).Str("was", state.Last).ToString());
            state.Last = now;
            state.Known = true;
        }

        // In real positions, which the game's shifts of the world leave alone but for the frames around one.
        private static void LookForJumps()
        {
            Vector3 offset = FloatingOriginManager.instance ? FloatingOriginManager.instance.outCurrentOffset : Vector3.zero;
            if (offset != _offset || GameState.currentlyLoading || !GameState.playing)
                _settle = 5;
            _offset = offset;
            if (_settle > 0)
            {
                _settle--;
                _hadShip = _hadPlayer = false;
                return;
            }

            if (_body)
            {
                Vector3 at = Measure.RealPosition(_body.position);
                if (_hadShip && _shipBefore == _body)
                    Compare("ship jumped", _shipAt, at, _body.velocity.magnitude);
                _shipAt = at;
                _shipBefore = _body;
            }
            _hadShip = _body;

            var camera = Camera.main;
            if (camera)
            {
                Vector3 at = Measure.RealPosition(camera.transform.position);
                if (_hadPlayer)
                    Compare("player jumped", _playerAt, at, _body ? _body.velocity.magnitude + 10f : 10f);
                _playerAt = at;
            }
            _hadPlayer = camera;
        }

        private static void Compare(string what, Vector3 before, Vector3 now, float speed)
        {
            float moved = (now - before).magnitude;
            if (moved > Jump + speed * Time.deltaTime * 2f)
                Write(what, moved.ToString("0.0", CultureInfo.InvariantCulture) + " m, from " + Measure.Vector(before, 1) + " to " + Measure.Vector(now, 1));
        }

        private static State Watch(string name, Func<string> read) => new State { Name = name, Read = read };

        private static BoatMooringRopes Ropes() => _body ? _body.GetComponent<BoatMooringRopes>() : null;

        private static BoatDamage Damage() => _body ? _body.GetComponent<BoatDamage>() : null;

        private static GoPointer Pointer()
        {
            if (!_pointer && GameState.playing)
                _pointer = UnityEngine.Object.FindObjectsOfType<GoPointer>().FirstOrDefault(p => p.type == GoPointer.PointerType.crosshairMouse);
            return _pointer;
        }

        private static string Holding()
        {
            var item = Pointer() ? Pointer().GetHeldItem() : null;
            return item is ShipItem named ? named.name : Measure.Name(item);
        }

        private static string Using()
        {
            if (!Pointer())
                return null;
            var button = (GoPointerButton)AccessTools.Field(typeof(GoPointer), "stickyClickedButton").GetValue(Pointer());
            if (!button)
                button = (GoPointerButton)AccessTools.Field(typeof(GoPointer), "clickedButton").GetValue(Pointer());
            return button ? Measure.Name(button) + " (" + button.GetType().Name + ")" : null;
        }

        private static Json Record(string what) => Json.Record("e", Measure.GameHours)
            .Str("t", DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Num("rt", Time.realtimeSinceStartup, 2).Str("e", what);

        internal static void Write(string what, string detail) => GameRecorder.Events.Buffer.Write(Record(what).Str("v", detail).ToString());
    }
}
