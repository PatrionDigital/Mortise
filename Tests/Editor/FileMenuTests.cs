#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.TestTools;

namespace PatrionDigital.Mortise.Tests
{
    public class FileMenuTests
    {
        private string _dir;

        [SetUp] public void Up()
        {
            _dir = TestFixtures.NewTempDir("mortise-filemenu");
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

        private static string CommandFor(string label) => FileMenu.Items.Single(i => i.Label == label).Command;

        // ---------- the table ----------

        [Test] public void ItemsMapToThePlainExCommands()
        {
            Assert.AreEqual("enew", CommandFor("New"));
            Assert.AreEqual("w", CommandFor("Save"));
            Assert.AreEqual("wa", CommandFor("Save All"));
            Assert.AreEqual("bd", CommandFor("Close"));
        }

        [Test] public void NothingIsForcedAndNothingQuitsTheServer()
        {
            foreach (var item in FileMenu.Items.Where(i => !i.IsSeparator))
            {
                StringAssert.DoesNotContain("!", item.Command, item.Label + " must leave refusing to Neovim");
                Assert.IsFalse(item.Command == "q" || item.Command.StartsWith("q") || item.Command.Contains("quit"),
                    item.Label + " must not quit: the last :q takes the server and the session with it");
            }
        }

        [Test] public void MenuTextShowsTheCommandAndNeverNestsASubmenu()
        {
            foreach (var item in FileMenu.Items.Where(i => !i.IsSeparator))
            {
                string text = FileMenu.MenuText(item);
                StringAssert.StartsWith(item.Label, text);
                StringAssert.EndsWith(item.Hint, text);
                StringAssert.StartsWith(":", item.Hint);
                StringAssert.DoesNotContain("/", text);
            }
        }

        // ---------- against a real server ----------

        private static IEnumerator Until(System.Func<bool> cond, float seconds, string what)
        {
            double end = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while (!cond() && UnityEditor.EditorApplication.timeSinceStartup < end) yield return null;
            Assert.IsTrue(cond(), what + " (state " + NvimSession.State + ": " + NvimSession.Status + ")");
        }

        private static string Screen()
        {
            var sb = new System.Text.StringBuilder();
            for (int r = 0; r < NvimSession.Grid.Rows; r++)
            {
                for (int c = 0; c < NvimSession.Grid.Cols; c++) sb.Append(NvimSession.Grid.CellText(r, c));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        // Wide enough that E89's text fits the message line without a hit-enter prompt.
        private IEnumerator Attach()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            NvimSession.Ensure(120, 10);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
        }

        private IEnumerator Open(string name, string text)
        {
            string file = Path.Combine(_dir, name);
            File.WriteAllText(file, text + "\n");
            NvimSession.OpenFile(file, 1, 1);
            yield return Until(() => Screen().Contains(text), 5f, name + " drawn");
        }

        private static IEnumerator Eval(string expr, System.Action<object> result)
        {
            var task = NvimSession.Request("nvim_eval", expr);
            yield return Until(() => task.IsCompleted, 5f, expr + " answered");
            result(task.Result);
        }

        [UnityTest] public IEnumerator SaveWritesTheBufferFromInsertModeWithoutLeavingIt()
        {
            yield return Attach();
            yield return Open("S.cs", "original");
            NvimSession.Input("iedited ");
            yield return Until(() => Screen().Contains("edited original"), 5f, "typed");

            int before = NvimSession.WritesSeen;
            NvimSession.Command(CommandFor("Save"));
            yield return Until(() => NvimSession.WritesSeen == before + 1, 5f, "write seen");
            StringAssert.StartsWith("edited original", File.ReadAllText(Path.Combine(_dir, "S.cs")));

            object mode = null;
            yield return Eval("mode()", m => mode = m);
            Assert.AreEqual("i", mode, "a menu click must not change the mode the user was in");
        }

        [UnityTest] public IEnumerator CloseOnAnUnsavedBufferShowsNeovimsRefusalAndKeepsTheBuffer()
        {
            yield return Attach();
            yield return Open("C.cs", "keepme");
            NvimSession.Input("ochange<Esc>");
            yield return Until(() => Screen().Contains("change"), 5f, "typed");

            NvimSession.Command(CommandFor("Close"));
            yield return Until(() => Screen().Contains("E89"), 5f, "E89 on the message line");

            object modified = null;
            yield return Eval("&modified && expand('%:t') ==# 'C.cs'", m => modified = m);
            Assert.AreEqual(1L, System.Convert.ToInt64(modified), "the unsaved buffer is still the current one");
        }

        [UnityTest] public IEnumerator CloseOthersLeavesOnlyTheCurrentBuffer()
        {
            yield return Attach();
            yield return Open("A.cs", "alpha");
            yield return Open("B.cs", "bravo");
            yield return Open("C.cs", "charlie");

            NvimSession.Command(CommandFor("Close Others"));
            object listed = null;
            yield return Until(() =>
            {
                var t = NvimSession.Request("nvim_eval", "len(getbufinfo({'buflisted': 1}))");
                return t != null && t.Wait(1000) && System.Convert.ToInt64(t.Result) == 1;
            }, 5f, "one listed buffer left");
            yield return Eval("expand('%:t')", m => listed = m);
            Assert.AreEqual("C.cs", listed);
        }
    }
}
#endif
