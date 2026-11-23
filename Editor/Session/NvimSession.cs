using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// The one session per project: a state machine driven from <c>EditorApplication.update</c>,
    /// which is also the only thread that touches the grid or Unity. Requests are started
    /// here and their tasks polled here; nothing awaits on a worker.
    /// </summary>
    internal static class NvimSession
    {
        private const float StartTimeoutSeconds = 15f;
        private static readonly float[] ReconnectDelays = { 1f, 2f, 4f };

        internal static SessionState State { get; private set; } = SessionState.Stopped;
        internal static string Status { get; private set; } = "not started";
        internal static string LastError { get; private set; }
        internal static NvimGrid Grid { get; private set; } = new NvimGrid();
        internal static long ChannelId { get; private set; }
        internal static bool Spawned { get; private set; }
        internal static int RequestedCols { get; private set; } = 80;
        internal static int RequestedRows { get; private set; } = 24;
        internal static int WritesSeen { get; private set; }
        internal static string LastWrittenPath { get; private set; }
        internal static event Action Changed;

        private static NvimClient s_client;
        private static Task<object> s_handshake;
        private static double s_deadline;
        private static int s_reconnects;
        private static (string path, int line, int col)? s_pendingOpen;
        private static bool s_wantAttached;
        private static bool s_uiAttachSent;
        private static int s_lastSentCols = -1, s_lastSentRows = -1;

        [InitializeOnLoadMethod]
        private static void Boot()
        {
            EditorApplication.update -= Update;
            EditorApplication.update += Update;
            AssemblyReloadEvents.beforeAssemblyReload += Detach;
            EditorApplication.quitting += Stop;
        }

        internal static void Ensure(int cols, int rows)
        {
            if (cols > 0 && rows > 0) { RequestedCols = cols; RequestedRows = rows; }
            s_wantAttached = true;
            // A manual retry after a give-up (Stopped) or a hard failure (Failed) starts the
            // reconnect ladder fresh. Nothing else resets the counter once FailOrRetry has
            // walked it up (I4), so without this a user pressing Start again after "gave up
            // reconnecting" would inherit a stale count and could give up again after a single
            // further failure instead of getting the full ladder.
            if (State == SessionState.Stopped || State == SessionState.Failed) s_reconnects = 0;
            if (State == SessionState.Attached || State == SessionState.Connecting || State == SessionState.Starting) return;
            Connect();
        }

        private static void Connect()
        {
            string socket = NvimPaths.Socket;
            var client = NvimServer.TryConnect(socket);
            if (client != null) { BeginHandshake(client, adopted: true); return; }

            string nvim = ProcessRunner.ResolveExecutable("nvim");
            // Checked here rather than left to Spawn (I3): the start script backgrounds
            // `/bin/sh` and unconditionally exits 0 whether or not nvim itself was found (see
            // NvimServer.Spawn's comment), so a missing binary used to surface only as "nvim
            // did not come up within 15s" after the full Starting-state timeout. Fail at once.
            if (!File.Exists(nvim))
            {
                FailOrRetry("nvim not found on PATH or in the usual prefixes (Homebrew, MacPorts, ~/.local/bin); set its path in Settings.");
                return;
            }
            var result = NvimServer.Spawn(nvim, socket);
            if (!result.Started || result.ExitCode != 0)
            {
                FailOrRetry("could not start nvim: " + (result.Started ? result.StdErr : result.LaunchError));
                return;
            }
            Spawned = true;
            if (MortiseSettings.DebugMode) DebugTerminal.OpenStderrTail();
            Set(SessionState.Starting, "starting nvim");
            s_deadline = EditorApplication.timeSinceStartup + StartTimeoutSeconds;
        }

        private static void BeginHandshake(NvimClient client, bool adopted)
        {
            s_client = client;
            s_uiAttachSent = false;
            // Re-derived here, not just cleared (C1): Spawned is a static, so a domain reload
            // zeroes it along with everything else, and every reconnect after the first
            // recompile arrives through this `adopted` branch — this session's own pid record,
            // same as any other server it might be adopting — even when Mortise itself started
            // the process. A one-way clear meant Spawned could never become true again after
            // the first recompile, so Stop() stopped sending `qa` and the settings panel read
            // "server was not started by Mortise" for the rest of the Editor session. The pid
            // record on disk is the truth (same check the Stop button and settings panel use),
            // so re-read it every time rather than only clearing.
            if (adopted) Spawned = NvimServer.SpawnedIsAlive();
            Set(SessionState.Connecting, adopted ? "attaching to running nvim" : "attaching");
            s_handshake = client.Request("nvim_get_api_info");
        }

        private static void Update()
        {
            switch (State)
            {
                case SessionState.Starting:
                    {
                        var client = NvimServer.TryConnect(NvimPaths.Socket);
                        if (client != null) BeginHandshake(client, adopted: false);
                        else if (EditorApplication.timeSinceStartup > s_deadline)
                            FailOrRetry("nvim did not come up within " + StartTimeoutSeconds + "s; see " + NvimPaths.StderrLog);
                        break;
                    }
                case SessionState.Connecting:
                    if (!s_uiAttachSent)
                    {
                        if (s_handshake == null || !s_handshake.IsCompleted) break;
                        if (s_handshake.IsFaulted) { FailOrRetry("handshake failed: " + s_handshake.Exception?.InnerException?.Message); break; }
                        BeginAttach((object[])s_handshake.Result);
                        break;
                    }
                    // ui_attach and the write hook are in flight; keep draining until nvim's
                    // initial redraw resizes the grid, so State only becomes Attached once the
                    // grid actually has something in it (nvim_ui_attach itself is fire-and-forget,
                    // so its response proves nothing about the redraw that follows it).
                    Drain();
                    // Drain() can run WrittenHandler synchronously (AssetDatabase.Refresh can
                    // trigger an immediate domain reload), which calls Detach() and nulls
                    // s_client — re-check before touching it again rather than assume this
                    // branch is still live once Drain() returns.
                    if (s_client == null) break;
                    if (!s_client.IsConnected) { HandleDisconnect(); break; }
                    if (Grid.Cols > 0 && Grid.Rows > 0)
                    {
                        Set(SessionState.Attached, "attached (channel " + ChannelId + ")");
                        if (s_pendingOpen.HasValue) { var p = s_pendingOpen.Value; s_pendingOpen = null; OpenFile(p.path, p.line, p.col); }
                    }
                    else if (EditorApplication.timeSinceStartup > s_deadline)
                        FailOrRetry("nvim_ui_attach sent but no redraw arrived within " + StartTimeoutSeconds + "s");
                    break;
                case SessionState.Attached:
                    Drain();
                    if (s_client != null && !s_client.IsConnected) HandleDisconnect();
                    break;
                case SessionState.Disconnected:
                    if (!s_wantAttached || EditorApplication.timeSinceStartup < s_deadline) break;
                    // No give-up check here (I4): the only ways into Disconnected are
                    // HandleDisconnect, which always resets s_reconnects to 0, and FailOrRetry's
                    // retry branch, which only re-enters Disconnected while s_reconnects is
                    // still below ReconnectDelays.Length — once it reaches Length, FailOrRetry
                    // sets Stopped directly instead. So this branch never sees a count at or
                    // past the limit; a duplicate check here was dead code. FailOrRetry alone
                    // owns the give-up transition.
                    s_reconnects++;
                    s_deadline = EditorApplication.timeSinceStartup + ReconnectDelays[Math.Min(s_reconnects, ReconnectDelays.Length - 1)];
                    Connect();
                    break;
            }
        }

        /// <summary>A live connection died (adopted server exited, socket reset, ...). Always
        /// restarts the reconnect ladder fresh: this is a new problem, not an attempt that
        /// never got off the ground (that's <see cref="FailOrRetry"/>).</summary>
        private static void HandleDisconnect()
        {
            LastError = s_client.DisconnectReason;
            DisposeClient();
            Set(SessionState.Disconnected, "connection lost: " + LastError);
            s_reconnects = 0;
            s_deadline = EditorApplication.timeSinceStartup + ReconnectDelays[0];
        }

        /// <summary>
        /// An attempt to reach nvim (spawn, the Starting wait, the handshake, or the wait for
        /// the first redraw) came back empty. The first attempt (<c>s_reconnects == 0</c>)
        /// still reports <see cref="SessionState.Failed"/>, same as before this existed. Once
        /// the Disconnected branch above has kicked off an automatic retry
        /// (<c>s_reconnects &gt; 0</c>), a further failure returns to Disconnected for the next
        /// rung instead — Failed would otherwise be unreachable-from-retry dead code, since
        /// every retry either lands here or in Attached (which resets the ladder itself).
        /// </summary>
        private static void FailOrRetry(string why)
        {
            if (s_reconnects == 0) { Fail(why); return; }
            LastError = why;
            DisposeClient();
            if (s_reconnects < ReconnectDelays.Length)
            {
                Set(SessionState.Disconnected, "reconnect attempt " + s_reconnects + " of " + ReconnectDelays.Length + " failed: " + why);
                s_deadline = EditorApplication.timeSinceStartup + ReconnectDelays[Math.Min(s_reconnects, ReconnectDelays.Length - 1)];
                return;
            }
            Set(SessionState.Stopped, "gave up reconnecting; press Start");
        }

        private static void BeginAttach(object[] apiInfo)
        {
            ChannelId = apiInfo != null && apiInfo.Length > 0 && apiInfo[0] is long c ? c : 0;
            Grid = new NvimGrid();
            // Forgotten here (I2): TryResize's "last sent" size is per-server-connection, not
            // per-process-lifetime, so a fresh attach has to forget whatever an earlier
            // connection last sent or an unchanged-looking Layout pass right after reconnecting
            // would wrongly skip resending the current size to the new channel.
            s_lastSentCols = -1; s_lastSentRows = -1;
            Fire(s_client.Request("nvim_ui_attach", RequestedCols, RequestedRows,
                new Dictionary<string, object> { ["rgb"] = true, ["ext_linegrid"] = true }), "nvim_ui_attach");
            Fire(s_client.Request("nvim_exec_lua", WriteHookLua, new object[] { ChannelId }), "nvim_exec_lua (write hook)");
            s_uiAttachSent = true;
            s_deadline = EditorApplication.timeSinceStartup + StartTimeoutSeconds;
            Set(SessionState.Connecting, "attaching (channel " + ChannelId + ")");
        }

        // Installed per channel and cleared on every attach, so a server outliving many Editor
        // sessions does not accumulate hooks for channels that are gone.
        private const string WriteHookLua =
            "local chan = ...\n" +
            "for _, g in ipairs(vim.fn.getcompletion('MortiseChan', 'augroup')) do pcall(vim.api.nvim_del_augroup_by_name, g) end\n" +
            "local group = vim.api.nvim_create_augroup('MortiseChan' .. chan, { clear = true })\n" +
            "vim.api.nvim_create_autocmd('BufWritePost', { group = group, callback = function(a)\n" +
            "  pcall(vim.rpcnotify, chan, 'mortise_written', vim.fn.fnamemodify(a.file, ':p'))\n" +
            "end })\n";

        private static void Drain()
        {
            if (s_client == null) return;
            s_client.Drain((method, args) =>
            {
                if (method == "redraw") Grid.ApplyRedraw(args);
                else if (method == "mortise_written")
                {
                    WritesSeen++;
                    LastWrittenPath = args.Length > 0 ? args[0] as string : null;
                    OnWritten(LastWrittenPath);
                }
            });
            if (Grid.Dirty) { Grid.ClearDirty(); Changed?.Invoke(); }
        }

        /// <summary>What saving in any external editor causes: Unity re-imports. Skipped under test (no project).</summary>
        internal static Action<string> WrittenHandler = path => { if (!Application.isBatchMode) AssetDatabase.Refresh(); };
        private static void OnWritten(string path) => WrittenHandler?.Invoke(path);

        /// <summary>
        /// Logs a fire-and-forget request's fault instead of discarding it silently. The
        /// continuation is unobserved by design (nothing here awaits a worker), so this is the
        /// only place those errors — a bad Lua string, nvim rejecting a resize — ever surface.
        /// <c>Debug.LogWarning</c> is thread-safe, so this may run on the pool rather than the
        /// main thread; it touches nothing but the console.
        /// </summary>
        private static void Fire(Task<object> task, string method) =>
            task.ContinueWith(t => Debug.LogWarning("[Mortise] " + method + ": " + t.Exception?.GetBaseException().Message),
                TaskContinuationOptions.OnlyOnFaulted);

        // ---------- input ----------

        internal static void Input(string keys)
        {
            if (State != SessionState.Attached || string.IsNullOrEmpty(keys)) return;
            Fire(s_client.Request("nvim_input", keys), "nvim_input");
        }

        internal static void InputMouse(string button, string action, string modifier, int row, int col)
        {
            if (State != SessionState.Attached) return;
            Fire(s_client.Request("nvim_input_mouse", button, action, modifier ?? "", 0, row, col), "nvim_input_mouse");
        }

        internal static void Paste(string text)
        {
            if (State != SessionState.Attached || string.IsNullOrEmpty(text)) return;
            Fire(s_client.Request("nvim_paste", text, true, -1), "nvim_paste");
        }

        internal static void TryResize(int cols, int rows)
        {
            if (cols <= 0 || rows <= 0) return;
            RequestedCols = cols; RequestedRows = rows;
            if (State != SessionState.Attached) return;
            // Compared against what THIS host last sent, not Grid.Cols/Rows (I2): a second,
            // smaller UI attached to the same server pins the shared grid to its size, so every
            // Layout pass from a larger host would see Grid.Cols/Rows stuck below what it just
            // asked for and re-send nvim_ui_try_resize on every single frame.
            if (cols == s_lastSentCols && rows == s_lastSentRows) return;
            s_lastSentCols = cols; s_lastSentRows = rows;
            Fire(s_client.Request("nvim_ui_try_resize", cols, rows), "nvim_ui_try_resize");
        }

        internal static void OpenFile(string path, int line, int column)
        {
            if (State != SessionState.Attached) { s_pendingOpen = (path, line, column); return; }
            int l = Math.Max(1, line), c = Math.Max(1, column);
            Fire(s_client.Request("nvim_exec_lua",
                "local p, l, c = ...\n" + BufferTabs.LeaveTerminalLua + "vim.cmd('edit ' .. vim.fn.fnameescape(p))\npcall(vim.api.nvim_win_set_cursor, 0, { l, c - 1 })",
                new object[] { path, l, c }), "nvim_exec_lua (open file)");
        }

        // pcall, then echo: an Ex error raised over RPC comes back as an RPC error and never
        // reaches the message line, so a refused command would look like nothing happened.
        // The greedy match keeps the innermost E-code when the command was itself Lua and
        // the error arrives wrapped (E5108: ... Vim(bdelete):E89: ...).
        private const string CommandLua =
            "local c = ...\n" +
            "local ok, err = pcall(vim.cmd, c)\n" +
            "if not ok then\n" +
            "  local m = tostring(err)\n" +
            "  m = m:match('.*(E%d+:[^\\n]*)') or m\n" +
            "  vim.api.nvim_echo({ { m, 'ErrorMsg' } }, true, {})\n" +
            "end";

        /// <summary>
        /// Runs one Ex command (no leading colon) as if typed, without touching the current
        /// mode. When Neovim refuses it, the error is shown on Neovim's message line.
        /// </summary>
        internal static void Command(string ex)
        {
            if (State != SessionState.Attached || string.IsNullOrEmpty(ex)) return;
            Fire(s_client.Request("nvim_exec_lua", CommandLua, new object[] { ex }), "nvim_exec_lua (command)");
        }

        /// <summary>Runs Lua on the server and forgets it; a failure is a console warning.</summary>
        internal static void Lua(string code, params object[] args)
        {
            if (State != SessionState.Attached) return;
            Fire(s_client.Request("nvim_exec_lua", code, args ?? new object[0]), "nvim_exec_lua");
        }

        internal static Task<object> Request(string method, params object[] args) =>
            State == SessionState.Attached ? s_client.Request(method, args) : null;

        // ---------- lifecycle ----------

        /// <summary>Closes our UI channel and nothing else; the server keeps running. Called before a domain reload.</summary>
        internal static void Detach()
        {
            DisposeClient();
            s_lastSentCols = -1; s_lastSentRows = -1;   // I2: forget what was sent to the channel that's gone
            Set(SessionState.Stopped, "detached");
        }

        /// <summary>Asks a server we spawned to quit (`qa`, so unsaved buffers make it refuse and stay), then detaches.</summary>
        internal static void Stop()
        {
            s_wantAttached = false;
            if (Spawned && s_client != null && s_client.IsConnected)
                s_client.Notify("nvim_command", "qa");
            Detach();
        }

        private static void Fail(string why)
        {
            LastError = why;
            DisposeClient();
            Set(SessionState.Failed, why);
            Debug.LogWarning("[Mortise] " + why);
        }

        private static void DisposeClient()
        {
            s_client?.Dispose();
            s_client = null;
            s_handshake = null;
        }

        private static void Set(SessionState state, string status)
        {
            State = state; Status = status;
            Changed?.Invoke();
        }

        internal static void ResetForTests()
        {
            DisposeClient();
            State = SessionState.Stopped; Status = "reset"; LastError = null; Spawned = false;
            Grid = new NvimGrid(); s_pendingOpen = null; s_wantAttached = false; s_uiAttachSent = false;
            s_reconnects = 0; WritesSeen = 0; LastWrittenPath = null;
            s_lastSentCols = -1; s_lastSentRows = -1;
        }

        internal static void KillForTests()
        {
            if (s_client != null && s_client.IsConnected) s_client.Notify("nvim_command", "qa!");
            DisposeClient();
            NvimServer.KillSpawned();
            ResetForTests();
        }
    }
}
