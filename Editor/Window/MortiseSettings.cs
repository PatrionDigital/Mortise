using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// EditorPrefs, namespaced per project checkout the way Gantry does it. Every key is
    /// declared in <see cref="Migratable"/> from day one so a future rename can carry them.
    /// </summary>
    internal static class MortiseSettings
    {
        private const string Root = "PatrionDigital.Mortise";
        private static string s_projectHash;

        internal static string ProjectHash
        {
            get
            {
                if (s_projectHash != null) return s_projectHash;
                using var sha = System.Security.Cryptography.SHA1.Create();
                byte[] hash = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(Application.dataPath ?? ""));
                s_projectHash = System.BitConverter.ToString(hash).Replace("-", "").Substring(0, 12).ToLowerInvariant();
                return s_projectHash;
            }
        }

        private static readonly Dictionary<(string, string), string> s_keys = new Dictionary<(string, string), string>();

        private static string Key(string scope, string name)
        {
            if (s_keys.TryGetValue((scope, name), out string k)) return k;
            k = $"{Root}.{ProjectHash}.{scope}.{name}";
            s_keys[(scope, name)] = k;
            return k;
        }

        internal static string KeyForTests(string scope, string name) => Key(scope, name);

        internal static string Stored(string scope, string name)
        {
            string key = Key(scope, name);
            return EditorPrefs.HasKey(key) ? EditorPrefs.GetString(key) : null;
        }

        private enum PrefKind { String, Int, Bool }

        private static readonly (string Scope, string Name, PrefKind Kind)[] Migratable =
        {
            ("env", "nvimPath",  PrefKind.String),
            ("ui",  "debugMode", PrefKind.Bool),
            ("ui",  "fontSize",  PrefKind.Int),
            ("ui",  "settingsOpen", PrefKind.Bool),
        };

        internal static IEnumerable<string> MigratedKeys()
        {
            foreach (var e in Migratable) yield return e.Scope + "." + e.Name;
        }

        internal static string NvimPathOverride
        {
            get => Stored("env", "nvimPath");
            set => EditorPrefs.SetString(Key("env", "nvimPath"), value ?? "");
        }

        internal static bool DebugMode
        {
            get => EditorPrefs.GetBool(Key("ui", "debugMode"), false);
            set => EditorPrefs.SetBool(Key("ui", "debugMode"), value);
        }

        internal static int FontSize
        {
            get => EditorPrefs.GetInt(Key("ui", "fontSize"), 0);
            set => EditorPrefs.SetInt(Key("ui", "fontSize"), Mathf.Clamp(value, 0, 48));
        }

        internal static bool SettingsOpen
        {
            get => EditorPrefs.GetBool(Key("ui", "settingsOpen"), false);
            set => EditorPrefs.SetBool(Key("ui", "settingsOpen"), value);
        }
    }
}
