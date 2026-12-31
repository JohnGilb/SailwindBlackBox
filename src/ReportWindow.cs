using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace BlackBox
{
    /// <summary>
    /// "Report Issue" in the bottom right corner while the game's settings menu is open, and the window that it or the
    /// hotkey opens. During play the window frees the mouse; the game goes on behind it. Enabled only when there is
    /// something to show, as Unity spends time on any object with an OnGUI.
    /// </summary>
    internal sealed class ReportWindow : MonoBehaviour
    {
        private const int SessionsShown = 5;
        private const float Width = 400f, ButtonWidth = 250f, Margin = 24f;
        private const string NoteName = "BlackBoxNote";

        private static ReportWindow _shown;
        private static Rect _area;
        private static bool _typing;
        private static int _escapeFrame = -10;

        private bool _open, _modded, _fromMenu, _tookCursor;
        private string _note = "", _message = "", _messageShown = "", _path;
        private List<SessionRecord.Info> _sessions = new List<SessionRecord.Info>();
        private SessionRecord.Info _chosen;
        private float _height = 330f;
        private GUIStyle _panel, _text, _title, _button, _chosenButton, _field;

        internal static bool IsOpen => _shown && _shown._open;

        /// <summary>True while Escape is ours, which includes the press that closed the window: the game looks after we have.</summary>
        internal static bool TakesEscape => IsOpen || Time.frameCount <= _escapeFrame + 1;

        /// <summary>True while the note is being typed, when keys must do nothing else.</summary>
        internal static bool Typing => _shown && _typing;

        /// <summary>True while the mouse is on the window or button, or the note is being typed.</summary>
        internal static bool TakesInput
        {
            get
            {
                if (!_shown)
                    return false;
                Vector2 mouse = Input.mousePosition;
                return Typing || _area.Contains(new Vector2(mouse.x, Screen.height - mouse.y) / Scale);
            }
        }

        // Laid out for 1080 lines.
        internal static float Scale => Mathf.Max(0.6f, Screen.height / 1080f);

        private void Awake() => enabled = false;

        private void OnEnable()
        {
            _shown = this;
            _modded = GameInfo.Modded;
        }

        private void OnDisable()
        {
            _shown = null;
            Close();
        }

        /// <summary>Called every frame, also while disabled.</summary>
        internal void Tick(bool menuButton)
        {
            if (_open && _fromMenu && !MenuPatch.SettingsOpen)
                Close();
            // Also when another of the game's menus has closed meanwhile, and locked the mouse again.
            if (_open && Cursor.lockState == CursorLockMode.Locked)
            {
                MouseLook.ToggleMouseLookAndCursor(newState: false);
                _tookCursor = true;
            }
            enabled = _open || menuButton && MenuPatch.SettingsOpen;
        }

        /// <summary>The hotkey: opens the window wherever the player is, or closes it.</summary>
        internal void Toggle()
        {
            if (_open)
                Close();
            else
                Show();
        }

        /// <summary>Opens the window if it isn't open already. False while a game is loading.</summary>
        internal bool Show()
        {
            if (!_open && !GameState.currentlyLoading)
                Open();
            return _open;
        }

        private void Open()
        {
            // The report may be written minutes from now: this is when the player saw it.
            Recorder.Log.Add("Black Box", 'I', "Mark: report window opened");
            _open = true;
            _fromMenu = MenuPatch.SettingsOpen;
            _sessions = SessionRecord.Earlier();
            _chosen = null;
            _message = "";
            GameRecorder.Ask();
        }

        private void Close()
        {
            _open = false;
            _typing = false;
            if (!_tookCursor)
                return;
            _tookCursor = false;
            if (GameState.playing && GameState.inCursorMenu && !MenuPatch.SettingsOpen)
                MouseLook.ToggleMouseLookAndCursor(newState: true);
        }

        private void OnGUI()
        {
            if (_panel == null)
                MakeStyles();
            GUI.depth = -1000; // in front of other mods' windows
            var before = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));
            float right = Screen.width / Scale - Margin, bottom = Screen.height / Scale - Margin;
            if (_open)
            {
                _area = new Rect(right - Width, bottom - _height, Width, _height);
                var e = Event.current;
                if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
                {
                    e.Use();
                    _escapeFrame = Time.frameCount;
                    Close();
                }
                else if (e.type == EventType.MouseDown && !_area.Contains(e.mousePosition))
                    GUI.FocusControl(null);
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
                    Open();
            }
            GUI.matrix = before;
        }

        private void Contents()
        {
            // Unity lays the window out first: what is in it may not change between that and drawing it.
            if (Event.current.type == EventType.Layout)
                _messageShown = _message;
            GUILayout.BeginVertical();
            GUILayout.Label(WhereToPost.Title(_modded), _title);
            GUILayout.Label(_modded
                ? "Saves a zip with your mods' recent logs, the list of mods, your save, and what mods recorded for it. Mods write "
                  + "their own logs, so look through it first if you'd rather. Nothing is sent for you."
                : "Saves a zip with the game's recent logs and your save. Nothing is sent for you.", _text);
            GUILayout.Label(PcDetails.Allowed
                ? "It includes your PC's hardware, Windows version, language and controllers. The setting IncludePcDetails leaves them out."
                : "Details of your PC are left out (the setting IncludePcDetails adds them), but the game's own log names your graphics card.", _text);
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
            // Nothing to find or copy before there is a report.
            GUI.enabled = _path != null;
            if (GUILayout.Button("Open folder where reports are saved", _button))
                OpenFolder();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Copy path", _button))
            {
                GUIUtility.systemCopyBuffer = _path;
                _message = "Copied.";
            }
            GUI.enabled = true;
            if (GUILayout.Button("Close", _button))
            {
                Close();
                GUI.FocusControl(null);
            }
            GUILayout.EndHorizontal();
            if (_messageShown.Length > 0)
                GUILayout.Label(_messageShown, _text);
            GUILayout.EndVertical();
            // As tall as what is in it, from the next frame.
            if (Event.current.type == EventType.Repaint)
                _height = GUILayoutUtility.GetLastRect().height + _panel.padding.vertical;
        }

        /// <summary>Writes a report in the background and tells the player where it is.</summary>
        private void WriteReport(string note, SessionRecord.Info earlier)
        {
            note = string.IsNullOrEmpty(note) || note.Trim().Length == 0 ? null : note.Trim();
            bool begun = ReportWriter.Begin(note, earlier, path =>
            {
                if (path != null)
                {
                    _path = path;
                    OpenFolder();
                }
                Tell(path != null ? "Report saved: " + Path.GetFileName(path) : "The report could not be written (see LogOutput.log)");
            });
            if (begun && ReportWriter.Busy)
                _message = "Writing...";
        }

        private static void OpenFolder()
        {
            Directory.CreateDirectory(ReportWriter.Folder);
            Application.OpenURL("file:///" + ReportWriter.Folder.Replace('\\', '/'));
        }

        private void Tell(string text)
        {
            _message = text;
            if (NotificationUi.instance)
                NotificationUi.instance.ShowNotification(text);
        }

        private static Texture2D Plain(float r, float g, float b, float a)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, new Color(r, g, b, a));
            t.Apply();
            return t;
        }

        /// <summary>The look of our windows.</summary>
        internal static void MakeStyles(out GUIStyle panel, out GUIStyle text, out GUIStyle title, out GUIStyle button)
        {
            panel = new GUIStyle { padding = new RectOffset(16, 16, 12, 14) };
            panel.normal.background = Plain(0.07f, 0.08f, 0.1f, 0.96f);
            text = new GUIStyle(GUI.skin.label) { fontSize = 14, wordWrap = true };
            title = new GUIStyle(text) { fontSize = 19, fontStyle = FontStyle.Bold };
            button = new GUIStyle(GUI.skin.button) { fontSize = 15, fixedHeight = 0f, padding = new RectOffset(8, 8, 6, 6) };
        }

        private void MakeStyles()
        {
            MakeStyles(out _panel, out _text, out _title, out _button);
            _chosenButton = new GUIStyle(_button) { fontStyle = FontStyle.Bold };
            _chosenButton.normal.background = _chosenButton.hover.background = Plain(0.2f, 0.4f, 0.55f, 1f);
            _chosenButton.normal.textColor = _chosenButton.hover.textColor = Color.white;
            _field = new GUIStyle(GUI.skin.textField) { fontSize = 15, wordWrap = true, padding = new RectOffset(6, 6, 6, 6) };
        }
    }
}
