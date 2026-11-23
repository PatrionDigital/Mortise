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
        // Unity delivers Cmd+V/C/X/A as these named ExecuteCommand events, alongside (or
        // instead of) a KeyDown carrying the same chord. Gating both ValidateCommand and
        // ExecuteCommand on this one list (I5) is what keeps every other command — Cmd+D,
        // Frame Selected, anything else Unity might route through here — falling through
        // un-Used to the rest of Unity instead of being swallowed just because the grid
        // happens to have focus.
        private static readonly string[] HandledCommands = { "Paste", "Copy", "Cut", "SelectAll" };

        private readonly GridRenderer _renderer = new GridRenderer();
        private readonly Func<int> _pointSize;
        private int _controlId;
        private Rect _gridRect;
        private int _cols, _rows;
        private bool _dragging;
        private bool _sentInitialSize;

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
                    // Reset once per attach, not once per host lifetime: a fresh attach starts
                    // at the default 80x24 again and needs its own unconditional first send.
                    if (NvimSession.State != SessionState.Attached) _sentInitialSize = false;
                    if (_renderer.CellSize.x > 0)
                    {
                        _cols = Mathf.Max(1, Mathf.FloorToInt(rect.width / _renderer.CellSize.x));
                        _rows = Mathf.Max(1, Mathf.FloorToInt(rect.height / _renderer.CellSize.y));
                        // The first Layout pass after an attach sends the computed size
                        // unconditionally (I1): GUIUtility.keyboardControl is 0 until the view
                        // is clicked, so gating the very first resize on HasKeyboardFocus left
                        // the grid at attach's 80x24 default — routinely larger than the window
                        // — until the user clicked into it. After that one send, only a focused
                        // host resizes, so two differently-sized hosts don't fight every frame.
                        if (!_sentInitialSize || HasKeyboardFocus)
                        {
                            NvimSession.TryResize(_cols, _rows);
                            _sentInitialSize = true;
                        }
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
                    // Cmd+V/C/X/A also arrive as a plain KeyDown (translating to <D-v> etc.),
                    // as well as through ExecuteCommand's Paste/Copy/Cut/SelectAll below (I5).
                    // Consuming them here, before translation, and leaving Paste to
                    // ExecuteCommand alone is what stops nvim_input from being sent twice for
                    // the same chord. The cost — accepted, not worked around — is that
                    // <D-v>/<D-c>/<D-x>/<D-a> can never be mapped in nvim: Unity claims them
                    // first, same family as the menu-shortcut limitation already documented.
                    if (e.command && (e.keyCode == KeyCode.V || e.keyCode == KeyCode.C || e.keyCode == KeyCode.X || e.keyCode == KeyCode.A))
                    {
                        e.Use();
                        break;
                    }
                    {
                        string keys = KeyTranslator.Translate(e.keyCode, e.character, e.shift, e.control, e.alt, e.command);
                        if (keys != null) NvimSession.Input(keys);
                        e.Use();   // both halves of every press: nothing leaks to the host window
                    }
                    break;

                case EventType.ValidateCommand:
                    if (HasKeyboardFocus && Array.IndexOf(HandledCommands, e.commandName) >= 0) e.Use();
                    break;

                case EventType.ExecuteCommand:
                    // Gated on the same list as ValidateCommand (I5): the previous code called
                    // e.Use() for every ExecuteCommand while focused, silently swallowing
                    // whatever else Unity might route through here.
                    if (!HasKeyboardFocus || Array.IndexOf(HandledCommands, e.commandName) < 0) break;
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
