// Black Box client, API version 1. https://github.com/JohnGilb/SailwindBlackBox
// Copy this file into your mod, as it is. It needs no reference to BlackBox.dll: when Black Box is installed your
// records go into its problem reports, and when it isn't every call here does nothing.
//
// So that Black Box is loaded before your mod, add this to your plugin class:
//     [BepInDependency("com.johngilb.blackbox", BepInDependency.DependencyFlags.SoftDependency)]
//
// Call BlackBoxClient.Register in Awake or later. MIT License, Copyright (c) 2026 JohnGilb.

using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;

namespace BlackBoxReports
{
    /// <summary>Finds Black Box. See <see cref="Mod"/> for what can be recorded.</summary>
    internal static class BlackBoxClient
    {
        /// <summary>This mod's part of the problem reports. Never null, whether or not Black Box is installed.</summary>
        /// <param name="modGuid">Your BepInEx GUID.</param>
        internal static Mod Register(string modGuid)
        {
            return Register(modGuid, "BlackBox");
        }

        internal static Mod Register(string modGuid, string assemblyName)
        {
            try
            {
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if (assembly.GetName().Name != assemblyName)
                        continue;
                    Type reports = assembly.GetType("BlackBox.Reports");
                    if (reports != null)
                        return new Mod(reports.GetMethod("Register").Invoke(null, new object[] { modGuid }), reports);
                }
            }
            catch (Exception)
            {
                // A Black Box this file doesn't know: as if there were none.
            }
            return new Mod(null, null);
        }

        /// <summary>Your mod's records. Safe from any thread.</summary>
        internal sealed class Mod
        {
            private readonly object _mod;
            private readonly Type _reports;

            internal Mod(object mod, Type reports)
            {
                _mod = mod;
                _reports = reports;
            }

            /// <summary>Whether Black Box is installed.</summary>
            internal bool Installed
            {
                get { return _mod != null; }
            }

            /// <summary>
            /// A buffer in memory to write lines to; the newest are kept, up to its size, and go into every report. The
            /// same name gives the same buffer. Keep the result: asking for it is slower than writing to it.
            /// </summary>
            /// <param name="fileName">Its name in the report, such as "activity.txt".</param>
            /// <param name="maxMegabytes">The most memory it may take.</param>
            /// <param name="timestamps">Put the local time in front of each line. Leave off for JSON.</param>
            internal Buffer Buffer(string fileName, double maxMegabytes = 2, bool timestamps = false)
            {
                return new Buffer(Call("Buffer", fileName, maxMegabytes, timestamps));
            }

            /// <summary>
            /// A text file made when a report is written, on the main thread. The same name replaces it, null removes it.
            /// </summary>
            /// <param name="inSessions">Also make it whenever the game saves or quits, so that reports on an earlier
            /// session have it.</param>
            internal void AddFile(string fileName, Func<string> content, bool inSessions = false)
            {
                Call("AddFile", fileName, content, inSessions);
            }

            /// <summary>As AddFile, for anything but text.</summary>
            internal void AddBinaryFile(string fileName, Func<byte[]> content, bool inSessions = false)
            {
                Call("AddBinaryFile", fileName, content, inSessions);
            }

            /// <summary>A few lines for the report's summary.txt. One per mod.</summary>
            internal void AddSummary(Func<string> lines)
            {
                Call("AddSummary", lines);
            }

            /// <summary>Called just before a report is gathered, with the player's note or null. One per mod.</summary>
            internal void OnReport(Action<string> callback)
            {
                Call("OnReport", callback);
            }

            /// <summary>
            /// Puts your mod's settings in its reports, which players may post in public. Leave out any entry that
            /// holds a token, password or address by naming it, as "Key" or "Section.Key".
            /// </summary>
            internal void IncludeConfig(ConfigFile config, params string[] except)
            {
                Call("IncludeConfig", config, except);
            }

            /// <summary>A line in the report's log.txt, among every mod's, to say when something happened.</summary>
            internal void Mark(string text)
            {
                Call("Mark", text);
            }

            /// <summary>
            /// Opens the report window, for a button of your own. Main thread only. False without Black Box, or while a
            /// game is loading.
            /// </summary>
            internal bool OpenWindow()
            {
                try
                {
                    return _mod != null && (bool)_reports.GetMethod("OpenWindow").Invoke(null, null);
                }
                catch (Exception)
                {
                    return false;
                }
            }

            private object Call(string method, params object[] arguments)
            {
                if (_mod == null)
                    return null;
                try
                {
                    return _mod.GetType().GetMethod(method).Invoke(_mod, arguments);
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        /// <summary>A buffer to write lines to, from any thread.</summary>
        internal sealed class Buffer
        {
            private readonly Action<string, bool> _write;
            private readonly Func<bool> _enabled;
            private readonly Action _clear;
            private readonly Func<long> _size;
            private readonly Func<List<string>> _lines;

            internal Buffer(object buffer)
            {
                if (buffer == null)
                    return;
                try
                {
                    // Delegates, as writing may happen every frame and Invoke is slow.
                    Type type = buffer.GetType();
                    _write = (Action<string, bool>)Delegate.CreateDelegate(typeof(Action<string, bool>), buffer, type.GetMethod("Write"));
                    _enabled = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), buffer, type.GetProperty("Enabled").GetGetMethod());
                    _clear = (Action)Delegate.CreateDelegate(typeof(Action), buffer, type.GetMethod("Clear"));
                    _size = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>), buffer, type.GetProperty("Size").GetGetMethod());
                    _lines = (Func<List<string>>)Delegate.CreateDelegate(typeof(Func<List<string>>), buffer, type.GetMethod("Lines"));
                }
                catch (Exception)
                {
                    _write = null;
                    _enabled = null;
                    _clear = null;
                    _size = null;
                    _lines = null;
                }
            }

            /// <summary>False when nothing written is kept. Check it before building a line that is costly to build.</summary>
            internal bool Enabled
            {
                get { return _enabled != null && _enabled(); }
            }

            /// <summary>The memory it holds now, in bytes.</summary>
            internal long Size
            {
                get { return _size == null ? 0 : _size(); }
            }

            /// <summary>A copy of the lines it holds now, oldest first. Slow for a full buffer: for tests and tools.</summary>
            internal List<string> Lines()
            {
                return _lines == null ? new List<string>() : _lines();
            }

            /// <summary>Adds a line; the oldest go when there is no more room.</summary>
            /// <param name="header">For a line the others can't be read without: the last one is never lost.</param>
            internal void Write(string line, bool header = false)
            {
                if (_write != null)
                    _write(line, header);
            }

            /// <summary>Forgets everything written so far.</summary>
            internal void Clear()
            {
                if (_clear != null)
                    _clear();
            }
        }
    }
}
