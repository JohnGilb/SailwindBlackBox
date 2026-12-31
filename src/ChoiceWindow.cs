using System;
using System.Linq;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// Asks once, at the main menu, whether reports may have details of the player's PC. Until they answer, they don't, and
    /// it asks again at the next start. Enabled only while it shows.
    /// </summary>
    internal sealed class ChoiceWindow : MonoBehaviour
    {
        private const float Width = 560f;

        private static ChoiceWindow _shown;

        private Rect _area = new Rect(0f, 0f, Width, 400f);
        private GUIStyle _panel, _text, _title, _button;

        /// <summary>Told the answer: true to allow it.</summary>
        internal Action<bool> Chosen;

        /// <summary>True while the mouse is on the window.</summary>
        internal static bool TakesMouse
        {
            get
            {
                if (!_shown)
                    return false;
                Vector2 mouse = Input.mousePosition;
                return _shown._area.Contains(new Vector2(mouse.x, Screen.height - mouse.y) / ReportWindow.Scale);
            }
        }

        private void Awake() => enabled = false;

        private void OnEnable() => _shown = this;

        private void OnDisable() => _shown = null;

        /// <summary>Called every frame, also while disabled.</summary>
        internal void Tick(bool chosen) => enabled = !chosen && MenuPatch.AtMainMenu && !ReportWindow.IsOpen;

        private void OnGUI()
        {
            if (_panel == null)
            {
                ReportWindow.MakeStyles(out _panel, out _text, out _title, out _button);
                _button.wordWrap = true;
            }
            float scale = ReportWindow.Scale;
            var before = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            _area.x = (Screen.width / scale - _area.width) / 2f;
            _area.y = (Screen.height / scale - _area.height) / 2f;
            // Modal, as other mods' windows open at the main menu too, and would cover it.
            GUI.ModalWindow(GetHashCode(), _area, Contents, GUIContent.none, _panel);
            GUI.matrix = before;
        }

        private void Contents(int id)
        {
            GUILayout.BeginVertical();
            GUILayout.Label("Black Box: details of your PC", _title);
            GUILayout.Label("When something goes wrong in the game, Black Box can write a problem report for you to post. These details of "
                + "your PC can help to find the cause:", _text);
            GUILayout.Label(string.Join("\n", PcDetails.List.Select(d => "  \u2022 " + d).ToArray()), _text);
            GUILayout.Label("Reports are saved on your PC, and nobody gets one unless you post it. The game's own log is part of every "
                + "report, and names your graphics card either way.", _text);
            GUILayout.Space(6f);
            if (GUILayout.Button("Allow Black Box to send this when you make a report", _button))
                Chosen(true);
            if (GUILayout.Button("Keep my PC information hidden", _button))
                Chosen(false);
            GUILayout.Label("You can change this later with IncludePcDetails in BepInEx/config/" + Plugin.Guid + ".cfg.", _text);
            GUILayout.EndVertical();
            // As tall as what is in it, from the next frame.
            if (Event.current.type == EventType.Repaint)
                _area.height = GUILayoutUtility.GetLastRect().height + _panel.padding.vertical;
        }
    }
}
