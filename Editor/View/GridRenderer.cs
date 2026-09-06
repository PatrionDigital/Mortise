using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// Draws a <see cref="NvimGrid"/> with IMGUI. Repaint pass only; everything it reads was
    /// applied on the drain, so nothing here can be mid-update or throw.
    /// </summary>
    internal sealed class GridRenderer
    {
        internal Vector2 CellSize { get; private set; }

        private GUIStyle _style;
        private int _styledPointSize = -1;
        private static readonly Color DimOverlay = new Color(0, 0, 0, 0.35f);

        private GUIStyle Style(int pointSize)
        {
            if (_style != null && _styledPointSize == pointSize) return _style;
            _style = new GUIStyle(EditorStyles.label)
            {
                richText = false, wordWrap = false, clipping = TextClipping.Overflow,
                alignment = TextAnchor.UpperLeft, padding = new RectOffset(), margin = new RectOffset(),
                fontSize = pointSize,
            };
            Font face = MonospaceFont.Face(pointSize);
            if (face != null) _style.font = face;
            _styledPointSize = pointSize;
            CellSize = new Vector2(_style.CalcSize(new GUIContent("MMMMMMMMMM")).x / 10f, _style.CalcSize(new GUIContent("M")).y);
            return _style;
        }

        /// <summary>Consecutive cells of one row sharing a highlight id; the pure half of drawing.</summary>
        internal static IEnumerable<(int col, int length, int hl)> Runs(NvimGrid grid, int row)
        {
            if (grid.Cols == 0) yield break;
            int start = 0, hl = grid.CellHl(row, 0);
            for (int c = 1; c <= grid.Cols; c++)
            {
                bool boundary = c == grid.Cols || (grid.CellHl(row, c) != hl && grid.CellText(row, c) != "");
                if (!boundary) continue;
                yield return (start, c - start, hl);
                if (c < grid.Cols) { start = c; hl = grid.CellHl(row, c); }
            }
        }

        internal void Draw(Rect rect, NvimGrid grid, bool focused, int pointSize, bool dimmed)
        {
            var style = Style(pointSize);
            EditorGUI.DrawRect(rect, Rgb(grid.DefaultColors.Background, new Color(0.12f, 0.12f, 0.12f)));
            if (grid.Cols == 0) return;
            var sb = new System.Text.StringBuilder();

            for (int row = 0; row < grid.Rows; row++)
            {
                float y = rect.y + row * CellSize.y;
                if (y > rect.yMax) break;
                foreach (var (col, length, hlId) in Runs(grid, row))
                {
                    var h = grid.HighlightFor(hlId);
                    Color fg = Rgb(h.Foreground, Rgb(grid.DefaultColors.Foreground, Color.white));
                    Color bg = Rgb(h.Background, Rgb(grid.DefaultColors.Background, Color.black));
                    if (h.Reverse) (fg, bg) = (bg, fg);
                    var cellRect = new Rect(rect.x + col * CellSize.x, y, length * CellSize.x, CellSize.y);
                    if (hlId != 0 || h.Reverse) EditorGUI.DrawRect(cellRect, bg);

                    sb.Clear();
                    for (int c = col; c < col + length; c++) sb.Append(grid.CellText(row, c));
                    style.normal.textColor = fg;
                    style.fontStyle = h.Bold && h.Italic ? FontStyle.BoldAndItalic : h.Bold ? FontStyle.Bold : h.Italic ? FontStyle.Italic : FontStyle.Normal;
                    GUI.Label(cellRect, sb.ToString(), style);
                    if (h.Underline || h.Undercurl)
                        EditorGUI.DrawRect(new Rect(cellRect.x, cellRect.yMax - 1, cellRect.width, 1), Rgb(h.Special, fg));
                    if (h.Strikethrough)
                        EditorGUI.DrawRect(new Rect(cellRect.x, cellRect.y + cellRect.height / 2, cellRect.width, 1), fg);
                }
            }

            DrawCursor(rect, grid, focused, style);
            if (dimmed) EditorGUI.DrawRect(rect, DimOverlay);
        }

        private void DrawCursor(Rect rect, NvimGrid grid, bool focused, GUIStyle style)
        {
            if (grid.Busy || grid.CursorRow >= grid.Rows || grid.CursorCol >= grid.Cols) return;
            var cell = new Rect(rect.x + grid.CursorCol * CellSize.x, rect.y + grid.CursorRow * CellSize.y, CellSize.x, CellSize.y);
            Color fg = Rgb(grid.DefaultColors.Foreground, Color.white);
            Color bg = Rgb(grid.DefaultColors.Background, Color.black);
            var mode = grid.CurrentMode;
            float pct = mode.CellPercentage > 0 ? mode.CellPercentage / 100f : 1f;

            if (!focused)
            {
                // Hollow block: the cursor is here, the keyboard is not.
                EditorGUI.DrawRect(new Rect(cell.x, cell.y, cell.width, 1), fg);
                EditorGUI.DrawRect(new Rect(cell.x, cell.yMax - 1, cell.width, 1), fg);
                EditorGUI.DrawRect(new Rect(cell.x, cell.y, 1, cell.height), fg);
                EditorGUI.DrawRect(new Rect(cell.xMax - 1, cell.y, 1, cell.height), fg);
                return;
            }
            switch (mode.CursorShape)
            {
                case "vertical":
                    EditorGUI.DrawRect(new Rect(cell.x, cell.y, Mathf.Max(1, cell.width * pct), cell.height), fg);
                    break;
                case "horizontal":
                    EditorGUI.DrawRect(new Rect(cell.x, cell.yMax - Mathf.Max(1, cell.height * pct), cell.width, Mathf.Max(1, cell.height * pct)), fg);
                    break;
                default:
                    EditorGUI.DrawRect(cell, fg);
                    style.normal.textColor = bg;
                    style.fontStyle = FontStyle.Normal;
                    GUI.Label(cell, grid.CellText(grid.CursorRow, grid.CursorCol), style);
                    break;
            }
        }

        private static Color Rgb(int rgb, Color fallback) =>
            rgb < 0 ? fallback : new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
    }
}
