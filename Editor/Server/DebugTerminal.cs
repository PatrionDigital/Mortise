using System.Collections.Concurrent;
using System.Threading;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    internal static class DebugTerminal
    {
        internal static string LastReport { get; private set; }

        // A queue, not a single slot: two launches can be in flight at once (a double-click on
        // "Terminal UI", or Debug mode's tail plus a click), and each one's outcome must be
        // reported, not just the last one to land. s_inFlight tracks outstanding workers so Poll
        // knows not to unsubscribe while one is still running but hasn't enqueued yet.
        private static readonly ConcurrentQueue<(string text, bool ok)> s_reports = new ConcurrentQueue<(string text, bool ok)>();
        private static int s_inFlight;

        internal static string OsascriptArgumentsFor(string shellCommand) =>
            ShellScripts.BuildTerminalArguments(ShellScripts.BuildTerminalScript(shellCommand));

        /// <summary>A full second UI on the same server, in Terminal.app.</summary>
        internal static void AttachRemoteUi() =>
            Launch(ShellScripts.BuildRemoteUiCommand(ProcessRunner.ResolveExecutable("nvim"), NvimPaths.Socket), "terminal UI");

        /// <summary>Debug mode: watch the headless server's stderr as it happens.</summary>
        internal static void OpenStderrTail() =>
            Launch(ShellScripts.BuildTailCommand(NvimPaths.StderrLog), "stderr tail");

        private static void Launch(string shellCommand, string what)
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                Report("[Mortise] Opening a " + what + " is macOS-only here. Run this in a terminal: " + shellCommand, warn: true);
                return;
            }
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;    // subscribed on the main thread, before the worker exists
            Interlocked.Increment(ref s_inFlight);
            new ProcessRunner().RunAsync("/usr/bin/osascript", OsascriptArgumentsFor(shellCommand), NvimPaths.ProjectRoot, CancellationToken.None)
                .ContinueWith(t =>
                {
                    var r = t.IsFaulted ? ProcessResult.NotStarted(t.Exception?.GetBaseException().Message) : t.Result;
                    bool ok = r.Started && r.ExitCode == 0;
                    string text = ok
                        ? "[Mortise] Opened a " + what + " in Terminal."
                        : "[Mortise] Could not open a " + what + " (" + (r.Started ? r.StdErr.Trim() : r.LaunchError) +
                          "). If macOS asked about Automation access, allow it and retry. Or run this in a terminal: " + shellCommand;
                    s_reports.Enqueue((text, ok));
                    Interlocked.Decrement(ref s_inFlight);
                });
        }

        private static void Poll()
        {
            DrainForTests();
            if (s_reports.IsEmpty && Volatile.Read(ref s_inFlight) == 0)
                EditorApplication.update -= Poll;
        }

        // Test seam: enqueues a report the same way a launch's continuation would, without
        // actually launching anything.
        internal static void EnqueueForTests(string text, bool ok) => s_reports.Enqueue((text, ok));

        // Test seam: runs the same drain loop Poll uses (so both queued items land, in order,
        // and LastReport ends on the most recent one) and returns how many were drained.
        internal static int DrainForTests()
        {
            int count = 0;
            while (s_reports.TryDequeue(out var item))
            {
                Report(item.text, warn: !item.ok);
                count++;
            }
            return count;
        }

        private static void Report(string text, bool warn)
        {
            LastReport = text;
            if (warn) Debug.LogWarning(text); else Debug.Log(text);
        }
    }
}
