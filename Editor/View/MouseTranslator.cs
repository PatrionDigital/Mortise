using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    internal static class MouseTranslator
    {
        internal static (int row, int col) Cell(Vector2 position, Rect gridRect, Vector2 cellSize, int cols, int rows)
        {
            int col = cellSize.x > 0 ? Mathf.FloorToInt((position.x - gridRect.x) / cellSize.x) : 0;
            int row = cellSize.y > 0 ? Mathf.FloorToInt((position.y - gridRect.y) / cellSize.y) : 0;
            return (Mathf.Clamp(row, 0, Mathf.Max(0, rows - 1)), Mathf.Clamp(col, 0, Mathf.Max(0, cols - 1)));
        }

        internal static string Button(int unityButton) => unityButton == 1 ? "right" : unityButton == 2 ? "middle" : "left";

        internal static string Modifiers(bool shift, bool control, bool alt)
        {
            var parts = new System.Collections.Generic.List<string>(3);
            if (shift) parts.Add("S");
            if (control) parts.Add("C");
            if (alt) parts.Add("A");
            return string.Join("-", parts);
        }
    }
}
