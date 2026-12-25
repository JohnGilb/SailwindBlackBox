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

    /// <summary>The game has saved: a good moment to put this session's recordings on disk too.</summary>
    [HarmonyPatch(typeof(SaveLoadManager), "SaveModData")]
    internal static class SavePatch
    {
        private static void Postfix() => SessionRecord.Checkpoint();
    }
}
