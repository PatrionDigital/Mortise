#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.IO;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class NvimServerTests
    {
        [Test] public void TryConnectReturnsNullAndRemovesAStaleSocketFile()
        {
            string dir = TestFixtures.NewTempDir("mortise-stale");
            try
            {
                NvimPaths.SetRootOverride(dir);
                string sock = NvimPaths.Socket;
                File.WriteAllText(sock, "");      // a plain file where a crashed server's socket was
                Assert.IsNull(NvimServer.TryConnect(sock));
                Assert.IsFalse(File.Exists(sock), "stale socket removed");
            }
            finally { NvimPaths.SetRootOverride(null); TestFixtures.DeleteTempDir(dir); }
        }

        [Test] public void SpawnWritesTheScriptRunsItAndRecordsALiveServer()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            string dir = TestFixtures.NewTempDir("mortise-spawn");
            try
            {
                NvimPaths.SetRootOverride(dir);
                NvimServer.ExtraArgs = "--clean";
                var result = NvimServer.Spawn(NvimHarness.NvimPath, NvimPaths.Socket);
                Assert.IsTrue(result.Started && result.ExitCode == 0, result.StdErr + result.LaunchError);
                Assert.IsTrue(File.Exists(NvimPaths.StartScript));
                Assert.IsTrue(ShellHarness.WaitUntil(() => File.Exists(NvimPaths.Socket), 5000), "socket appeared");
                Assert.IsTrue(NvimServer.SpawnedIsAlive());
                using var client = NvimServer.TryConnect(NvimPaths.Socket);
                Assert.IsNotNull(client);
                Assert.IsTrue(client.Request("nvim_get_api_info").Wait(5000));
                client.Notify("nvim_command", "qa!");
                Assert.IsTrue(ShellHarness.WaitUntil(() => !NvimServer.SpawnedIsAlive(), 5000), "qa! ended it");
            }
            finally { NvimServer.ExtraArgs = null; NvimPaths.SetRootOverride(null); TestFixtures.DeleteTempDir(dir); }
        }
    }
}
#endif
