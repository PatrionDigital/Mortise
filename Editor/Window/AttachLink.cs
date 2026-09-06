namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The one-liner the window header offers: pasted into any terminal on this machine it
    /// opens (or re-joins, `-A`) a tmux session whose one pane is a full terminal UI on the
    /// same headless server the window is drawing. Local only: the server listens on a Unix
    /// socket and nothing here changes that. The remote form is a deferred task in the plan.
    /// </summary>
    internal static class AttachLink
    {
        internal static string TmuxSessionName(string socketName) => "nvim-" + socketName;

        // Double-quoted on the outside so the inner single quotes stay readable when pasted.
        internal static string Command(string nvimPath, string socket, string socketName) =>
            "tmux new-session -A -s " + ShellScripts.Quote(TmuxSessionName(socketName)) + " " +
            ShellScripts.DoubleQuote(ShellScripts.BuildRemoteUiCommand(nvimPath, socket));
    }
}
