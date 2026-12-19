using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

        /// <summary>
        /// Text files Mortise claims. Unity offers every asset double-click to the External
        /// Script Editor first and opens the asset itself only when we return false, so a
        /// scene, prefab or material must be refused here or it lands in Neovim.
        /// </summary>
        internal static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "cs", "shader", "compute", "cginc", "hlsl", "glslinc", "template", "raytrace",
            "json", "rsp", "asmdef", "asmref", "uxml", "uss", "xml", "xaml", "tt", "t4", "ttinclude",
            "md", "markdown", "txt", "ink", "lua", "vim", "yml", "yaml", "toml", "ini", "cfg", "csv", "tsv",
            "sh", "py", "js", "ts", "html", "css", "editorconfig", "gitignore", "gitattributes",
        };

        internal static bool Handles(string path, IEnumerable<string> extraExtensions)
        {
            if (string.IsNullOrEmpty(path)) return true;
            var ext = Path.GetExtension(path).TrimStart('.');
            if (ext.Length == 0) return false;
            if (TextExtensions.Contains(ext)) return true;
            return extraExtensions != null && extraExtensions.Any(e => string.Equals(e?.TrimStart('.'), ext, StringComparison.OrdinalIgnoreCase));
        }

        // Project Settings → Editor → "Additional extensions to include" (and Unity's own list).
        static IEnumerable<string> ProjectExtensions() =>
            (EditorSettings.projectGenerationUserExtensions ?? Array.Empty<string>())
                .Concat(EditorSettings.projectGenerationBuiltinExtensions ?? Array.Empty<string>());

        public bool OpenProject(string path, int line, int column)
        {
            if (!Handles(path, ProjectExtensions())) return false;
            if (string.IsNullOrEmpty(path)) { OpenHandler(null, 0, 0); return true; }
            OpenHandler(path, Math.Max(1, line), Math.Max(1, column));
            return true;
        }
    }
}
