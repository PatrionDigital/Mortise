using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// Finds or starts the per-project server. Adopt before spawn: a server the operator
    /// started in tmux on the same socket is the one to use (design, "One headless server").
    /// </summary>
    internal static class NvimServer
    {
        /// <summary>Test seam. Inserted after <c>--headless</c>; tests pass <c>--clean</c> so the operator's config never runs under test.</summary>
        internal static string ExtraArgs;

        internal static NvimClient TryConnect(string socket)
        {
            if (!File.Exists(socket)) return null;
            try
            {
                return NvimClient.Connect(socket);
            }
            catch (SocketException)
            {
                // Nothing is listening. Unless a recorded server we spawned is alive (it may
                // still be starting), the file is a crashed server's leftover.
                if (!SpawnedIsAlive())
                    try { File.Delete(socket); } catch (IOException) { }
                return null;
            }
        }

        internal static ProcessResult Spawn(string nvimPath, string socket)
        {
            string script = ShellScripts.BuildStartScript(
                nvimPath, socket, NvimPaths.LibraryDir, NvimPaths.PidFile, NvimPaths.StdoutLog, NvimPaths.StderrLog);
            if (!string.IsNullOrEmpty(ExtraArgs))
                script = script.Replace(" --headless ", " --headless " + ExtraArgs + " ");
            Directory.CreateDirectory(NvimPaths.LibraryDir);
            File.WriteAllText(NvimPaths.StartScript, script);
            // The script backgrounds nvim with `&` and unconditionally `exit 0`s (ShellScripts.
            // BuildStartScript), so waiting on it is instantaneous — but a missing nvim binary
            // does NOT show up in this exit code or stderr; it only shows up later, in
            // nvim.err or as the Starting-state timeout. NvimSession.Connect checks
            // File.Exists on the resolved path first for that reason (I3).
            var task = new ProcessRunner().RunAsync("/bin/sh", ShellScripts.Quote(NvimPaths.StartScript), NvimPaths.ProjectRoot, CancellationToken.None);
            return task.Wait(10_000) ? task.Result : ProcessResult.NotStarted("start script did not return");
        }

        internal static ProcessRecord SpawnedRecord() => ProcessRecord.Read(NvimPaths.PidFile);

        internal static bool SpawnedIsAlive()
        {
            var record = SpawnedRecord();
            if (record == null) return false;
            var task = new ProcessRunner().RunAsync("/bin/sh", "-c " + ShellScripts.Quote(record.StillRunningCommand), NvimPaths.ProjectRoot, CancellationToken.None);
            return task.Wait(5_000) && task.Result.Started && task.Result.ExitCode == 0;
        }

        internal static void KillSpawned()
        {
            var record = SpawnedRecord();
            if (record == null) return;
            string cmd = record.StillRunningCommand + " && kill " + ShellScripts.Quote(record.Pid);
            new ProcessRunner().RunAsync("/bin/sh", "-c " + ShellScripts.Quote(cmd), NvimPaths.ProjectRoot, CancellationToken.None).Wait(5_000);
        }
    }
}
