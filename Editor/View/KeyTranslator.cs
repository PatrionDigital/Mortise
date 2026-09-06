using System.Collections.Generic;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// Unity key event → Neovim key notation (`:help key-notation`), for <c>nvim_input</c>.
    /// <para>
    /// Unity delivers one physical press as up to two <c>KeyDown</c> events: one carrying the
    /// <see cref="KeyCode"/> with <c>character == 0</c>, and one carrying the composed
    /// <c>character</c> with <c>KeyCode.None</c>. Specials and modified keys are read from the
    /// keycode half; plain text from the character half; the other half of each pair is
    /// consumed (returns null) so it neither reaches Neovim twice nor falls through to Unity.
    /// </para>
    /// </summary>
    internal static class KeyTranslator
    {
        private static readonly Dictionary<KeyCode, string> Specials = new Dictionary<KeyCode, string>
        {
            [KeyCode.Escape] = "Esc", [KeyCode.Return] = "CR", [KeyCode.KeypadEnter] = "CR", [KeyCode.Tab] = "Tab",
            [KeyCode.Backspace] = "BS", [KeyCode.Delete] = "Del", [KeyCode.Insert] = "Insert", [KeyCode.Space] = "Space",
            [KeyCode.UpArrow] = "Up", [KeyCode.DownArrow] = "Down", [KeyCode.LeftArrow] = "Left", [KeyCode.RightArrow] = "Right",
            [KeyCode.Home] = "Home", [KeyCode.End] = "End", [KeyCode.PageUp] = "PageUp", [KeyCode.PageDown] = "PageDown",
            [KeyCode.F1] = "F1", [KeyCode.F2] = "F2", [KeyCode.F3] = "F3", [KeyCode.F4] = "F4", [KeyCode.F5] = "F5", [KeyCode.F6] = "F6",
            [KeyCode.F7] = "F7", [KeyCode.F8] = "F8", [KeyCode.F9] = "F9", [KeyCode.F10] = "F10", [KeyCode.F11] = "F11", [KeyCode.F12] = "F12",
        };

        private static readonly Dictionary<KeyCode, string> Symbols = new Dictionary<KeyCode, string>
        {
            [KeyCode.LeftBracket] = "[", [KeyCode.RightBracket] = "]", [KeyCode.Backslash] = "Bslash", [KeyCode.Slash] = "/",
            [KeyCode.Minus] = "-", [KeyCode.Equals] = "=", [KeyCode.Semicolon] = ";", [KeyCode.Quote] = "'", [KeyCode.Comma] = ",",
            [KeyCode.Period] = ".", [KeyCode.BackQuote] = "`",
        };

        internal static string Translate(KeyCode key, char character, bool shift, bool control, bool alt, bool command)
        {
            if (Specials.TryGetValue(key, out string special))
                return Wrap(special, shift, control, alt, command);

            bool modified = control || alt || command;
            if (key != KeyCode.None)
            {
                if (!modified) return null;                       // the keycode half of plain text
                string name = KeyName(key, shift);
                return name == null ? null : Wrap(name, shift: false, control, alt, command);
            }

            if (modified) return null;                            // composed char under a modifier (option-a → å)
            if (char.IsControl(character)) return null;
            switch (character)
            {
                case '<': return "<lt>";
                case '\\': return "<Bslash>";
                case '|': return "<Bar>";
                case ' ': return "<Space>";
                default: return character.ToString();
            }
        }

        private static string KeyName(KeyCode key, bool shift)
        {
            if (key >= KeyCode.A && key <= KeyCode.Z)
            {
                char c = (char)('a' + (key - KeyCode.A));
                return (shift ? char.ToUpperInvariant(c) : c).ToString();
            }
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9) return ((char)('0' + (key - KeyCode.Alpha0))).ToString();
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9) return ((char)('0' + (key - KeyCode.Keypad0))).ToString();
            return Symbols.TryGetValue(key, out string s) ? s : null;   // bare modifiers and unknowns → null
        }

        private static string Wrap(string name, bool shift, bool control, bool alt, bool command)
        {
            if (!shift && !control && !alt && !command) return "<" + name + ">";
            var sb = new System.Text.StringBuilder("<");
            if (control) sb.Append("C-");
            if (shift) sb.Append("S-");
            if (alt) sb.Append("M-");
            if (command) sb.Append("D-");
            return sb.Append(name).Append('>').ToString();
        }
    }
}
