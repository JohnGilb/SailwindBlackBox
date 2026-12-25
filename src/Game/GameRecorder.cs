using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// What Black Box records of the game itself, with or without other mods. In a report under game/:
    ///  - ship.jsonl: the ship's motion, sails, rudders and water twice a second (<see cref="ShipRecorder"/>);
    ///  - sleep.jsonl: every frame and physics step while the player sleeps aboard (<see cref="SleepRecorder"/>);
    ///  - player.jsonl: where the player is, their needs and the frame rate (<see cref="PlayerRecorder"/>);
    ///  - events.jsonl: what changed and when: boarding, picking up, saving, stutters (<see cref="EventRecorder"/>);
    ///  - state.txt: the machine, the game's settings, the player's ships and cargo at that moment (<see cref="GameSnapshot"/>).
    /// All of it only reads the game, and none of it counts towards the room other mods have.
    ///
    /// Each recorder stands alone. The game's types are only reached from inside <see cref="Part.Run"/>, so when an update
    /// takes one away, that recorder stops and the rest go on.
    /// </summary>
    internal static class GameRecorder
    {
        internal const string Folder = "game";

        internal sealed class Part
        {
            private const int MostFailures = 5;
            private const float RetryAfter = 10f, Forgiven = 300f;

            private readonly string _name;
            private readonly Action _tick, _reset;
            private int _failures, _all;
            private float _retryAt, _failedAt;
            private bool _on;

            internal readonly ReportBuffer Buffer;

            internal Part(string name, Action tick, Action reset)
            {
                _name = name;
                _tick = tick;
                _reset = reset;
                Buffer = Files.Buffer(name + ".jsonl", 0);
            }

            internal bool Stopped => _failures >= MostFailures;

            internal void Run(float now)
            {
                if (!Buffer.Enabled || Stopped)
                {
                    if (_on)
                        Reset();
                    return;
                }
                if (now < _retryAt)
                    return;
                _on = true;
                // Stopping is for what is broken, not for a few glitches hours apart.
                if (_failures > 0 && now - _failedAt >= Forgiven)
                    _failures = 0;
                try
                {
                    _tick();
                }
                catch (Exception e)
                {
                    Failed(e, now);
                }
            }

            /// <summary>
            /// Starts afresh a little later, and gives up after a few times with less than <see cref="Forgiven"/> seconds
            /// between them. The log has the first of each such run, and the end of it.
            /// </summary>
            internal void Failed(Exception e, float now)
            {
                if (_failures++ == 0)
                    Plugin.Warn("The recording of " + _name + " failed: " + e);
                _all++;
                if (Stopped)
                    Plugin.Warn("The recording of " + _name + " keeps failing, and has stopped for this session.");
                _failedAt = now;
                _retryAt = now + RetryAfter;
                Reset();
            }

            private void Reset()
            {
                _on = false;
                try { _reset(); }
                catch { } // Whatever it holds is gone too.
            }

            internal string Status => _name + (Stopped ? " stopped after errors" : !Buffer.Enabled ? " off"
                : " " + (Buffer.Size + 1023) / 1024 + " KB" + (_all > 0 ? " (" + _all + " errors)" : ""));
        }

        internal static readonly ModReport Files = new ModReport(Folder, new MemoryBudget(long.MaxValue));

        // Lambdas, so that a recorder's type is first loaded where a failure is caught.
        internal static readonly Part Ship = new Part("ship", () => ShipRecorder.Tick(), () => ShipRecorder.Reset());
        internal static readonly Part Sleep = new Part("sleep", () => SleepRecorder.Tick(), () => SleepRecorder.Reset());
        internal static readonly Part Player = new Part("player", () => PlayerRecorder.Tick(), () => PlayerRecorder.Reset());
        internal static readonly Part Events = new Part("events", () => EventRecorder.Tick(), () => EventRecorder.Reset());
        private static readonly Part[] Parts = { Ship, Sleep, Player, Events };

        /// <summary>True while a sleep is being recorded, for the patches, which run for every boat in every step.</summary>
        internal static bool RecordingSleep;

        internal static void Start() => Files.AddFile("state.txt", () => GameSnapshot.Text(), inSessions: true);

        internal static void Limit(Part part, int megabytes) => part.Buffer.Ring.Capacity = megabytes * Recorder.Megabyte;

        /// <summary>Called every frame.</summary>
        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            foreach (var part in Parts)
                part.Run(now);
        }

        /// <summary>Notes something the recorders can't see by looking.</summary>
        internal static void Event(string what, string detail)
        {
            if (!Events.Buffer.Enabled || Events.Stopped)
                return;
            try { EventRecorder.Write(what, detail); }
            catch (Exception e) { Events.Failed(e, Time.realtimeSinceStartup); }
        }

        internal static string Status => string.Join(", ", Parts.Select(p => p.Status).ToArray());
    }
}
