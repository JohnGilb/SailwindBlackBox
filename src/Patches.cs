using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace BlackBox
{
    /// <summary>Finds the game's menu, to know when its settings are open: paused, or from the main menu.</summary>
    [HarmonyPatch(typeof(StartMenu), "Start")]
    internal static class MenuPatch
    {
        private static GameObject _settings;

        internal static bool SettingsOpen => _settings && _settings.activeInHierarchy;

        private static void Postfix(GameObject ___settingsUI) => _settings = ___settingsUI;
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
        private static void Postfix(ref GoPointerButton ___pointedAtButton)
        {
            if (ReportWindow.TakesInput)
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
}
