using PatrionDigital.Gantry;
using PatrionDigital.Gantry.Editor;
using PatrionDigital.Mortise.Editor;
using UnityEngine;

namespace PatrionDigital.Mortise.GantryTab
{
    /// <summary>
    /// Mortise inside Gantry's window. Gantry discovers this by attribute; Mortise's own
    /// window (<see cref="MortiseWindow"/>) stays primary — this tab shares the same
    /// <see cref="NvimSession"/>, so opening it shows the very session the standalone window
    /// would, not a second one.
    /// <para>
    /// Gantry's <c>DrawActiveTabBody</c> calls <c>Draw(default)</c> — the rect argument
    /// carries nothing — so the tab reserves its own layout space with
    /// <see cref="GUILayoutUtility.GetRect(float, float, GUILayoutOption[])"/>. That call only
    /// returns the real, positioned rect on the Repaint pass; on Layout the layout system is
    /// still measuring and hands back a placeholder. The Repaint rect is cached and reused on
    /// every other pass so mouse and keyboard events land on the same rect that was drawn,
    /// the same Layout-snapshot/Repaint-draw split <see cref="MortiseView"/> itself uses.
    /// </para>
    /// </summary>
    [GantryTab("Mortise", 50)]
    public sealed class MortiseGantryTab : IGantryTab
    {
        private readonly MortiseView _view = new MortiseView(() => MortiseSettings.FontSize);
        private Rect _lastRect;
        private SessionState _state;
        private string _status;

        public string Title => "Mortise";
        public int Order => 50;

        public void OnAttach(IGitHubClient client)
        {
            NvimSession.Changed += RepaintAllGantryWindows;
            NvimSession.Ensure(_view.LastSize.cols, _view.LastSize.rows);
        }

        public void OnDetach() => NvimSession.Changed -= RepaintAllGantryWindows;

        public void Draw(Rect rect)
        {
            if (Event.current.type == EventType.Layout)
            {
                _state = NvimSession.State;
                _status = NvimSession.Status;
            }

            if (_state == SessionState.Failed || _state == SessionState.Stopped)
            {
                GUILayout.Label(_status);
                if (GUILayout.Button("Start", GUILayout.Width(80))) NvimSession.Ensure(_view.LastSize.cols, _view.LastSize.rows);
                return;
            }

            Rect reserved = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type == EventType.Repaint) _lastRect = reserved;
            _view.OnGUI(_lastRect);
        }

        // GantryWindow.RepaintAll() is internal to Gantry's Editor assembly and Gantry grants
        // InternalsVisibleTo only to its own test assembly, so this assembly cannot call it.
        // This repeats its broadcast (see GantryWindow.RepaintAll) with the same public APIs
        // it uses, so every open GantryWindow still repaints when the session's state or grid
        // changes off the regular GUI pass.
        private static void RepaintAllGantryWindows()
        {
            foreach (var w in Resources.FindObjectsOfTypeAll<GantryWindow>()) w.Repaint();
        }
    }
}
