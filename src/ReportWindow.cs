using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// "Report Issue" in the bottom right corner while the game's settings menu is open, and the window it opens.
    /// Enabled only then, as Unity spends time on any object with an OnGUI.
    /// </summary>
    internal sealed class ReportWindow : MonoBehaviour
    {
        private const int SessionsShown = 5;
        private const float Width = 400f, ButtonWidth = 250f, Margin = 24f;
        private const string NoteName = "BlackBoxNote";

        private static ReportWindow _shown;
        private static Rect _area;
        private static bool _typing;

        private bool _open, _modded;
        private string _note = "", _message = "", _path;
        private List<SessionRecord.Info> _sessions = new List<SessionRecord.Info>();
        private SessionRecord.Info _chosen;
        private float _height = 330f;
        private GUIStyle _panel, _text, _title, _button, _chosenButton, _field;

        /// <summary>True while the mouse is on the window or button, or the note is being typed.</summary>
        internal static bool TakesInput
        {
            get
            {
                if (!_shown)
                    return false;
                Vector2 mouse = Input.mousePosition;
                return _typing || _area.Contains(new Vector2(mouse.x, Screen.height - mouse.y) / Scale);
            }
        }

        // Laid out for 1080 lines.
        private static float Scale => Mathf.Max(0.6f, Screen.height / 1080f);

        private void Awake() => enabled = false;

        private void OnEnable()
        {
            _shown = this;
            _modded = GameInfo.Modded;
        }

        private void OnDisable()
        {
            _shown = null;
            _typing = false;
            _open = false;
            _message = "";
        }

        private void OnGUI()
        {
            if (_panel == null)
                MakeStyles();
            var before = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            float right = Screen.width / Scale - Margin, bottom = Screen.height / Scale - Margin;
            if (_open)
            {
                _area = new Rect(right - Width, bottom - _height, Width, _height);
                GUILayout.BeginArea(_area, _panel);
                Contents();
                GUILayout.EndArea();
                _typing = _open && GUI.GetNameOfFocusedControl() == NoteName;
            }
            else
            {
                _typing = false;
                _area = new Rect(right - ButtonWidth, bottom - 40f, ButtonWidth, 40f);
                if (GUI.Button(_area, WhereToPost.Title(_modded), _button))
                {
                    _open = true;
                    _sessions = SessionRecord.Earlier();
                    _chosen = null;
                }
            }
            GUI.matrix = before;
        }

        private void Contents()
        {
            GUILayout.BeginVertical();
            GUILayout.Label(WhereToPost.Title(_modded), _title);
            GUILayout.Label(_modded
                ? "Saves a zip with your mods' recent logs, the list of mods, this save, and what mods recorded for it. Mods write "
                  + "their own logs, so look through it first if you'd rather. Nothing is sent for you."
                : "Saves a zip with the game's recent logs and this save. Nothing is sent for you.", _text);
            GUILayout.Label(WhereToPost.Advice(_modded), _text);
            if (GUILayout.Button("Open the Sailwind Discord", _button))
                Application.OpenURL(WhereToPost.DiscordUrl);

            GUILayout.Label("When did it happen?", _text);
            if (GUILayout.Button("This session", _chosen == null ? _chosenButton : _button))
                _chosen = null;
            for (int i = 0; i < _sessions.Count && i < SessionsShown; i++)
                if (GUILayout.Button(_sessions[i].Label, _chosen == _sessions[i] ? _chosenButton : _button))
                    _chosen = _sessions[i];

            GUILayout.Label("What went wrong? (optional)", _text);
            GUI.SetNextControlName(NoteName);
            _note = GUILayout.TextField(_note, 300, _field);

            GUILayout.Space(6f);
            GUI.enabled = !ReportWriter.Busy;
            if (GUILayout.Button(ReportWriter.Busy ? "Writing..." : "Write report", _button))
            {
                WriteReport(_note, _chosen);
                _note = "";
                GUI.FocusControl(null);
            }
            GUI.enabled = true;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Open folder", _button))
            {
                Directory.CreateDirectory(ReportWriter.Folder);
                Application.OpenURL("file:///" + ReportWriter.Folder.Replace('\\', '/'));
            }
            GUI.enabled = _path != null;
            if (GUILayout.Button("Copy path", _button))
            {
                GUIUtility.systemCopyBuffer = _path;
                _message = "Copied.";
            }
            GUI.enabled = true;
            if (GUILayout.Button("Close", _button))
            {
                _open = false;
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
            if (_message.Length > 0)
                GUILayout.Label(_message, _text);
            GUILayout.EndVertical();
            // As tall as what is in it, from the next frame.
            if (Event.current.type == EventType.Repaint)
                _height = GUILayoutUtility.GetLastRect().height + _panel.padding.vertical;
        }

        /// <summary>Writes a report in the background and tells the player where it is. Also the hotkey.</summary>
        internal void WriteReport(string note, SessionRecord.Info earlier)
        {
            note = string.IsNullOrEmpty(note) || note.Trim().Length == 0 ? null : note.Trim();
            bool begun = ReportWriter.Begin(note, earlier, path =>
            {
                if (path != null)
                    _path = path;
                Tell(path != null ? "Report saved: " + Path.GetFileName(path) : "The report could not be written (see LogOutput.log)");
            });
            if (begun && ReportWriter.Busy)
                _message = "Writing...";
        }

        private void Tell(string text)
        {
            _message = text;
            if (NotificationUi.instance)
                NotificationUi.instance.ShowNotification(text);
        }

        private void MakeStyles()
        {
            Texture2D Plain(float r, float g, float b, float a)
            {
                var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                t.SetPixel(0, 0, new Color(r, g, b, a));
                t.Apply();
                return t;
            }
            _panel = new GUIStyle { padding = new RectOffset(16, 16, 12, 14) };
            _panel.normal.background = Plain(0.07f, 0.08f, 0.1f, 0.96f);
            _text = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            _title = new GUIStyle(_text) { fontSize = 19, fontStyle = FontStyle.Bold };
            _button = new GUIStyle(GUI.skin.button) { fontSize = 15, fixedHeight = 0f, padding = new RectOffset(8, 8, 6, 6) };
            _chosenButton = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _chosenButton.normal.background = _chosenButton.hover.background = Plain(0.2f, 0.4f, 0.55f, 1f);
            _chosenButton.normal.textColor = _chosenButton.hover.textColor = Color.white;
            _field = new GUIStyle(GUI.skin.textField) { fontSize = 15, wordWrap = true, padding = new RectOffset(6, 6, 6, 6) };
        }
    }
}
