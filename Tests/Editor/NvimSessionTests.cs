#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections;
using System.Diagnostics;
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

        // fix round 2 (C1): BeginHandshake only ever cleared Spawned, never set it, so once a
        // domain reload zeroed the statics, reattaching to the very server this session had
        // spawned went through the same `adopted` branch as reattaching to anyone else's — and
        // Spawned could never become true again. Stop() then never sent `qa` and the settings
        // panel read "server was not started by Mortise" for the rest of the Editor session.
        // Detach() is the in-process stand-in for what beforeAssemblyReload does; it doesn't
        // reset the static fields the way an actual reload would, but it exercises the same
        // adopted-reattach path through BeginHandshake that the reload leaves behind.
        [UnityTest] public IEnumerator SpawnedSurvivesDetachAndReattach()
        {
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            Assert.IsTrue(NvimSession.Spawned);

            NvimSession.Detach();
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "re-attached");
            Assert.IsTrue(NvimSession.Spawned, "re-attaching to the server this session spawned must still read Spawned == true");
        }

        // C1's other half: a server this session did not spawn must never be asked to quit,
        // however Spawned is computed. Starts an nvim by hand on this test's socket (the way
        // an operator's tmux session would) before Ensure ever runs, so Ensure's only path is
        // the adopted one — never NvimServer.Spawn.
        [UnityTest] public IEnumerator StopSparesAnAdoptedServer()
        {
            string socket = NvimPaths.Socket;
            var adopted = Process.Start(new ProcessStartInfo(NvimHarness.NvimPath,
                "--clean --headless --listen " + ShellScripts.Quote(socket))
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            try
            {
                Assert.IsTrue(ShellHarness.WaitUntil(() => File.Exists(socket), 5000), "adopted nvim never created its socket");

                NvimSession.Ensure(40, 10);
                yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached to the adopted server");
                Assert.IsFalse(NvimSession.Spawned, "this session did not start this process");

                NvimSession.Stop();
                yield return Until(() => NvimSession.State == SessionState.Stopped, 5f, "Stop() detaches");

                double until = UnityEditor.EditorApplication.timeSinceStartup + 1f;
                while (UnityEditor.EditorApplication.timeSinceStartup < until) yield return null;
                Assert.IsTrue(ShellHarness.IsAlive(adopted.Id), "Stop() must not kill a server Mortise adopted rather than spawned");
            }
            finally
            {
                try { if (!adopted.HasExited) adopted.Kill(); } catch { /* best-effort teardown */ }
                adopted.Dispose();
            }
        }

        // fix round 1: the reconnect ladder was dead code — any failed retry attempt went
        // straight to Failed, so the 2s/4s rungs and the give-up-to-Stopped branch were
        // unreachable. Killing the server proves Disconnected is entered at all (which the
        // pre-fix code already did too); the bad flag then forces the *automatic retry itself*
        // to fail, which is the path that was actually broken — pre-fix that would have landed
        // in Failed, not back in Disconnected for another rung.
        [UnityTest] public IEnumerator LostConnectionGoesThroughTheReconnectLadderNotFailed()
        {
            NvimSession.Ensure(40, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");

            NvimServer.KillSpawned();             // the live connection dies out from under the session
            yield return Until(() => NvimSession.State == SessionState.Disconnected, 5f, "disconnected");

            // Make the next automatic retry itself fail (nvim rejects the flag and exits before
            // ever creating the listen socket — confirmed against real nvim), so the ladder's
            // failure path runs instead of a same-attempt success masking it.
            NvimServer.ExtraArgs = "--not-a-real-flag";
            yield return Until(
                () => NvimSession.State == SessionState.Disconnected && NvimSession.Status.StartsWith("reconnect attempt"),
                25f, "a failed retry returned to Disconnected for another rung, not Failed");

            // Let the next retry succeed, proving the ladder recovers rather than only giving up.
            NvimServer.ExtraArgs = "--clean";
            yield return Until(() => NvimSession.State == SessionState.Attached, 20f, "re-attached after a failed retry");
        }
    }
}
#endif
