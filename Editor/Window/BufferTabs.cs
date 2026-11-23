using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The strip of file tabs under the header. It is a view of Neovim's own buffer list and
    /// stores nothing: a tab exists because a listed file buffer does, <c>:e</c>, <c>:bn</c>
    /// and <c>:bd</c> typed in the grid move the tabs, and a click on a tab is
    /// <c>:buffer N</c>. Anything that opens a file in the session — the External Script
    /// Editor link, a Markdown link, another package — gets a tab the same way.
    /// <para>
    /// Only ordinary file buffers are tabs (<c>buflisted</c>, empty <c>buftype</c>); a
    /// terminal or a help window is not a file.
    /// </para>
    /// </summary>
    internal sealed class BufferTabs
    {
        internal const float Height = 22f;
        private const float MinTabWidth = 70f, MaxTabWidth = 220f, CloseWidth = 18f;

        internal readonly struct Tab
        {
            internal readonly long Id;
            internal readonly string Path;
            internal readonly string Label;
            internal readonly bool Modified;
            internal readonly bool Current;

            internal Tab(long id, string path, string label, bool modified, bool current)
            { Id = id; Path = path; Label = label; Modified = modified; Current = current; }
        }

        private const string ListLua =
            "local cur = vim.api.nvim_get_current_buf()\n" +
            "local out = {}\n" +
            "for _, b in ipairs(vim.api.nvim_list_bufs()) do\n" +
            "  if vim.bo[b].buflisted and vim.bo[b].buftype == '' then\n" +
            "    out[#out + 1] = { b, vim.api.nvim_buf_get_name(b), vim.bo[b].modified, b == cur }\n" +
            "  end\n" +
            "end\n" +
            "return out";

        // A tab is a file, so it opens in a file window: from a focused terminal split,
        // `:buffer` alone would replace the terminal instead.
        internal const string LeaveTerminalLua =
            "if vim.bo.buftype == 'terminal' then\n" +
            "  for _, w in ipairs(vim.api.nvim_tabpage_list_wins(0)) do\n" +
            "    if vim.bo[vim.api.nvim_win_get_buf(w)].buftype ~= 'terminal' then vim.api.nvim_set_current_win(w) break end\n" +
            "  end\n" +
            "end\n";

        private const string SelectLua = "local id = ...\n" + LeaveTerminalLua + "pcall(vim.cmd, 'buffer ' .. id)";

        private Task<object> _pending;
        private List<Tab> _tabs = new List<Tab>();
        private string _signature = "";
        private float _scroll;
        private long _lastCurrent = -1;
        private static GUIStyle s_tabStyle, s_closeStyle;

        internal IReadOnlyList<Tab> Tabs => _tabs;
        /// <summary>The tab list or any tab's state changed.</summary>
        internal event Action Changed;

        /// <summary>Call regularly from the main thread; starts a request or consumes the last one.</summary>
        internal void Poll()
        {
            if (NvimSession.State != SessionState.Attached)
            {
                _pending = null;
                if (_tabs.Count > 0) { _tabs = new List<Tab>(); _signature = ""; Changed?.Invoke(); }
                return;
            }

            if (_pending != null)
            {
                if (!_pending.IsCompleted) return;
                Task<object> done = _pending;
                _pending = null;
                if (done.Status == TaskStatus.RanToCompletion) Consume(done.Result as object[]);
                else _ = done.Exception;
                return;
            }

            _pending = NvimSession.Request("nvim_exec_lua", ListLua, new object[0]);
        }

        private void Consume(object[] rows)
        {
            // An empty Lua table may arrive as a map, not an array; either way there are no tabs.
            rows = rows ?? new object[0];
            var paths = new List<string>();
            foreach (object row in rows) paths.Add((row as object[])?[1] as string ?? "");
            string[] labels = Labels(paths);

            var tabs = new List<Tab>();
            var signature = new System.Text.StringBuilder();
            for (int i = 0; i < rows.Length; i++)
            {
                if (!(rows[i] is object[] r) || r.Length < 4) continue;
                var tab = new Tab(Convert.ToInt64(r[0]), paths[i], labels[i], r[2] is bool m && m, r[3] is bool c && c);
                tabs.Add(tab);
                signature.Append(tab.Id).Append('|').Append(tab.Path).Append('|').Append(tab.Modified ? 'm' : '-').Append(tab.Current ? 'c' : '-').Append('\n');
            }

            string sig = signature.ToString();
            if (sig == _signature) return;
            _signature = sig;
            _tabs = tabs;
            Changed?.Invoke();
        }

        /// <summary>
        /// A tab's label is its file name; files that share a name get their folder too
        /// (<c>Editor/Foo.cs</c>, <c>Tests/Foo.cs</c>). An unnamed buffer is <c>[No Name]</c>.
        /// </summary>
        internal static string[] Labels(IList<string> paths)
        {
            var names = new string[paths.Count];
            var counts = new Dictionary<string, int>();
            for (int i = 0; i < paths.Count; i++)
            {
                names[i] = string.IsNullOrEmpty(paths[i]) ? "[No Name]" : Path.GetFileName(paths[i].TrimEnd('/'));
                counts[names[i]] = counts.TryGetValue(names[i], out int n) ? n + 1 : 1;
            }
            for (int i = 0; i < paths.Count; i++)
            {
                if (counts[names[i]] < 2 || string.IsNullOrEmpty(paths[i])) continue;
                string dir = Path.GetFileName(Path.GetDirectoryName(paths[i]) ?? "");
                if (!string.IsNullOrEmpty(dir)) names[i] = dir + "/" + names[i];
            }
            return names;
        }

        internal static void Select(long id) => NvimSession.Lua(SelectLua, id);

        /// <summary><c>:bd N</c>, never forced: closing an unsaved file is Neovim's to refuse.</summary>
        internal static void Close(long id) => NvimSession.Command("bd " + id);

        internal void Draw(Rect rect)
        {
            if (s_tabStyle == null)
            {
                s_tabStyle = new GUIStyle(EditorStyles.toolbarButton)
                {
                    alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                    padding = new RectOffset(8, (int)CloseWidth + 2, 0, 0),
                };
                s_closeStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter };
            }
            if (Event.current.type == EventType.Repaint) EditorStyles.toolbar.Draw(rect, false, false, false, false);

            var widths = new float[_tabs.Count];
            float total = 0;
            int current = -1;
            for (int i = 0; i < _tabs.Count; i++)
            {
                widths[i] = Mathf.Clamp(s_tabStyle.CalcSize(new GUIContent(Text(_tabs[i]))).x, MinTabWidth, MaxTabWidth);
                if (_tabs[i].Current) current = i;
                total += widths[i];
            }

            float maxScroll = Mathf.Max(0, total - rect.width);
            Event e = Event.current;
            if (e.type == EventType.ScrollWheel && rect.Contains(e.mousePosition))
            {
                _scroll += (Mathf.Abs(e.delta.x) > Mathf.Abs(e.delta.y) ? e.delta.x : e.delta.y) * 12f;
                e.Use();
            }
            // Bring the current tab into view when it changes, not on every frame: the user
            // may have scrolled away from it on purpose.
            if (current >= 0 && _tabs[current].Id != _lastCurrent)
            {
                _lastCurrent = _tabs[current].Id;
                float left = 0;
                for (int i = 0; i < current; i++) left += widths[i];
                if (left < _scroll) _scroll = left;
                else if (left + widths[current] > _scroll + rect.width) _scroll = left + widths[current] - rect.width;
            }
            _scroll = Mathf.Clamp(_scroll, 0, maxScroll);

            GUI.BeginClip(rect);
            float x = -_scroll;
            for (int i = 0; i < _tabs.Count; i++)
            {
                Tab tab = _tabs[i];
                var tabRect = new Rect(x, 0, widths[i], rect.height);
                var closeRect = new Rect(tabRect.xMax - CloseWidth, 0, CloseWidth, rect.height);
                x += widths[i];

                // The close box sits on top of the tab, so it takes its click first.
                if (e.type == EventType.MouseDown && tabRect.Contains(e.mousePosition)
                    && (e.button == 2 || (e.button == 0 && closeRect.Contains(e.mousePosition))))
                {
                    Close(tab.Id);
                    e.Use();
                }
                bool pressed = GUI.Toggle(tabRect, tab.Current, new GUIContent(Text(tab), tab.Path), s_tabStyle);
                if (pressed && !tab.Current) Select(tab.Id);
                GUI.Label(closeRect, new GUIContent("×", "Close (:bd)"), s_closeStyle);
            }
            GUI.EndClip();
        }

        private static string Text(Tab tab) => tab.Modified ? tab.Label + " ●" : tab.Label;
    }
}
