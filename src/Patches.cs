using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace BlackBox
{
    /// <summary>Finds the game's menu, to know when its settings are open: paused, or from the main menu.</summary>
    [HarmonyPatch(typeof(StartMenu), "Start")]
    internal static class MenuPatch
    {
        private static GameObject _settings, _start;

        internal static bool SettingsOpen => _settings && _settings.activeInHierarchy;

        /// <summary>At the main menu's first page: not in its settings, nor choosing a save.</summary>
        internal static bool AtMainMenu => _start && _start.activeInHierarchy && !GameState.playing && !GameState.currentlyLoading;

        private static void Postfix(GameObject ___settingsUI, GameObject ___startUI)
        {
            _settings = ___settingsUI;
            _start = ___startUI;
        }
    }

    /// <summary>Escape closes our window (it sees to that itself), and must not open or close the menu as well.</summary>
    [HarmonyPatch(typeof(StartMenu), "LateUpdate")]
    internal static class EscapePatch
    {
        private static bool Prefix() => !ReportWindow.TakesEscape;
    }

    /// <summary>While the note is typed, its letters must not move the player or pick things up.</summary>
    [HarmonyPatch]
    internal static class GameKeysPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[] { nameof(GameInput.GetKey), nameof(GameInput.GetKeyDown), nameof(GameInput.GetKeyUp) })
                yield return AccessTools.Method(typeof(GameInput), name, new[] { typeof(InputName) });
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref bool __result) => __result &= !ReportWindow.Typing;
    }

    /// <summary>The keys for the inventory's slots, which the game reads in another way.</summary>
    [HarmonyPatch(typeof(InventoryHotkeys), "Update")]
    internal static class SlotKeysPatch
    {
        private static bool Prefix() => !ReportWindow.Typing;
    }

    /// <summary>Other mods' hotkeys, when they use BepInEx's shortcuts for them, as most do.</summary>
    [HarmonyPatch]
    internal static class ModKeysPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string name in new[] { nameof(KeyboardShortcut.IsDown), nameof(KeyboardShortcut.IsPressed), nameof(KeyboardShortcut.IsUp) })
                yield return AccessTools.Method(typeof(KeyboardShortcut), name);
        }

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(ref bool __result) => __result &= !ReportWindow.Typing;
    }

    /// <summary>
    /// The menu's buttons are objects in the scene and are clicked through anything drawn over them. While the mouse is
    /// on our window, or the player types in it (the pick-up key also presses menu buttons), they are not pointed at.
    /// </summary>
    [HarmonyPatch(typeof(MouseButtonPointer), "DoRaycast")]
    internal static class PointerPatch
    {
        // The choice window opens by itself, so it leaves a player alone who points with a controller, wherever the mouse is.
        private static void Postfix(ref GoPointerButton ___pointedAtButton, bool ___trackMouse)
        {
            if (ReportWindow.TakesInput || ___trackMouse && ChoiceWindow.TakesMouse)
                ___pointedAtButton = null;
        }
    }

    /// <summary>The game loads a save, from its main file (0) or one of its backups.</summary>
    [HarmonyPatch(typeof(SaveLoadManager), nameof(SaveLoadManager.LoadGame))]
    internal static class LoadPatch
    {
        private static void Prefix(int backupIndex)
        {
            try
            {
                GameRecorder.Event("loaded", backupIndex == 0 ? "slot " + SaveSlots.currentSlot : "slot " + SaveSlots.currentSlot + ", backup " + backupIndex);
                Saves.Loading(backupIndex == 0 ? SaveSlots.GetCurrentSavePath() : SaveSlots.GetBackupPath(SaveSlots.currentSlot, backupIndex));
            }
            catch (Exception e)
            {
                Plugin.Error("Could not note the save being loaded: " + e);
            }
        }
    }

    /// <summary>The game is saving: a good moment to put this session's recordings on disk too, once it has.</summary>
    [HarmonyPatch(typeof(SaveLoadManager), "SaveModData")]
    internal static class SavePatch
    {
        private static void Postfix(SaveLoadManager __instance) => SessionRecord.Saving(__instance);
    }

    /// <summary>What the game's ship physics used in each step, for the sleep recording. Changes nothing.</summary>
    [HarmonyPatch]
    internal static class PhysicsStepPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(AccessTools.TypeByName("Crest.BoatProbes"), "FixedUpdate");
        }

        private static void Postfix(MonoBehaviour __instance, Vector3[] ____queryPoints, Vector3[] ____queryResultDisps,
            Vector3[] ____queryResultVels, float[] ___appliedBuoyancyForces, float ___addedHullDrag)
        {
            if (!GameRecorder.RecordingSleep)
                return;
            try
            {
                Record(__instance, ____queryPoints, ____queryResultDisps, ____queryResultVels, ___appliedBuoyancyForces, ___addedHullDrag);
            }
            catch (Exception e)
            {
                GameRecorder.Sleep.Failed(e, Time.realtimeSinceStartup);
            }
        }

        // Apart, so that the recorder is loaded inside the try.
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Record(Component probes, Vector3[] points, Vector3[] water, Vector3[] velocities, float[] lift, float drag) =>
            SleepRecorder.OnStep(probes, points, water, velocities, lift, drag);
    }

    /// <summary>What each splash over the rail added to the bilge, for the sleep recording. Changes nothing.</summary>
    [HarmonyPatch(typeof(BoatDamage), nameof(BoatDamage.Overflow))]
    internal static class OverflowPatch
    {
        // Before other mods' prefixes: RadFixes adds the water in its own and skips the game's.
        [HarmonyPriority(Priority.First)]
        private static void Prefix(BoatDamage __instance, out float __state) => __state = __instance.waterLevel;

        private static void Postfix(BoatDamage __instance, float heightDiff, float __state)
        {
            if (!GameRecorder.RecordingSleep)
                return;
            try { Record(__instance, heightDiff, __state); }
            catch (Exception e) { GameRecorder.Sleep.Failed(e, Time.realtimeSinceStartup); }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Record(BoatDamage damage, float depth, float before) => SleepRecorder.OnOverflow(damage, depth, before);
    }

    /// <summary>The game takes the player back to port, for one of its reasons.</summary>
    [HarmonyPatch(typeof(Recovery), nameof(Recovery.RecoverPlayer))]
    internal static class RecoveryPatch
    {
        private static void Prefix(RecoveryReason reason) => GameRecorder.Event("recovery", reason.ToString());
    }
}
