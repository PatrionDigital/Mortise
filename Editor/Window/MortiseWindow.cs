using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    public class MortiseWindow : EditorWindow
    {
        private const float HeaderHeight = 22f;
        private MortiseView _view;
        private SettingsPanel _settings;
        private Vector2 _settingsScroll;
        private bool _settingsOpen;
        private bool? _pendingSettingsOpen;
        private SessionState _state;
        private string _status;

        [MenuItem("Tools/Mortise")]
        public static MortiseWindow Open()
        {
            var w = GetWindow<MortiseWindow>("Mortise");
            w.minSize = new Vector2(400, 240);
            return w;
        }

        internal static void RepaintAll()
        {
            foreach (var w in Resources.FindObjectsOfTypeAll<MortiseWindow>()) w.Repaint();
        }

        /// <summary>The code-editor link's entry: show the window, then open the file.</summary>
        internal static void FocusAndOpen(string path, int line, int column)
        {
            var w = Open();
            w.Focus();
            NvimSession.Ensure(w._view?.LastSize.cols ?? 80, w._view?.LastSize.rows ?? 24);
            if (!string.IsNullOrEmpty(path)) NvimSession.OpenFile(path, line, column);
        }

        private void OnEnable()
        {
            _view = new MortiseView(() => MortiseSettings.FontSize);
            _settings = new SettingsPanel();
            _settings.OnAttach();
            _settingsOpen = MortiseSettings.SettingsOpen;
            NvimSession.Changed += Repaint;
            // Windows survive domain reloads; the session does not. This is the reconnect.
            NvimSession.Ensure(_view.LastSize.cols, _view.LastSize.rows);
        }

        private void OnDisable()
        {
            NvimSession.Changed -= Repaint;
            _settings.OnDetach();
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
            {
                _state = NvimSession.State;
                _status = NvimSession.Status;
                _settingsOpen = _pendingSettingsOpen ?? _settingsOpen;
                _pendingSettingsOpen = null;
            }

            DrawHeader();
            var body = new Rect(0, HeaderHeight, position.width, position.height - HeaderHeight);

            if (_settingsOpen)
            {
                GUILayout.BeginArea(body);
                using (var scroll = new EditorGUILayout.ScrollViewScope(_settingsScroll))
                {
                    _settingsScroll = scroll.scrollPosition;
                    _settings.Draw();
                }
                GUILayout.EndArea();
                return;
            }

            if (_state == SessionState.Failed || _state == SessionState.Stopped)
            {
                GUILayout.BeginArea(body);
                GUILayout.FlexibleSpace();
                GUILayout.Label(_status, EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("Start", GUILayout.Width(80))) NvimSession.Ensure(_view.LastSize.cols, _view.LastSize.rows);
                GUILayout.FlexibleSpace();
                GUILayout.EndArea();
                return;
            }

            _view.OnGUI(body);
        }

        private void DrawHeader()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(HeaderHeight)))
            {
                FileMenu.DrawButton(_state == SessionState.Attached);
                GUILayout.Label(_state + " · " + _status, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();

                // The attach link: click copies a tmux one-liner for this server to the clipboard.
                string nvim = ProcessRunner.ResolveExecutable("nvim");
                string link = AttachLink.Command(nvim, NvimPaths.Socket, NvimPaths.SocketNameFor(NvimPaths.ProjectRoot));
                if (GUILayout.Button(new GUIContent("⧉ attach", "Copy a command that opens a tmux session with a terminal UI on this server:\n" + link),
                        EditorStyles.toolbarButton, GUILayout.Width(70)))
                {
                    EditorGUIUtility.systemCopyBuffer = link;
                    ShowNotification(new GUIContent("Attach command copied"));
                }

                using (new EditorGUI.DisabledScope(_state != SessionState.Attached))
                {
                    if (GUILayout.Button(new GUIContent("Terminal UI", "Open Terminal.app attached to this server (the grid shrinks to the smaller UI while both are attached)."),
                            EditorStyles.toolbarButton, GUILayout.Width(80)))
                        DebugTerminal.AttachRemoteUi();
                }

                bool open = GUILayout.Toggle(_settingsOpen, new GUIContent("⚙", "Settings"), EditorStyles.toolbarButton, GUILayout.Width(26));
                if (open != _settingsOpen)
                {
                    MortiseSettings.SettingsOpen = open;
                    _pendingSettingsOpen = open;
                    Repaint();
                }
            }
        }
    }
}
