#if UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
using System.Collections;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.TestTools;

namespace PatrionDigital.Mortise.Tests
{
    /// <summary>The preview's conversation with a real Neovim: what it asks and what it does with the answer.</summary>
    public class MarkdownPreviewTests
    {
        private string _dir;
        private MarkdownPreview _preview;
        private readonly List<bool> _texts = new List<bool>();

        [SetUp] public void Up()
        {
            if (!NvimHarness.NvimAvailable) Assert.Ignore("nvim not installed");
            _dir = TestFixtures.NewTempDir("mortise-mdpreview");
            NvimPaths.SetRootOverride(_dir);
            NvimServer.ExtraArgs = "--clean";
            NvimSession.ResetForTests();
            _preview = new MarkdownPreview();
            _texts.Clear();
            _preview.TextChanged += _texts.Add;
        }

        [TearDown] public void Down()
        {
            NvimSession.KillForTests();
            NvimServer.ExtraArgs = null;
            NvimPaths.SetRootOverride(null);
            if (_dir != null) TestFixtures.DeleteTempDir(_dir);
        }

        // Polls as the window does, until the condition holds.
        private IEnumerator Until(System.Func<bool> cond, float seconds, string what)
        {
            double end = UnityEditor.EditorApplication.timeSinceStartup + seconds;
            while (!cond() && UnityEditor.EditorApplication.timeSinceStartup < end) { _preview.Poll(); yield return null; }
            Assert.IsTrue(cond(), what + " (state " + NvimSession.State + ": " + NvimSession.Status + ")");
        }

        private IEnumerator Open(string name, string text)
        {
            string file = Path.Combine(_dir, name);
            File.WriteAllText(file, text);
            NvimSession.OpenFile(file, 1, 1);
            yield return Until(() => _preview.BufferName.EndsWith(name), 5f, name + " is the current buffer");
        }

        private IEnumerator Attach()
        {
            NvimSession.Ensure(80, 12);
            yield return Until(() => NvimSession.State == SessionState.Attached, 15f, "attached");
        }

        [UnityTest] public IEnumerator KnowsWhetherTheCurrentBufferIsMarkdown()
        {
            yield return Attach();
            yield return Open("Code.cs", "class C {}\n");
            Assert.IsFalse(_preview.IsMarkdown);
            yield return Open("README.md", "# Hello\n");
            yield return Until(() => _preview.IsMarkdown, 5f, "markdown recognised");
            Assert.IsNull(_preview.Text, "no text is fetched while the preview is off");
        }

        [UnityTest] public IEnumerator TurningItOnFetchesTheTextAndUnsavedEditsFollow()
        {
            yield return Attach();
            yield return Open("README.md", "# Hello\n\nbody\n");
            yield return Until(() => _preview.IsMarkdown, 5f, "markdown recognised");

            _preview.Set(true);
            yield return Until(() => _preview.Text != null, 5f, "text arrived");
            Assert.AreEqual("# Hello\n\nbody", _preview.Text);
            Assert.IsTrue(_texts[0], "the first text is a new buffer's");

            NvimSession.Input("Goappended<Esc>");       // never written to disk
            yield return Until(() => _preview.Text.EndsWith("appended"), 5f, "the unsaved edit reached the preview");
            Assert.IsFalse(_texts[_texts.Count - 1], "same buffer, new text");

            int seen = _texts.Count;
            for (int i = 0; i < 30; i++) { _preview.Poll(); yield return null; }
            Assert.AreEqual(seen, _texts.Count, "an unchanged buffer is not re-sent");
        }

        [UnityTest] public IEnumerator FollowsToAnotherMarkdownBufferAndTurnsOffOnAnythingElse()
        {
            yield return Attach();
            yield return Open("A.md", "# A\n");
            yield return Until(() => _preview.IsMarkdown, 5f, "markdown recognised");
            _preview.Set(true);
            yield return Until(() => _preview.Text == "# A", 5f, "A shown");

            yield return Open("B.md", "# B\n");
            yield return Until(() => _preview.Text == "# B", 5f, "B shown");
            Assert.IsTrue(_texts[_texts.Count - 1], "a different buffer");
            Assert.IsTrue(_preview.On);

            yield return Open("Code.cs", "class C {}\n");
            yield return Until(() => !_preview.On, 5f, "preview turned itself off");
            Assert.IsFalse(_preview.IsMarkdown);
        }
    }
}
#endif
