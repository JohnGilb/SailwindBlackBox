using System;
using System.Collections.Generic;
using System.Linq;

namespace BlackBox
{
    /// <summary>
    /// Where other mods start. Everything a mod logs through BepInEx is recorded without any of this; register to
    /// record more than belongs in a log, or to add files to a report when the player makes one.
    /// Mods that should also work without Black Box copy client/BlackBoxClient.cs in place of using this directly.
    /// </summary>
    public static class Reports
    {
        /// <summary>Goes up when something changes for existing callers. Within one number, things are only added.</summary>
        public const int ApiVersion = 1;

        private static readonly Dictionary<string, ModReport> Mods = new Dictionary<string, ModReport>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// This mod's part of the reports. Asking again with the same id gives the same one, buffers and all, so a mod
        /// that is reloaded carries on where it was.
        /// </summary>
        /// <param name="modGuid">The mod's BepInEx GUID. Its files go in mods/GUID/ in the zip.</param>
        public static ModReport Register(string modGuid)
        {
            string id = Names.Folder(modGuid);
            lock (Mods)
            {
                if (!Mods.TryGetValue(id, out var mod))
                    Mods[id] = mod = new ModReport(id, new MemoryBudget(Recorder.PerModBytes, Recorder.ModBudget));
                return mod;
            }
        }

        /// <summary>
        /// Opens the report window, as the hotkey does, for a mod that has a button of its own for it. Main thread only.
        /// False if it can't be shown now, which is while a game is loading.
        /// </summary>
        public static bool OpenWindow() => Opener != null && Opener();

        internal static Func<bool> Opener;

        internal static List<ModReport> All()
        {
            lock (Mods)
                return Mods.Values.OrderBy(m => m.Id, StringComparer.OrdinalIgnoreCase).ToList();
        }

        internal static void Forget()
        {
            lock (Mods)
                Mods.Clear();
        }
    }
}
