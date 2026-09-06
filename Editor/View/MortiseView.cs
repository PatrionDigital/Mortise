using System;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// One host's view of the session: draws the grid into the rect it is given and turns
    /// the host's events into <c>nvim_input</c>. Both the window and the Gantry tab own one.
    /// Layout pass snapshots; Repaint pass draws; every other pass is input.
    /// </summary>
    internal sealed class MortiseView
    {
        private readonly GridRenderer _renderer = new GridRenderer();
        private readonly Func<int> _pointSize;
        private int _controlId;
        private Rect _gridRect;
        private int _cols, _rows;
        private bool _dragging;

        internal MortiseView(Func<int> pointSize) { _pointSize = pointSize; }

        internal bool HasKeyboardFocus => _controlId != 0 && GUIUtility.keyboardControl == _controlId;

        /// <summary>The size this host last laid out, for <see cref="NvimSession.Ensure"/>.</summary>
        internal (int cols, int rows) LastSize => (_cols > 0 ? _cols : 80, _rows > 0 ? _rows : 24);

        internal void OnGUI(Rect rect)
        {
            _controlId = GUIUtility.GetControlID(FocusType.Keyboard);
            Event e = Event.current;
            int pointSize = MonospaceFont.PointSize(_pointSize(), EditorStyles.label.fontSize);

            switch (e.type)
            {
                case EventType.Layout:
                    _gridRect = rect;
                    if (_renderer.CellSize.x > 0)
                    {
                        _cols = Mathf.Max(1, Mathf.FloorToInt(rect.width / _renderer.CellSize.x));
                        _rows = Mathf.Max(1, Mathf.FloorToInt(rect.height / _renderer.CellSize.y));
                        // Only a focused host, or the first host to size an unsized grid, asks for a
                        // resize: two hosts of different sizes would otherwise fight every frame.
                        if (HasKeyboardFocus || NvimSession.Grid.Cols == 0) NvimSession.TryResize(_cols, _rows);
                    }
                    break;

                case EventType.Repaint:
                    _renderer.Draw(_gridRect, NvimSession.Grid, HasKeyboardFocus, pointSize, NvimSession.State != SessionState.Attached);
                    break;

                case EventType.MouseDown:
                    if (!rect.Contains(e.mousePosition)) break;
                    GUIUtility.keyboardControl = _controlId;
                    GUIUtility.hotControl = _controlId;
                    _dragging = true;
                    SendMouse(e, "press");
                    e.Use();
                    break;

                case EventType.MouseDrag:
                    if (!_dragging) break;
                    SendMouse(e, "drag");
                    e.Use();
                    break;

                case EventType.MouseUp:
                    if (!_dragging) break;
                    _dragging = false;
                    GUIUtility.hotControl = 0;
                    SendMouse(e, "release");
                    e.Use();
                    break;

                case EventType.ScrollWheel:
                    if (!rect.Contains(e.mousePosition)) break;
                    {
                        var (row, col) = MouseTranslator.Cell(e.mousePosition, _gridRect, _renderer.CellSize, _cols, _rows);
                        string dir = e.delta.y > 0 ? "down" : e.delta.y < 0 ? "up" : e.delta.x > 0 ? "right" : "left";
                        NvimSession.InputMouse("wheel", dir, MouseTranslator.Modifiers(e.shift, e.control, e.alt), row, col);
                        e.Use();
                    }
                    break;

                case EventType.KeyDown:
                    if (!HasKeyboardFocus) break;
                    {
                        string keys = KeyTranslator.Translate(e.keyCode, e.character, e.shift, e.control, e.alt, e.command);
                        if (keys != null) NvimSession.Input(keys);
                        e.Use();   // both halves of every press: nothing leaks to the host window
                    }
                    break;

                case EventType.ValidateCommand:
                    if (HasKeyboardFocus && (e.commandName == "Paste" || e.commandName == "Copy" || e.commandName == "Cut" || e.commandName == "SelectAll"))
                        e.Use();
                    break;

                case EventType.ExecuteCommand:
                    if (!HasKeyboardFocus) break;
                    if (e.commandName == "Paste") NvimSession.Paste(EditorGUIUtility.systemCopyBuffer);
                    // Copy/Cut/SelectAll: Neovim's own operators with clipboard=unnamedplus.
                    e.Use();
                    break;
            }
        }

        private void SendMouse(Event e, string action)
        {
            var (row, col) = MouseTranslator.Cell(e.mousePosition, _gridRect, _renderer.CellSize, _cols, _rows);
            NvimSession.InputMouse(MouseTranslator.Button(e.button), action, MouseTranslator.Modifiers(e.shift, e.control, e.alt), row, col);
        }
    }
}
