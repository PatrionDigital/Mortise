#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    /// <summary>
    /// Runs generated shell and observes what the OS did about it.
    /// <para>
    /// Exists because "the generated text says X" and "a shell does X" are different claims,
    /// and every expensive bug in this area has lived in the gap between them: a marker that
    /// reached no command line (Gantry #325), an unbounded write that read fine (Gantry #331),
    /// a failed write indistinguishable from a delivery (Gantry #336's review), a bound that
    /// killed a healthy turn (Gantry #337). Each was invisible to an assertion on the string
    /// and obvious the moment a shell ran it. See Gantry #338 for the rule: any generated
    /// shell whose point is a process's BEHAVIOUR gets at least one test that runs it.
    /// </para>
    /// <para>
    /// POSIX-only, like the scripts themselves.
    /// </para>
    /// </summary>
    internal static class ShellHarness
    {
        internal static string NewTempDir(string prefix) => TestFixtures.NewTempDir(prefix);

        /// <summary>
        /// Run to completion and return the exit status. Bounded twice over: the script bounds
        /// itself, and this refuses to wait for it forever if it does not — a test that hangs
        /// the editor is the one failure worse than the bug it was chasing.
        /// </summary>
        internal static int Run(string exe, string arguments) => Run(exe, arguments, out _);

        internal static int Run(string exe, string arguments, out string stdout)
        {
            using var p = new Process
            {
                StartInfo = new ProcessStartInfo(exe, arguments)
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                },
            };
            p.Start();
            string outText = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(20_000))
            {
                try { p.Kill(); } catch (System.Exception) { }
                Assert.Fail($"{exe} did not exit within 20s");
            }
            stdout = outText;
            return p.ExitCode;
        }

        /// <summary>
        /// A long-lived stand-in process wearing <paramref name="marker"/> in its command line.
        /// <para>
        /// The trailing <c>: marker</c> has to be a second statement rather than a comment, for
        /// the reason Gantry #325 established: <c>sh -c</c> given a single simple command execs
        /// it directly, and a comment is consumed by the parser and reaches no command line.
        /// </para>
        /// </summary>
        internal static Process StartMarked(string marker, int seconds = 300)
        {
            var p = Process.Start("/bin/sh", $"-c \"sleep {seconds}; : {marker}\"");
            // The fork has to have happened before anything can observe the marker or the child.
            WaitUntil(() => ChildrenOf(p.Id).Count > 0, 5_000);
            return p;
        }

        /// <summary>
        /// Runs a multi-line script from a file rather than through <c>sh -c "…"</c>.
        /// <para>
        /// Anything with newlines or nested quoting has to go this way: the <c>-c "…"</c>
        /// form crosses Mono's argv splitter, which has its own opinion about the quotes
        /// inside the payload — so the thing under test would be the splitter rather than
        /// the script.
        /// </para>
        /// </summary>
        internal static int RunScript(string text, out string stdout)
        {
            string path = Path.Combine(NewTempDir("claunity-script-"), "script.sh");
            File.WriteAllText(path, text);
            try { return Run("/bin/sh", ShellScripts.Quote(path), out stdout); }
            finally
            {
                try { Directory.Delete(Path.GetDirectoryName(path), true); }
                catch (System.Exception) { }
            }
        }

        /// <summary>
        /// A pid's start time as <c>ps</c> prints it, via the product's own fragment — so a
        /// test builds records the real check will accept rather than ones in a format it
        /// has stopped producing.
        /// </summary>
        internal static string StartTimeOf(int pid) =>
            PsField(ProcessRecord.StartTimeOf(pid.ToString()));

        internal static bool IsAlive(int pid) =>
            Run("/bin/sh", $"-c \"kill -0 {pid} 2>/dev/null\"") == 0;

        internal static string CommandLineOf(int pid) =>
            PsField(ShellScripts.PsFieldOf(ShellScripts.Quote(pid.ToString()), "command"));

        /// <summary>Runs a <c>ps</c> field fragment and returns what it printed.</summary>
        private static string PsField(string fragment)
        {
            RunScript(fragment, out string outText);
            return outText.Trim();
        }

        internal static List<int> ChildrenOf(int pid)
        {
            Run("/bin/sh", $"-c \"pgrep -P {pid} 2>/dev/null\"", out string outText);
            var kids = new List<int>();
            foreach (string line in outText.Split('\n'))
                if (int.TryParse(line.Trim(), out int child)) kids.Add(child);
            return kids;
        }

        /// <summary>
        /// Signals are asynchronous: a kill script can exit before its targets are reaped, so
        /// asserting liveness the instant it returns tests the scheduler rather than the script.
        /// </summary>
        internal static bool WaitGone(int pid, int timeoutMs = 5_000) =>
            WaitUntil(() => !IsAlive(pid), timeoutMs);

        internal static bool WaitUntil(System.Func<bool> condition, int timeoutMs)
        {
            var clock = Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < timeoutMs)
            {
                if (condition()) return true;
                System.Threading.Thread.Sleep(50);
            }
            return condition();
        }

        /// <summary>Best-effort teardown: the process AND its children, since these are pairs.</summary>
        internal static void KillTree(Process p)
        {
            if (p == null) return;
            try
            {
                if (!p.HasExited)
                {
                    Run("/bin/sh", $"-c \"pkill -P {p.Id} 2>/dev/null; kill -9 {p.Id} 2>/dev/null\"");
                }
            }
            catch (System.Exception) { }
            finally { p.Dispose(); }
        }
    }
}
#endif
