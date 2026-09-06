using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PatrionDigital.Mortise.Editor;
using UnityEditor;
using UnityEditor.PackageManager;

namespace PatrionDigital.Mortise.Tests
{
    internal static class TestFixtures
    {
        // Resolved through the package manager, never a hard-coded Assets/ path: the package
        // is consumed by `file:` from MortiseDev and by git URL from real projects.
        private static string PluginRoot()
        {
            var info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(MortiseVersion).Assembly);
            if (info != null) return info.resolvedPath;

            string guid = AssetDatabase.FindAssets("PatrionDigital.Mortise.Editor t:asmdef").FirstOrDefault();
            if (guid == null) throw new InvalidOperationException("Mortise package root not found");
            string asmdef = Path.GetFullPath(AssetDatabase.GUIDToAssetPath(guid));
            return Path.GetDirectoryName(Path.GetDirectoryName(asmdef));
        }

        internal static string PluginPath(string relative) =>
            Path.Combine(PluginRoot(), relative.Replace('/', Path.DirectorySeparatorChar));

        internal static string PathTo(string fixture) => PluginPath("Tests/Editor/Fixtures/" + fixture);
        internal static string ReadText(string fixture) => File.ReadAllText(PathTo(fixture));
        internal static byte[] ReadBytes(string fixture) => File.ReadAllBytes(PathTo(fixture));

        // Every Editor source with whole-line comments removed, for source-level lint tests.
        internal static IReadOnlyDictionary<string, string> EditorSources()
        {
            var result = new Dictionary<string, string>();
            foreach (string file in Directory.GetFiles(PluginPath("Editor"), "*.cs", SearchOption.AllDirectories))
            {
                var kept = File.ReadLines(file).Where(l => !l.TrimStart().StartsWith("//"));
                result[file.Substring(PluginRoot().Length + 1).Replace('\\', '/')] = string.Join("\n", kept);
            }
            return result;
        }

        internal static string NewTempDir(string prefix)
        {
            string dir = Path.Combine(Path.GetTempPath(), prefix + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            return dir;
        }

        internal static void DeleteTempDir(string dir)
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
            catch (Exception) { /* scratch; the OS reclaims it */ }
        }
    }
}
