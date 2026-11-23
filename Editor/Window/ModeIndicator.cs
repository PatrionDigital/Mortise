using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The header's mode button: what mode Neovim is in, and a click to flip between the two
    /// that matter most. It reads the mode from the UI protocol's <c>mode_change</c>, the
    /// same source the cursor shape comes from, and a click sends the key a user would
    /// press — <c>i</c> or <c>&lt;Esc&gt;</c> — so nothing about the mode is set behind
    /// Neovim's back.
    /// <para>
    /// Only Insert and Normal have a glyph and a toggle. Every other mode shows its name and
    /// is not clickable: what a click should mean in Visual or on the command line is not
    /// decided yet.
    /// </para>
    /// </summary>
    internal static class ModeIndicator
    {
        internal const string InsertGlyph = "📜";
        internal const string NormalGlyph = "🧭";

        /// <summary>What the button shows for a UI-protocol mode name.</summary>
        internal static string Label(string mode)
        {
            switch (mode)
            {
                case "insert": return InsertGlyph;
                case "normal": return NormalGlyph;
                default: return string.IsNullOrEmpty(mode) ? "?" : mode.Replace('_', ' ');
            }
        }

        /// <summary>The keys a click sends, or null when this mode has no toggle.</summary>
        internal static string ToggleKeys(string mode)
        {
            switch (mode)
            {
                case "insert": return "<Esc>";
                case "normal": return "i";
                default: return null;
            }
        }

        internal static string Tooltip(string mode)
        {
            switch (mode)
            {
                case "insert": return "Insert mode. Click for Normal mode (Esc).";
                case "normal": return "Normal mode. Click for Insert mode (i).";
                default: return "Mode: " + Label(mode);
            }
        }

        /// <summary>The toolbar button. <paramref name="enabled"/> is false when keys cannot reach the grid.</summary>
        internal static void DrawButton(string mode, bool enabled)
        {
            string keys = ToggleKeys(mode);
            var content = new GUIContent(Label(mode), Tooltip(mode));
            float width = keys != null ? 30f : Mathf.Max(30f, EditorStyles.toolbarButton.CalcSize(content).x);
            using (new EditorGUI.DisabledScope(!enabled || keys == null))
            {
                if (GUILayout.Button(content, EditorStyles.toolbarButton, GUILayout.Width(width)) && keys != null)
                    NvimSession.Input(keys);
            }
        }
    }
}
