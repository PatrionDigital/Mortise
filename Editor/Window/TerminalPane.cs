namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The header's Terminal button: a shell in a split along the bottom of the grid. It is
    /// Neovim's own <c>:terminal</c>, not an emulator of Mortise's — the grid already draws
    /// it, in full colour, and it needs no pty helper. The price is that it is a Neovim
    /// window: keys go to the shell while in Terminal mode, and <c>Ctrl-\ Ctrl-n</c> leaves
    /// it, as in any <c>:terminal</c>.
    /// <para>
    /// One shell per server, kept in <c>g:mortise_term_buf</c> so it survives a domain
    /// reload and an Editor restart along with the server. The button hides the split
    /// without ending the shell and shows the same shell again; a shell that has exited is
    /// replaced by a new one. The buffer is unlisted, so it is not a file tab.
    /// </para>
    /// </summary>
    internal static class TerminalPane
    {
        // Returns 'shown' or 'hidden'.
        internal const string ToggleLua =
            "local buf = vim.g.mortise_term_buf\n" +
            "local function alive(b)\n" +
            "  if not b or not vim.api.nvim_buf_is_valid(b) or vim.bo[b].buftype ~= 'terminal' then return false end\n" +
            "  return vim.fn.jobwait({ vim.bo[b].channel }, 0)[1] == -1\n" +
            "end\n" +
            "if alive(buf) then\n" +
            "  for _, w in ipairs(vim.api.nvim_tabpage_list_wins(0)) do\n" +
            "    if vim.api.nvim_win_get_buf(w) == buf then\n" +
            // The last window cannot be closed; show an empty buffer in it instead.
            "      if not pcall(vim.api.nvim_win_close, w, false) then vim.api.nvim_set_current_win(w) vim.cmd('enew') end\n" +
            "      vim.cmd('stopinsert')\n" +
            "      return 'hidden'\n" +
            "    end\n" +
            "  end\n" +
            "elseif buf and vim.api.nvim_buf_is_valid(buf) then\n" +
            "  pcall(vim.api.nvim_buf_delete, buf, { force = true })\n" +
            "  buf = nil\n" +
            "end\n" +
            "vim.cmd('botright ' .. math.max(5, math.floor(vim.o.lines / 3)) .. 'split')\n" +
            "if alive(buf) then\n" +
            "  vim.api.nvim_win_set_buf(0, buf)\n" +
            "else\n" +
            "  vim.cmd('terminal')\n" +
            "  vim.g.mortise_term_buf = vim.api.nvim_get_current_buf()\n" +
            "  vim.bo.buflisted = false\n" +
            "end\n" +
            "vim.cmd('startinsert')\n" +
            "return 'shown'";

        internal static void Toggle() => NvimSession.Lua(ToggleLua);
    }
}
