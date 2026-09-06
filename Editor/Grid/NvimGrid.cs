using System;
using System.Collections.Generic;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The screen as Neovim describes it through `ext_linegrid`, with no Unity in it.
    /// Applies the events Mortise honours and counts the ones it does not, so an unexpected
    /// event is a number in the settings panel rather than an exception on the drain.
    /// Only grid 1 exists: `ext_multigrid` is not requested.
    /// </summary>
    internal sealed class NvimGrid
    {
        private string[] _text = Array.Empty<string>();
        private int[] _hl = Array.Empty<int>();
        private readonly Dictionary<int, Highlight> _highlights = new Dictionary<int, Highlight>();
        private readonly List<ModeInfo> _modes = new List<ModeInfo>();
        private readonly HashSet<string> _unknown = new HashSet<string>();

        internal int Cols { get; private set; }
        internal int Rows { get; private set; }
        internal int CursorRow { get; private set; }
        internal int CursorCol { get; private set; }
        internal bool Busy { get; private set; }
        internal bool MouseEnabled { get; private set; } = true;
        internal string Title { get; private set; } = "";
        internal Highlight DefaultColors { get; private set; } = Highlight.Default;
        internal IReadOnlyList<ModeInfo> Modes => _modes;
        internal ModeInfo CurrentMode { get; private set; } = ModeInfo.Fallback;
        internal bool Dirty { get; private set; }
        internal int UnknownEvents { get; private set; }
        internal IReadOnlyCollection<string> UnknownEventNames => _unknown;

        internal string CellText(int row, int col) => InRange(row, col) ? _text[row * Cols + col] : " ";
        internal int CellHl(int row, int col) => InRange(row, col) ? _hl[row * Cols + col] : 0;
        internal void ClearDirty() => Dirty = false;

        internal Highlight HighlightFor(int hlId) =>
            hlId != 0 && _highlights.TryGetValue(hlId, out var h) ? h : Highlight.Default;

        private bool InRange(int row, int col) => row >= 0 && col >= 0 && row < Rows && col < Cols;

        /// <param name="redrawArgs">The params of one `redraw` notification: entries of `[name, call, call, ...]`.</param>
        internal void ApplyRedraw(object[] redrawArgs)
        {
            if (redrawArgs == null) return;
            foreach (object entry in redrawArgs)
            {
                if (!(entry is object[] e) || e.Length == 0 || !(e[0] is string name)) continue;
                for (int i = 1; i < e.Length; i++)
                    if (e[i] is object[] call) Apply(name, call);
            }
        }

        private void Apply(string name, object[] a)
        {
            switch (name)
            {
                case "grid_resize": Resize(I(a, 1), I(a, 2)); break;
                case "grid_clear": Fill(); break;
                case "grid_line": Line(I(a, 1), I(a, 2), a.Length > 3 ? a[3] as object[] : null); break;
                case "grid_scroll": Scroll(I(a, 1), I(a, 2), I(a, 3), I(a, 4), I(a, 5)); break;
                case "grid_cursor_goto": CursorRow = I(a, 1); CursorCol = I(a, 2); break;
                case "grid_destroy": break;
                case "hl_attr_define": _highlights[I(a, 0)] = Highlight.FromAttrMap(a.Length > 1 ? a[1] as Dictionary<object, object> : null); break;
                case "default_colors_set":
                    DefaultColors = new Highlight { Foreground = I(a, 0), Background = I(a, 1), Special = I(a, 2) };
                    break;
                case "mode_info_set":
                    _modes.Clear();
                    if (a.Length > 1 && a[1] is object[] list)
                        foreach (object m in list) _modes.Add(ModeInfo.FromMap(m as Dictionary<object, object>));
                    break;
                case "mode_change":
                    { int idx = I(a, 1); CurrentMode = idx >= 0 && idx < _modes.Count ? _modes[idx] : ModeInfo.Fallback; }
                    break;
                case "busy_start": Busy = true; break;
                case "busy_stop": Busy = false; break;
                case "mouse_on": MouseEnabled = true; break;
                case "mouse_off": MouseEnabled = false; break;
                case "set_title": Title = a.Length > 0 ? Convert.ToString(a[0]) : ""; break;
                case "flush": Dirty = true; break;
                // Known and deliberately ignored.
                case "option_set": case "set_icon": case "hl_group_set": case "bell": case "visual_bell":
                case "update_menu": case "suspend": case "chdir": case "win_viewport_margins":
                    break;
                default:
                    UnknownEvents++;
                    _unknown.Add(name);
                    break;
            }
        }

        private static int I(object[] a, int index) =>
            index < a.Length && a[index] is long l ? (int)l : -1;

        private void Resize(int cols, int rows)
        {
            if (cols <= 0 || rows <= 0) return;
            Cols = cols; Rows = rows;
            _text = new string[cols * rows];
            _hl = new int[cols * rows];
            Fill();
        }

        private void Fill()
        {
            for (int i = 0; i < _text.Length; i++) { _text[i] = " "; _hl[i] = 0; }
        }

        private void Line(int row, int colStart, object[] cells)
        {
            if (cells == null || row < 0 || row >= Rows) return;
            int col = colStart;
            int hl = 0;
            foreach (object c in cells)
            {
                if (!(c is object[] cell) || cell.Length == 0) continue;
                string text = cell[0] as string ?? " ";
                if (cell.Length > 1 && cell[1] is long h) hl = (int)h;
                int repeat = cell.Length > 2 && cell[2] is long r ? (int)r : 1;
                for (int k = 0; k < repeat; k++, col++)
                {
                    if (col >= Cols) return;
                    if (col < 0) continue;
                    _text[row * Cols + col] = text;
                    _hl[row * Cols + col] = hl;
                }
            }
        }

        // Semantics from :help ui-event-grid_scroll — rows > 0 moves content up.
        private void Scroll(int top, int bot, int left, int right, int rows)
        {
            top = Math.Max(0, top); bot = Math.Min(Rows, bot);
            left = Math.Max(0, left); right = Math.Min(Cols, right);
            if (bot <= top || right <= left) return;
            if (rows > 0)
            {
                for (int r = top; r < bot - rows; r++) CopyRow(r + rows, r, left, right);
            }
            else if (rows < 0)
            {
                for (int r = bot - 1; r >= top - rows; r--) CopyRow(r + rows, r, left, right);
            }
        }

        private void CopyRow(int from, int to, int left, int right)
        {
            Array.Copy(_text, from * Cols + left, _text, to * Cols + left, right - left);
            Array.Copy(_hl, from * Cols + left, _hl, to * Cols + left, right - left);
        }
    }
}
