#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System;
using System.Diagnostics;
using System.IO;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    /// <summary>A throwaway `nvim --clean` server on a scratch socket, for tests that need the real thing.</summary>
    internal sealed class NvimHarness : IDisposable
    {
        internal static string NvimPath => ProcessRunner.ResolveExecutable("nvim", null);
        internal static bool NvimAvailable => File.Exists(NvimPath);

        internal string Socket { get; }
        private readonly Process _process;
        private readonly string _dir;

        private NvimHarness(string dir, string socket, Process process) { _dir = dir; Socket = socket; _process = process; }

        internal static NvimHarness Start()
        {
            if (!NvimAvailable) NUnit.Framework.Assert.Ignore("nvim is not installed; skipping the live-server test");
            string dir = TestFixtures.NewTempDir("mortise-nvim");
            string socket = Path.Combine(dir, "nvim.sock");
            var p = Process.Start(new ProcessStartInfo(NvimPath, "--clean --headless --listen " + ShellScripts.Quote(socket))
            {
                UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            });
            if (!ShellHarness.WaitUntil(() => File.Exists(socket), 5000))
            {
                try { p.Kill(); } catch { }
                throw new InvalidOperationException("nvim never created its socket: " + p.StandardError.ReadToEnd());
            }
            return new NvimHarness(dir, socket, p);
        }

        public void Dispose()
        {
            try { if (!_process.HasExited) _process.Kill(); } catch { }
            _process.Dispose();
            TestFixtures.DeleteTempDir(_dir);
        }
    }
}
#endif
