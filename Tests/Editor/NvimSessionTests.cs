#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections;
using System.IO;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.TestTools;

namespace PatrionDigital.Mortise.Tests
{
    public class NvimSessionTests
    {
        private string _dir;

        [SetUp] public void Up()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            _dir = TestFixtures.NewTempDir("mortise-session");
            NvimPaths.SetRootOverride(_dir);
            NvimServer.ExtraArgs = "--clean";
            NvimSession.ResetForTests();
        }

        [TearDown] public void Down()
        {
            NvimSession.KillForTests();
            NvimServer.ExtraArgs = null;
            NvimPaths.SetRootOverride(null);
            TestFixtures.DeleteTempDir(_dir);
        }

        private static IEnumerator Until(System.Func<bool> cond, float seconds, string what)
        {
            double end = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while (!cond() && UnityEditor.EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(cond(), what + " (state " + NvimSession.State + ": " + NvimSession.Status + ")");
        }

        private static string Row(int r)
        {
            var sb = new System.Text.StringBuilder();
            for (int c = 0; c < NvimSession.Grid.Cols; c++) sb.Append(NvimSession.Grid.CellText(r, c));
            return sb.ToString();
        }

        [UnityTest] public IEnumerator EnsureSpawnsAttachesAndInputRedraws()
        {
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            Assert.IsTrue(NvimSession.Spawned);
            Assert.AreEqual(40, NvimSession.Grid.Cols);
            NvimSession.Input("ihello<Esc>");
            yield return Until(() => Row(0).Contains("hello"), 5f, "typed text drawn");
        }

        [UnityTest] public IEnumerator DetachThenEnsureAdoptsTheSameServer()
        {
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            NvimSession.Input("ipersist<Esc>");
            yield return Until(() => Row(0).Contains("persist"), 5f, "typed");
            long channel = NvimSession.ChannelId;

            NvimSession.Detach();                 // what beforeAssemblyReload does
            Assert.AreEqual(SessionState.Stopped, NvimSession.State);
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "re-attached");
            Assert.AreNotEqual(channel, NvimSession.ChannelId, "a new channel to the same server");
            yield return Until(() => Row(0).Contains("persist"), 5f, "server kept the buffer; redraw on attach shows it");
        }

        [UnityTest] public IEnumerator OpenFileBeforeAttachIsQueuedAndLandsOnTheLine()
        {
            string file = Path.Combine(_dir, "Foo.cs");
            File.WriteAllText(file, "line1\nline2\nline3\n");
            NvimSession.OpenFile(file, 3, 1);
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            yield return Until(() => Row(2).Contains("line3"), 5f, "file drawn");
            var lineTask = NvimSession.Request("nvim_call_function", "line", new object[] { "." });
            yield return Until(() => lineTask.IsCompleted, 5f, "line() answered");
            Assert.AreEqual(3L, lineTask.Result);
        }

        [UnityTest] public IEnumerator BufWritePostNotifiesTheSession()
        {
            string file = Path.Combine(_dir, "W.cs");
            File.WriteAllText(file, "x\n");
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            NvimSession.OpenFile(file, 1, 1);
            yield return Until(() => Row(0).StartsWith("x"), 5f, "opened");
            int before = NvimSession.WritesSeen;
            NvimSession.Input(":w<CR>");
            yield return Until(() => NvimSession.WritesSeen == before + 1, 5f, "mortise_written arrived");
            Assert.AreEqual(file, NvimSession.LastWrittenPath);
        }

        [UnityTest] public IEnumerator StopQuitsASpawnedServer()
        {
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            NvimSession.Stop();
            yield return Until(() => !NvimServer.SpawnedIsAlive(), 5f, "server gone");
            Assert.AreEqual(SessionState.Stopped, NvimSession.State);
        }
    }
}
#endif
