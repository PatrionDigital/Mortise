using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    internal sealed class SettingsPanel
    {
        private readonly ExecutablePathField _nvimPath = new ExecutablePathField(
            label: "nvim executable",
            hint: "Optional. Absolute path to an `nvim` binary. Leave blank to auto-resolve from PATH and " +
                  "common install prefixes (Homebrew, MacPorts, ~/.local/bin).",
            binaryName: "nvim",
            versionMarker: "NVIM",
            load: () => MortiseSettings.NvimPathOverride,
            store: v => MortiseSettings.NvimPathOverride = v);

        // Layout-affecting state is snapshotted on Layout and drawn from the snapshot (Gantry's rule).
        private bool _spawned, _attached;
        private int _unknown;

        internal void OnAttach() => _nvimPath.OnAttach();
        internal void OnDetach() => _nvimPath.OnDetach();

        internal void Draw()
        {
            if (Event.current.type == EventType.Layout)
            {
                _spawned = NvimSession.Spawned;
                _attached = NvimSession.State == SessionState.Attached;
                _unknown = NvimSession.Grid.UnknownEvents;
            }

            _nvimPath.Draw();
            EditorGUILayout.Space(6);

            bool debug = EditorGUILayout.ToggleLeft(
                new GUIContent("Debug mode", "When the server is started, also open a Terminal window tailing its stderr log."),
                MortiseSettings.DebugMode);
            if (debug != MortiseSettings.DebugMode) MortiseSettings.DebugMode = debug;

            int size = EditorGUILayout.IntField(new GUIContent("Font size", "0 uses the Editor's label size."), MortiseSettings.FontSize);
            if (size != MortiseSettings.FontSize) MortiseSettings.FontSize = size;

            EditorGUILayout.Space(6);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("stderr log: " + NvimPaths.StderrLog, EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("Reveal", GUILayout.Width(60)) && System.IO.File.Exists(NvimPaths.StderrLog))
                    EditorUtility.RevealInFinder(NvimPaths.StderrLog);
            }
            GUILayout.Label("socket: " + NvimPaths.Socket, EditorStyles.wordWrappedMiniLabel);
            if (_unknown > 0) GUILayout.Label("ignored " + _unknown + " unknown redraw events", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(6);
            using (new EditorGUI.DisabledScope(!_attached))
            {
                if (GUILayout.Button(_spawned ? "Stop server (:qa — refuses if unsaved)" : "Detach (server was not started by Mortise)"))
                    NvimSession.Stop();
            }
        }
    }
}
