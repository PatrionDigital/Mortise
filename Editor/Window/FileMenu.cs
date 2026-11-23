using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The header's File dropdown: visual shortcuts for Ex commands a Vim user would type
    /// anyway. Each item runs its command through <see cref="NvimSession.Command"/> and does
    /// nothing else — no key is remapped and nothing is forced with <c>!</c>, so a refusal
    /// (unsaved changes, no file name) is Neovim's own error on its own message line.
    /// <para>
    /// Close is <c>:bd</c>, not <c>:q</c>: quitting the last window quits the server, and the
    /// session this window draws with it.
    /// </para>
    /// </summary>
    internal static class FileMenu
    {
        internal readonly struct Item
        {
            internal readonly string Label;
            /// <summary>What the menu shows beside the label — the command as a user would type it.</summary>
            internal readonly string Hint;
            /// <summary>The Ex command actually sent. Null marks a separator.</summary>
            internal readonly string Command;

            internal Item(string label, string hint, string command) { Label = label; Hint = hint; Command = command; }
            internal bool IsSeparator => Command == null;
        }

        // Vim has no single Ex command for "every listed buffer but this one"; the usual
        // `%bd|e#` idiom reloads the current buffer and loses its cursor and undo state.
        // The loop stops at the first buffer that refuses, which is the error shown.
        private const string CloseOthers =
            "lua for _, b in ipairs(vim.api.nvim_list_bufs()) do " +
            "if b ~= vim.api.nvim_get_current_buf() and vim.bo[b].buflisted then vim.cmd('bd ' .. b) end end";

        internal static readonly Item[] Items =
        {
            new Item("New", ":enew", "enew"),
            new Item("Save", ":w", "w"),
            new Item("Save All", ":wa", "wa"),
            new Item(null, null, null),
            new Item("Close", ":bd", "bd"),
            new Item("Close Others", ":bd others", CloseOthers),
        };

        // "/" would nest a submenu in GenericMenu; no hint contains one.
        internal static string MenuText(Item item) => item.Label + "    " + item.Hint;

        /// <summary>The toolbar button. Disabled unless a session is attached.</summary>
        internal static void DrawButton(bool attached)
        {
            var content = new GUIContent("File", "Shortcuts for common Ex commands; typing them in the grid works exactly as before.");
            Rect rect = GUILayoutUtility.GetRect(content, EditorStyles.toolbarDropDown, GUILayout.Width(44));
            using (new EditorGUI.DisabledScope(!attached))
            {
                if (EditorGUI.DropdownButton(rect, content, FocusType.Passive, EditorStyles.toolbarDropDown))
                    Build().DropDown(rect);
            }
        }

        private static GenericMenu Build()
        {
            var menu = new GenericMenu();
            foreach (Item item in Items)
            {
                if (item.IsSeparator) { menu.AddSeparator(""); continue; }
                string command = item.Command;
                menu.AddItem(new GUIContent(MenuText(item)), false, () => NvimSession.Command(command));
            }
            return menu;
        }
    }
}
