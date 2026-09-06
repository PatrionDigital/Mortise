#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.IO;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class ProcessRecordTests
    {
        [Test] public void RecordRoundTripsThroughTheFile()
        {
            string dir = TestFixtures.NewTempDir("mortise-rec");
            try
            {
                string path = Path.Combine(dir, "nvim.pid");
                File.WriteAllText(path, "pid=123\nstarted=Sat Sep  6 15:00:00 2026\n");
                var r = ProcessRecord.Read(path);
                Assert.AreEqual("123", r.Pid);
                Assert.AreEqual("Sat Sep  6 15:00:00 2026", r.Started);
                Assert.IsNull(ProcessRecord.Read(Path.Combine(dir, "missing")));
                File.WriteAllText(path, "pid=123\n");
                Assert.IsNull(ProcessRecord.Read(path), "a record cut short proves nothing");
            }
            finally { TestFixtures.DeleteTempDir(dir); }
        }

        [Test] public void StartScriptReallyDetachesAndRecordsALivePid()
        {
            string dir = TestFixtures.NewTempDir("mortise-start");
            string sock = Path.Combine(dir, "s.sock");
            string pidFile = Path.Combine(dir, "nvim.pid");
            try
            {
                // `sleep` stands in for nvim: the script's contract is "run this detached,
                // redirect by shell, record pid+start", and that is binary-agnostic.
                string script = ShellScripts.BuildStartScript("/bin/sleep", "30", dir, pidFile,
                    Path.Combine(dir, "out"), Path.Combine(dir, "err"))
                    .Replace("--headless --listen", "");   // sleep takes only the number
                Assert.AreEqual(0, ShellHarness.RunScript(script, out _));

                var r = ProcessRecord.Read(pidFile);
                Assert.IsNotNull(r, "record written");
                int pid = int.Parse(r.Pid);
                Assert.IsTrue(ShellHarness.IsAlive(pid), "the child outlived the script's shell");
                Assert.AreEqual(r.Started, ShellHarness.StartTimeOf(pid));
                Assert.AreEqual(0, ShellHarness.Run("/bin/sh", "-c " + ShellScripts.Quote(r.StillRunningCommand)));
                ShellHarness.Run("/bin/kill", r.Pid);
                Assert.IsTrue(ShellHarness.WaitGone(pid));
                Assert.AreNotEqual(0, ShellHarness.Run("/bin/sh", "-c " + ShellScripts.Quote(r.StillRunningCommand)));
            }
            finally { TestFixtures.DeleteTempDir(dir); }
        }
    }
}
#endif
