using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// What the window's Markdown Preview toggle is looking at. It asks Neovim about the
    /// current buffer a few times a second — whether it is Markdown, and, while the preview
    /// is on, its text whenever the buffer or its change count differs from what was last
    /// sent. The text is the live buffer, so unsaved edits are previewed too.
    /// <para>
    /// Polling, not an autocmd: there is one question, it is cheap, and a poll cannot be
    /// lost across a reconnect or left behind in a server the user keeps for weeks.
    /// </para>
    /// </summary>
    internal sealed class MarkdownPreview
    {
        // want, lastBuf, lastTick -> { buf, tick, isMarkdown, name, text | false }.
        // `false`, not nil: a trailing nil would shorten the array on the wire.
        private const string SnapshotLua =
            "local want, lastBuf, lastTick = ...\n" +
            "local b = vim.api.nvim_get_current_buf()\n" +
            "local tick = vim.api.nvim_buf_get_changedtick(b)\n" +
            "local name = vim.api.nvim_buf_get_name(b)\n" +
            "local lower = name:lower()\n" +
            "local md = vim.bo[b].filetype == 'markdown' or lower:match('%.md$') ~= nil or lower:match('%.markdown$') ~= nil\n" +
            "local text = false\n" +
            "if want and md and (b ~= lastBuf or tick ~= lastTick) then\n" +
            "  text = table.concat(vim.api.nvim_buf_get_lines(b, 0, -1, false), '\\n')\n" +
            "end\n" +
            "return { b, tick, md, name, text }";

        private Task<object> _pending;
        private long _buffer = -1, _tick = -1;

        /// <summary>The toggle. It turns itself off when the current buffer stops being Markdown.</summary>
        internal bool On { get; private set; }
        internal bool IsMarkdown { get; private set; }
        /// <summary>The previewed buffer's file path, or empty for an unnamed buffer.</summary>
        internal string BufferName { get; private set; } = "";
        internal string Text { get; private set; }

        /// <summary>New text to draw; the argument is true when it is a different buffer's.</summary>
        internal event Action<bool> TextChanged;
        /// <summary><see cref="On"/> or <see cref="IsMarkdown"/> changed.</summary>
        internal event Action StateChanged;

        internal void Set(bool on)
        {
            if (on == On) return;
            On = on;
            // Forget what was sent, so the next poll returns the text even if nothing changed.
            _buffer = -1; _tick = -1;
            StateChanged?.Invoke();
        }

        /// <summary>Call regularly from the main thread; starts a request or consumes the last one.</summary>
        internal void Poll()
        {
            if (NvimSession.State != SessionState.Attached) { _pending = null; return; }

            if (_pending != null)
            {
                if (!_pending.IsCompleted) return;
                Task<object> done = _pending;
                _pending = null;
                if (done.Status == TaskStatus.RanToCompletion) Consume(done.Result as object[]);
                else _ = done.Exception;      // observed; the next poll simply asks again
                return;
            }

            _pending = NvimSession.Request("nvim_exec_lua", SnapshotLua, new object[] { On, _buffer, _tick });
        }

        private void Consume(object[] reply)
        {
            if (reply == null || reply.Length < 5) return;
            long buffer = Convert.ToInt64(reply[0]), tick = Convert.ToInt64(reply[1]);
            bool markdown = reply[2] is bool b && b;
            BufferName = reply[3] as string ?? "";

            bool stateChanged = markdown != IsMarkdown;
            IsMarkdown = markdown;
            if (!markdown && On) { On = false; _buffer = -1; _tick = -1; stateChanged = true; }
            if (stateChanged) StateChanged?.Invoke();

            if (On && reply[4] is string text)
            {
                bool otherBuffer = buffer != _buffer;
                _buffer = buffer; _tick = tick;
                Text = text;
                TextChanged?.Invoke(otherBuffer);
            }
        }

        /// <summary>
        /// A clicked link: web and mail addresses go to the system, a path to an existing
        /// file opens in Neovim (relative to the previewed file), and an in-page anchor does
        /// nothing.
        /// </summary>
        internal void Open(string link) => OpenLink(link, BufferName, Application.OpenURL, p => NvimSession.OpenFile(p, 1, 1));

        internal static void OpenLink(string link, string fromFile, Action<string> openUrl, Action<string> openFile)
        {
            if (string.IsNullOrWhiteSpace(link)) return;
            link = link.Trim();
            if (link.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || link.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || link.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            {
                openUrl(link);
                return;
            }

            int hash = link.IndexOf('#');
            string path = Uri.UnescapeDataString(hash >= 0 ? link.Substring(0, hash) : link);
            if (path.Length == 0 || path.Contains("://")) return;
            try
            {
                if (!Path.IsPathRooted(path))
                {
                    string dir = string.IsNullOrEmpty(fromFile) ? null : Path.GetDirectoryName(fromFile);
                    if (string.IsNullOrEmpty(dir)) return;
                    path = Path.GetFullPath(Path.Combine(dir, path));
                }
                if (File.Exists(path)) openFile(path);
            }
            catch (ArgumentException) { /* not a path */ }
        }
    }
}
