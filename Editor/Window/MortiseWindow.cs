using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace PatrionDigital.Mortise.Editor
{
    public class MortiseWindow : EditorWindow
    {
        private const float HeaderHeight = 22f;
        /// <summary>Shown above the reason when the session has failed outright, not merely stopped.</summary>
        internal const string FailedFace = "(╯°□°）╯︵ ┻━┻";
        private MortiseView _view;
        private SettingsPanel _settings;
        private Vector2 _settingsScroll;
        private bool _settingsOpen;
        private bool? _pendingSettingsOpen;
        private SessionState _state;
        private string _status;
        private string _mode = "normal";
        private BufferTabs _tabs;
        private bool _tabsVisible;
        private MarkdownPreview _preview;
        private MarkdownView _markdown;
        // Survives a domain reload with the window; the preview object does not.
        [SerializeField] private bool _previewOn;
        private bool _previewShowing;

        [MenuItem("Tools/Mortise")]
        public static MortiseWindow Open()
        {
            var w = GetWindow<MortiseWindow>("Mortise");
            w.minSize = new Vector2(520, 240);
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
            _tabs = new BufferTabs();
            _tabs.Changed += Repaint;
            _preview = new MarkdownPreview();
            _markdown = new MarkdownView(HeaderHeight) { LinkClicked = link => _preview.Open(link) };
            _preview.Set(_previewOn);
            _preview.StateChanged += OnPreviewState;
            _preview.TextChanged += OnPreviewText;
            // Windows survive domain reloads; the session does not. This is the reconnect.
            NvimSession.Ensure(_view.LastSize.cols, _view.LastSize.rows);
        }

        private void OnDisable()
        {
            NvimSession.Changed -= Repaint;
            _settings.OnDetach();
        }

        /// <summary>The preview's elements sit over the body; they are shown only while it is on.</summary>
        private void CreateGUI()
        {
            _markdown.Root.style.display = DisplayStyle.None;
            rootVisualElement.Add(_markdown.Root);
        }

        // About ten times a second, and only while the window exists.
        private void OnInspectorUpdate()
        {
            _preview?.Poll();
            _tabs?.Poll();
        }

        private void OnPreviewState()
        {
            _previewOn = _preview.On;
            Repaint();
        }

        private void OnPreviewText(bool otherBuffer)
        {
            _markdown.Show(_preview.Text);
            if (otherBuffer) _markdown.ScrollToTop();
            Repaint();
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
            {
                _state = NvimSession.State;
                _status = NvimSession.Status;
                _mode = NvimSession.Grid.CurrentMode.Name;
                _settingsOpen = _pendingSettingsOpen ?? _settingsOpen;
                _pendingSettingsOpen = null;
            }

            DrawHeader();
            if (Event.current.type == EventType.Layout)
            {
                _tabsVisible = _state == SessionState.Attached && !_settingsOpen && _tabs.Tabs.Count > 0;
                _markdown.Root.style.top = HeaderHeight + (_tabsVisible ? BufferTabs.Height : 0f);
            }
            float top = HeaderHeight;
            if (_tabsVisible)
            {
                _tabs.Draw(new Rect(0, top, position.width, BufferTabs.Height));
                top += BufferTabs.Height;
            }
            var body = new Rect(0, top, position.width, position.height - top);

            if (Event.current.type == EventType.Layout)
            {
                // Read-only by construction: while the preview covers the body the grid is
                // not drawn, so no key or click reaches Neovim.
                _previewShowing = _preview.On && _preview.Text != null && !_settingsOpen && _state == SessionState.Attached;
                _markdown.Root.style.display = _previewShowing ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (_previewShowing) return;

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
                if (_state == SessionState.Failed) GUILayout.Label(FailedFace, EditorStyles.largeLabel);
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
                // Disabled under the preview: it is read-only, and a mode change nobody can see is a trap.
                if (_state == SessionState.Attached) ModeIndicator.DrawButton(_mode, !_previewShowing && !_settingsOpen);
                GUILayout.Label(_state + " · " + _status, EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(_state != SessionState.Attached || _previewShowing || _settingsOpen))
                {
                    if (GUILayout.Button(new GUIContent("Terminal", "Show or hide a shell in a split at the bottom (Neovim's :terminal). Ctrl-\\ Ctrl-n leaves Terminal mode."),
                            EditorStyles.toolbarButton, GUILayout.Width(62)))
                        TerminalPane.Toggle();
                }

                using (new EditorGUI.DisabledScope(_state != SessionState.Attached || !_preview.IsMarkdown))
                {
                    bool preview = GUILayout.Toggle(_preview.On,
                        new GUIContent("Markdown Preview", "Show the current Markdown buffer rendered, in place of its source. Read-only; toggle off to edit."),
                        EditorStyles.toolbarButton, GUILayout.Width(112));
                    if (preview != _preview.On) _preview.Set(preview);
                }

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
