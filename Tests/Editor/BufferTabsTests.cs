using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.TestTools;

namespace PatrionDigital.Mortise.Tests
{
    public class BufferTabsTests
    {
        [Test] public void LabelsAreFileNames() =>
            CollectionAssert.AreEqual(new[] { "A.cs", "README.md" }, BufferTabs.Labels(new[] { "/p/Editor/A.cs", "/p/README.md" }));

        [Test] public void FilesSharingANameGetTheirFolder() =>
            CollectionAssert.AreEqual(new[] { "Editor/Foo.cs", "Tests/Foo.cs", "Bar.cs" },
                BufferTabs.Labels(new[] { "/p/Editor/Foo.cs", "/p/Tests/Foo.cs", "/p/Bar.cs" }));

        [Test] public void AnUnnamedBufferSaysSo() =>
            CollectionAssert.AreEqual(new[] { "[No Name]", "[No Name]" }, BufferTabs.Labels(new[] { "", null }));

#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
        private string _dir;
        private BufferTabs _tabs;

        [SetUp] public void Up()
        {
            _dir = TestFixtures.NewTempDir("mortise-tabs");
            NvimPaths.SetRootOverride(_dir);
            NvimServer.ExtraArgs = "--clean";
            NvimSession.ResetForTests();
            _tabs = new BufferTabs();
        }

        [TearDown] public void Down()
        {
            NvimSession.KillForTests();
            NvimServer.ExtraArgs = null;
            NvimPaths.SetRootOverride(null);
            TestFixtures.DeleteTempDir(_dir);
        }

        private IEnumerator Until(System.Func<bool> cond, float seconds, string what)
        {
            double end = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while (!cond() && UnityEditor.EditorApplication.timeSinceStartup < end) { _tabs.Poll(); yield return null; }
            Assert.IsTrue(cond(), what + " (tabs: " + string.Join(", ", _tabs.Tabs.Select(t => t.Label + (t.Current ? "*" : "") + (t.Modified ? "+" : ""))) + ")");
        }

        private string Current => _tabs.Tabs.Where(t => t.Current).Select(t => t.Label).FirstOrDefault();

        private IEnumerator AttachWithThreeFiles()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            NvimSession.Ensure(80, 12);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
            foreach (string name in new[] { "A.cs", "B.cs", "C.cs" })
            {
                string file = Path.Combine(_dir, name);
                File.WriteAllText(file, name + "\n");
                NvimSession.OpenFile(file, 1, 1);
                yield return Until(() => Current == name, 5f, name + " is the current tab");
            }
        }

        [UnityTest] public IEnumerator EveryOpenFileIsATabAndTheCurrentOneIsMarked()
        {
            yield return AttachWithThreeFiles();
            CollectionAssert.AreEqual(new[] { "A.cs", "B.cs", "C.cs" }, _tabs.Tabs.Select(t => t.Label));
            Assert.AreEqual(1, _tabs.Tabs.Count(t => t.Current));
        }

        [UnityTest] public IEnumerator SelectingATabSwitchesTheBufferAndTypedCommandsMoveTheTabs()
        {
            yield return AttachWithThreeFiles();
            BufferTabs.Select(_tabs.Tabs[0].Id);
            yield return Until(() => Current == "A.cs", 5f, "A selected by its tab");
            NvimSession.Input(":bnext<CR>");
            yield return Until(() => Current == "B.cs", 5f, ":bnext moved the current tab");
        }

        [UnityTest] public IEnumerator AnUnsavedTabIsMarkedAndRefusesToCloseASavedOneCloses()
        {
            yield return AttachWithThreeFiles();
            NvimSession.Input("ochange<Esc>");
            yield return Until(() => _tabs.Tabs[2].Modified, 5f, "C marked modified");

            BufferTabs.Close(_tabs.Tabs[2].Id);
            BufferTabs.Close(_tabs.Tabs[0].Id);
            yield return Until(() => _tabs.Tabs.Count == 2, 5f, "A closed");
            CollectionAssert.AreEqual(new[] { "B.cs", "C.cs" }, _tabs.Tabs.Select(t => t.Label), "the unsaved C was refused, not forced");
        }

        [UnityTest] public IEnumerator TabsEmptyWhenTheSessionStops()
        {
            yield return AttachWithThreeFiles();
            int changes = 0;
            _tabs.Changed += () => changes++;
            NvimSession.Stop();
            yield return Until(() => _tabs.Tabs.Count == 0, 5f, "tabs cleared");
            Assert.AreEqual(1, changes);
        }
#endif
    }
}
