using System.Threading;
using UnityEditor;
using UnityEngine;

namespace PatrionDigital.Mortise.Editor
{
    internal static class DebugTerminal
    {
        internal static string LastReport { get; private set; }
        private static volatile string s_pendingReport;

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
            new ProcessRunner().RunAsync("/usr/bin/osascript", OsascriptArgumentsFor(shellCommand), NvimPaths.ProjectRoot, CancellationToken.None)
                .ContinueWith(t =>
                {
                    var r = t.IsFaulted ? ProcessResult.NotStarted(t.Exception?.GetBaseException().Message) : t.Result;
                    bool ok = r.Started && r.ExitCode == 0;
                    s_pendingReport = ok
                        ? "[Mortise] Opened a " + what + " in Terminal."
                        : "[Mortise] Could not open a " + what + " (" + (r.Started ? r.StdErr.Trim() : r.LaunchError) +
                          "). If macOS asked about Automation access, allow it and retry. Or run this in a terminal: " + shellCommand;
                });
        }

        private static void Poll()
        {
            string report = s_pendingReport;
            if (report == null) return;
            s_pendingReport = null;
            EditorApplication.update -= Poll;
            Report(report, warn: !report.Contains("Opened"));
        }

        private static void Report(string text, bool warn)
        {
            LastReport = text;
            if (warn) Debug.LogWarning(text); else Debug.Log(text);
        }
    }
}
