using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using Unity.CodeEditor;

namespace PatrionDigital.Mortise.Tests
{
    public class MortiseCodeEditorTests
    {
        [Test] public void PathRecognitionMatchesTheNvimBinaryByName()
        {
            Assert.IsTrue(MortiseCodeEditor.IsMortisePath("/opt/homebrew/bin/nvim", "/opt/homebrew/bin/nvim"));
            Assert.IsTrue(MortiseCodeEditor.IsMortisePath("/usr/local/bin/nvim", "/opt/homebrew/bin/nvim"), "another prefix, same binary");
            Assert.IsFalse(MortiseCodeEditor.IsMortisePath("/Applications/Rider.app", "/opt/homebrew/bin/nvim"));
            Assert.IsFalse(MortiseCodeEditor.IsMortisePath("", "/opt/homebrew/bin/nvim"));
            Assert.IsFalse(MortiseCodeEditor.IsMortisePath(null, "/opt/homebrew/bin/nvim"));
        }

        [Test] public void ItIsRegisteredWithUnityAndOffersOneInstallation()
        {
            var editor = CodeEditor.Editor.GetCodeEditorForPath(ProcessRunner.ResolveExecutable("nvim"));
            Assert.IsInstanceOf<MortiseCodeEditor>(editor, "TryGetInstallationForPath claims the nvim path");
            var installs = ((MortiseCodeEditor)editor).Installations;
            Assert.AreEqual(1, installs.Length);
            Assert.AreEqual("Mortise (Neovim)", installs[0].Name);
        }

        [Test] public void OpenProjectRoutesToTheHandlerAndEmptyPathOpensTheWindowOnly()
        {
            var editor = new MortiseCodeEditor();
            var calls = new System.Collections.Generic.List<(string, int, int)>();
            var previous = MortiseCodeEditor.OpenHandler;
            MortiseCodeEditor.OpenHandler = (p, l, c) => calls.Add((p, l, c));
            try
            {
                Assert.IsTrue(editor.OpenProject("/x/Foo.cs", 12, 3));
                Assert.IsTrue(editor.OpenProject("/x/Bar.cs", -1, -1), "no line: still opens");
                Assert.IsTrue(editor.OpenProject("", -1, -1));
                CollectionAssert.AreEqual(new[] { ("/x/Foo.cs", 12, 3), ("/x/Bar.cs", 1, 1), ((string)null, 0, 0) }, calls);
            }
            finally { MortiseCodeEditor.OpenHandler = previous; }
        }

        [Test] public void UnityAssetsAreRefusedSoUnityOpensThemItself()
        {
            var editor = new MortiseCodeEditor();
            var calls = 0;
            var previous = MortiseCodeEditor.OpenHandler;
            MortiseCodeEditor.OpenHandler = (p, l, c) => calls++;
            try
            {
                foreach (var asset in new[] { "/x/Main.unity", "/x/Hero.prefab", "/x/Rock.mat", "/x/Data.asset", "/x/Run.anim", "/x/Hero.controller", "/x/Tex.png", "/x/Makefile" })
                    Assert.IsFalse(editor.OpenProject(asset, 1, 1), asset);
                Assert.AreEqual(0, calls, "nothing reached the window");
            }
            finally { MortiseCodeEditor.OpenHandler = previous; }
        }

        [Test] public void TextFilesAndProjectExtensionsAreClaimed()
        {
            Assert.IsTrue(MortiseCodeEditor.Handles("/x/Foo.cs", null));
            Assert.IsTrue(MortiseCodeEditor.Handles("/x/README.MD", null), "case-insensitive");
            Assert.IsTrue(MortiseCodeEditor.Handles("/x/Lit.shader", null));
            Assert.IsTrue(MortiseCodeEditor.Handles("", null), "empty path opens the window");
            Assert.IsFalse(MortiseCodeEditor.Handles("/x/story.storylet", null));
            Assert.IsTrue(MortiseCodeEditor.Handles("/x/story.storylet", new[] { "storylet" }), "Additional extensions to include");
            Assert.IsTrue(MortiseCodeEditor.Handles("/x/story.storylet", new[] { ".storylet" }), "leading dot tolerated");
        }

        [Test] public void SyncIsANoOpAndOnGuiCannotThrow()
        {
            var editor = new MortiseCodeEditor();
            Assert.DoesNotThrow(() => editor.SyncAll());
            Assert.DoesNotThrow(() => editor.SyncIfNeeded(new string[0], new string[0], new string[0], new string[0], new string[0]));
            Assert.DoesNotThrow(() => editor.Initialize("/opt/homebrew/bin/nvim"));
        }
    }
}
