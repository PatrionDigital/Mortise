#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.TestTools;

namespace PatrionDigital.Mortise.Tests
{
    public class TerminalPaneTests
    {
        private string _dir;

        [SetUp] public void Up()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            _dir = TestFixtures.NewTempDir("mortise-term");
            NvimPaths.SetRootOverride(_dir);
            NvimServer.ExtraArgs = "--clean";
            NvimSession.ResetForTests();
        }

        [TearDown] public void Down()
        {
            NvimSession.KillForTests();
            NvimServer.ExtraArgs = null;
            NvimPaths.SetRootOverride(null);
            if (_dir != null) TestFixtures.DeleteTempDir(_dir);
        }

        private static IEnumerator Until(System.Func<bool> cond, float seconds, string what)
        {
            double end = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while (!cond() && UnityEditor.EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(cond(), what + " (state " + NvimSession.State + ")");
        }

        // Evaluates a Vim expression and waits for it to equal the expected value.
        private static IEnumerator Expect(string expr, object expected, string what)
        {
            object last = null;
            double end = UnityEditor.EditorApplication.timeSinceStartup + 5f;
            while (UnityEditor.EditorApplication.timeSinceStartup < end)
            {
                var task = NvimSession.Request("nvim_eval", expr);
                while (!task.IsCompleted) yield return null;
                last = task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? task.Result : task.Exception?.GetBaseException().Message;
                if (Equals(last, expected)) yield break;
                yield return null;
            }
            Assert.AreEqual(expected, last, what);
        }

        private IEnumerator Attach()
        {
            NvimSession.Ensure(80, 24);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            // The user's own shell rc has no business in a test.
            NvimSession.Command("set shell=/bin/sh");
            yield return Expect("&shell", "/bin/sh", "shell set");
        }

        private const string TermWindows = "len(filter(range(1, winnr('$')), 'getbufvar(winbufnr(v:val), \"&buftype\") ==# \"terminal\"'))";

        [UnityTest] public IEnumerator ToggleOpensAShellInASplitAndTogglingAgainHidesItWithoutEndingIt()
        {
            yield return Attach();
            TerminalPane.Toggle();
            yield return Expect("winnr('$')", 2L, "a second window");
            yield return Expect(TermWindows, 1L, "and it is a terminal");
            yield return Expect("mode()", "t", "focused, in Terminal mode");
            yield return Expect("getbufvar(g:mortise_term_buf, '&buflisted')", 0L, "not a listed buffer, so not a file tab");

            TerminalPane.Toggle();
            yield return Expect("winnr('$')", 1L, "split hidden");
            yield return Expect("bufexists(g:mortise_term_buf)", 1L, "the shell's buffer is kept");
            yield return Expect("jobwait([getbufvar(g:mortise_term_buf, '&channel')], 0)[0]", -1L, "and the shell is still running");
        }

        [UnityTest] public IEnumerator ShowingAgainBringsBackTheSameShell()
        {
            yield return Attach();
            TerminalPane.Toggle();
            yield return Expect(TermWindows, 1L, "shown");
            object first = null;
            var t = NvimSession.Request("nvim_eval", "g:mortise_term_buf");
            while (!t.IsCompleted) yield return null;
            first = t.Result;

            TerminalPane.Toggle();
            yield return Expect("winnr('$')", 1L, "hidden");
            TerminalPane.Toggle();
            yield return Expect(TermWindows, 1L, "shown again");
            yield return Expect("g:mortise_term_buf", first, "the same buffer");
            yield return Expect("winbufnr(winnr()) == g:mortise_term_buf", 1L, "in the focused split");
        }

        [UnityTest] public IEnumerator AShellThatExitedIsReplacedByAFreshOne()
        {
            yield return Attach();
            TerminalPane.Toggle();
            yield return Expect("mode()", "t", "in the shell");
            NvimSession.Input("exit<CR>");
            yield return Expect("jobwait([getbufvar(g:mortise_term_buf, '&channel')], 0)[0] != -1", 1L, "shell exited");

            TerminalPane.Toggle();
            yield return Expect(TermWindows, 1L, "one terminal window");
            yield return Expect("jobwait([getbufvar(g:mortise_term_buf, '&channel')], 0)[0]", -1L, "running a new shell");
        }

        [UnityTest] public IEnumerator OpeningAFileFromTheFocusedTerminalLeavesTheTerminalInPlace()
        {
            yield return Attach();
            TerminalPane.Toggle();
            yield return Expect("mode()", "t", "terminal focused");

            string file = Path.Combine(_dir, "Opened.cs");
            File.WriteAllText(file, "class Opened {}\n");
            NvimSession.OpenFile(file, 1, 1);
            yield return Expect("expand('%:t')", "Opened.cs", "the file is current");
            yield return Expect("winnr('$')", 2L, "still two windows");
            yield return Expect(TermWindows, 1L, "the terminal was not replaced");

            var tabs = new BufferTabs();
            double end = UnityEditor.EditorApplication.timeSinceStartup + 5f;
            while (!tabs.Tabs.Any(x => x.Label == "Opened.cs") && UnityEditor.EditorApplication.timeSinceStartup < end) { tabs.Poll(); yield return null; }
            Assert.IsTrue(tabs.Tabs.Any(x => x.Label == "Opened.cs"), "the file has a tab");
            Assert.IsFalse(tabs.Tabs.Any(x => x.Path.StartsWith("term://")), "the terminal does not");
        }
    }
}
#endif
