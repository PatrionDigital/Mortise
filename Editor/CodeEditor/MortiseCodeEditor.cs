using System;
using System.IO;
using Unity.CodeEditor;
using UnityEditor;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// Registers "Mortise (Neovim)" in Settings → External Tools. Choosing it there is the
    /// only configuration: it lands in the user's <c>kScriptsDefaultApp</c> pref, nothing in
    /// the project. Double-clicks and console-error clicks arrive at <see cref="OpenProject"/>.
    /// <para>
    /// <see cref="OnGUI"/> draws one help line and nothing else. The apyra package crashed
    /// Unity 6 from this exact method; ours has nothing in it that can throw.
    /// </para>
    /// </summary>
    [InitializeOnLoad]
    internal sealed class MortiseCodeEditor : IExternalCodeEditor
    {
        internal static Action<string, int, int> OpenHandler = MortiseWindow.FocusAndOpen;

        static MortiseCodeEditor()
        {
            CodeEditor.Register(new MortiseCodeEditor());
        }

        internal static bool IsMortisePath(string editorPath, string resolvedNvim)
        {
            if (string.IsNullOrEmpty(editorPath)) return false;
            if (editorPath == resolvedNvim) return true;
            return string.Equals(Path.GetFileName(editorPath), "nvim", StringComparison.Ordinal);
        }

        public CodeEditor.Installation[] Installations => new[]
        {
            new CodeEditor.Installation { Name = "Mortise (Neovim)", Path = ProcessRunner.ResolveExecutable("nvim") },
        };

        public bool TryGetInstallationForPath(string editorPath, out CodeEditor.Installation installation)
        {
            if (IsMortisePath(editorPath, ProcessRunner.ResolveExecutable("nvim")))
            {
                installation = new CodeEditor.Installation { Name = "Mortise (Neovim)", Path = editorPath };
                return true;
            }
            installation = default;
            return false;
        }

        public void OnGUI()
        {
            EditorGUILayout.HelpBox("Scripts and console errors open inside the Mortise window (Tools → Mortise). No project files are generated.", MessageType.None);
        }

        public void Initialize(string editorInstallationPath) { }

        public void SyncIfNeeded(string[] addedFiles, string[] deletedFiles, string[] movedFiles, string[] movedFromFiles, string[] importedFiles) { }

        public void SyncAll() { }

        public bool OpenProject(string path, int line, int column)
        {
            if (string.IsNullOrEmpty(path)) { OpenHandler(null, 0, 0); return true; }
            OpenHandler(path, Math.Max(1, line), Math.Max(1, column));
            return true;
        }
    }
}
