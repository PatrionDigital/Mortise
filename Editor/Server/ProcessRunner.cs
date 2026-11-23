// Copied from Gantry v0.3.0 (Editor/Client/ProcessRunner.cs). Kept in sync by hand; see the
// Mortise design, "Package shape".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PatrionDigital.Mortise.Editor
{
    public sealed class ProcessRunner : IProcessRunner
    {
#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
        // brew arm64, brew x86, MacPorts, system, then the user-local install dir.
        private static readonly string[] s_extraBinDirs = BuildSearchDirs();
        private static readonly Dictionary<string, string> s_resolvedCache = new Dictionary<string, string>();
        private static readonly object s_resolveLock = new object();

        // Exposed for tests: asserting against the list keeps the check deterministic on
        // machines where a given binary isn't installed.
        internal static IReadOnlyList<string> SearchDirs => s_extraBinDirs;

        private static string[] BuildSearchDirs()
        {
            // Inherited from Gantry's ProcessRunner unmodified (it resolves `claude`, `gh`,
            // `git`, ...); Mortise only ever asks this class to resolve one name, `nvim`.
            var dirs = new List<string> { "/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin", "/usr/bin", "/bin" };

            // Claude Code's native installer writes to ~/.local/bin, which is on nobody's
            // GUI PATH — Unity launched from Finder inherits only /usr/bin:/bin:/usr/sbin:/sbin,
            // so `claude` would fail with ENOENT no matter what the user's shell rc says.
            //
            // Appended last, not prepended: prepending would let a user-local build of gh or
            // git start winning over Homebrew, which is a behaviour change to the existing
            // tool that nothing here asks for.
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home)) dirs.Add(Path.Combine(home, ".local", "bin"));

            // Unity's CLI installer writes to ~/.unity/bin and ships an `env` file to
            // source — which the Editor's process environment has never seen. Appended last
            // for the same reason as ~/.local/bin above.
            if (!string.IsNullOrEmpty(home)) dirs.Add(Path.Combine(home, ".unity", "bin"));

            // Antigravity's installer writes to ~/.antigravity/bin. Appended last, as above.
            if (!string.IsNullOrEmpty(home)) dirs.Add(Path.Combine(home, ".antigravity", "bin"));

            return dirs.ToArray();
        }
#endif

        public Task<ProcessResult> RunAsync(string fileName, string arguments, string workingDirectory, CancellationToken ct)
        {
            var tcs = new TaskCompletionSource<ProcessResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var stdOut = new StringBuilder();
            var stdErr = new StringBuilder();
            Process process;
            CancellationTokenRegistration reg = default;

            try
            {
                process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        FileName = ResolveExecutable(fileName),
                        Arguments = arguments ?? string.Empty,
                        WorkingDirectory = workingDirectory ?? string.Empty,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        // Without these, .NET decodes child stdout/stderr using Console.OutputEncoding,
                        // which on Mono in Unity defaults to US-ASCII. Each non-ASCII byte from `gh`
                        // (UTF-8 by default) gets silently replaced with '?' at read time — that's
                        // what surfaced as "???" in PR titles with em-dashes, smart quotes, etc.
                        StandardOutputEncoding = Encoding.UTF8,
                        StandardErrorEncoding = Encoding.UTF8,
                    },
                    EnableRaisingEvents = true,
                };

#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
                // ResolveExecutable handled binary lookup; this ensures the child *itself*
                // sees a usable PATH (gh shells out to git, etc., and would otherwise inherit
                // Unity's bare GUI PATH `/usr/bin:/bin:/usr/sbin:/sbin`).
                string inheritedPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                string augmentedPath = string.Join(":", s_extraBinDirs);
                process.StartInfo.EnvironmentVariables["PATH"] =
                    inheritedPath.Length == 0 ? augmentedPath : $"{augmentedPath}:{inheritedPath}";
#endif

                process.OutputDataReceived += (_, e) => { if (e.Data != null) stdOut.AppendLine(e.Data); };
                process.ErrorDataReceived  += (_, e) => { if (e.Data != null) stdErr.AppendLine(e.Data); };
                process.Exited += (_, _) =>
                {
                    // WaitForExit() with no timeout, called after Exited has fired, blocks until the
                    // async stdout/stderr read loops have fully drained the pipes — documented .NET
                    // contract. Without it, the last lines of fast-exit processes are silently lost.
                    try { process.WaitForExit(); } catch { /* already-exited or disposed */ }
                    reg.Dispose();
                    try { tcs.TrySetResult(new ProcessResult(process.ExitCode, stdOut.ToString(), stdErr.ToString())); }
                    finally { process.Dispose(); }
                };
            }
            catch (Exception ex)
            {
                tcs.TrySetResult(ProcessResult.NotStarted(ex.Message));
                return tcs.Task;
            }

            try
            {
                if (!process.Start())
                {
                    process.Dispose();
                    tcs.TrySetResult(ProcessResult.NotStarted("Process.Start returned false"));
                    return tcs.Task;
                }
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch (Exception ex)
            {
                try { if (!process.HasExited) process.Kill(); } catch { }
                process.Dispose();
                tcs.TrySetResult(ProcessResult.NotStarted(ex.Message));
                return tcs.Task;
            }

            if (ct.CanBeCanceled)
            {
                reg = ct.Register(() =>
                {
                    try { if (!process.HasExited) process.Kill(); }
                    catch { /* best-effort; process may already be disposed */ }
                });
            }

            return tcs.Task;
        }

        // Mono's Process.Start on Unix locates the executable via the parent process's PATH
        // before forking — setting StartInfo.EnvironmentVariables["PATH"] only affects the
        // child's view, which is too late for binary lookup. So we resolve to an absolute
        // path here using our own search list. Result is cached per-name.
        //
        // Override (issue Gantry #34): when the user has configured an executable path for the
        // requested binary, that path is returned verbatim — bypassing the search and the
        // cache. Intentional cache bypass so changes in the Settings tab take effect on the
        // very next call without a domain reload.
        //
        // The override is strictly per-binary: only `nvim` has one, and it cannot leak to
        // any other name resolved through this method. That guarantee lives here rather than
        // in the callers so it holds for every call site.
        internal static string ResolveExecutable(string name) => ResolveExecutable(name, MortiseSettings.NvimPathOverride);

        // Test seam: the override is passed in so tests don't mutate EditorPrefs.
        internal static string ResolveExecutable(string name, string nvimOverride)
        {
            string configuredOverride = name == "nvim" ? nvimOverride : null;

#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
            if (string.IsNullOrEmpty(name)) return name;

            // User override wins — bypass cache so live edits in the Settings tab apply
            // without a domain reload.
            if (!string.IsNullOrEmpty(configuredOverride))
                return configuredOverride;

            if (Path.IsPathRooted(name)) return name;

            lock (s_resolveLock)
            {
                if (s_resolvedCache.TryGetValue(name, out string cached)) return cached;

                string Search(IEnumerable<string> dirs)
                {
                    foreach (var d in dirs)
                    {
                        if (string.IsNullOrEmpty(d)) continue;
                        string full = Path.Combine(d, name);
                        if (File.Exists(full)) return full;
                    }
                    return null;
                }

                string resolved = Search(s_extraBinDirs);
                if (resolved == null)
                {
                    string inherited = Environment.GetEnvironmentVariable("PATH");
                    if (!string.IsNullOrEmpty(inherited)) resolved = Search(inherited.Split(':'));
                }

                resolved ??= name;            // fall through with bare name; Process.Start will fail with ENOENT
                s_resolvedCache[name] = resolved;
                return resolved;
            }
#else
            // On Windows we don't pre-resolve, but a configured override still applies.
            if (!string.IsNullOrEmpty(configuredOverride)) return configuredOverride;
            return name;
#endif
        }
    }
}
