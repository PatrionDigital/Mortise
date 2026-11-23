using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;
using UnityEngine.UIElements;

namespace PatrionDigital.Mortise.Tests
{
    public class MarkdownViewTests
    {
        private const string Sample =
            "# Title\n\nA paragraph with a [link](https://example.com) and `code`.\n\n" +
            "## Section\n\n- one\n- [x] done\n  1. nested\n\n" +
            "> quoted\n\n```cs\nvar x = List<b>();\n```\n\n" +
            "| A | B |\n|---|--:|\n| 1 | 2 |\n\n---\n";

        private static MarkdownView Shown(string md)
        {
            var view = new MarkdownView(22f);
            view.Show(md);
            return view;
        }

        private static int Count(MarkdownView v, string cls) => v.Page.Query<VisualElement>(className: cls).ToList().Count;

        [Test] public void EveryBlockKindBuildsItsElement()
        {
            MarkdownView v = Shown(Sample);
            Assert.AreEqual(1, Count(v, "md-h1"));
            Assert.AreEqual(1, Count(v, "md-h2"));
            Assert.AreEqual(1, Count(v, "md-quote"));
            Assert.AreEqual(1, Count(v, "md-code"));
            Assert.AreEqual(1, Count(v, "md-table"));
            Assert.AreEqual(2, Count(v, "md-row"));
            Assert.AreEqual(4, Count(v, "md-cell"));
            Assert.AreEqual(1, Count(v, "md-rule"));
            Assert.AreEqual(2, Count(v, "md-list"), "the bullet list and the ordered list nested in it");
            Assert.AreEqual(3, Count(v, "md-item"));
            Assert.AreEqual(1, Count(v, "md-task-done"));
        }

        [Test] public void CodeIsLiteralTextNotRichText()
        {
            Label code = Shown(Sample).Page.Q<Label>(className: "md-code-text");
            Assert.IsFalse(code.enableRichText);
            Assert.AreEqual("var x = List<b>();", code.text);
        }

        [Test] public void OrderedMarkersCountFromTheListsStart()
        {
            MarkdownView v = Shown("7. a\n8. b");
            CollectionAssert.AreEqual(new[] { "7.", "8." }, v.Page.Query<Label>(className: "md-marker").ToList().Select(l => l.text));
        }

        [Test] public void ShowReplacesTheLastDocumentAndItsLinks()
        {
            MarkdownView v = Shown("[a](one) [b](two)");
            Assert.AreEqual(2, v.Links.Count);
            v.Show("# Only a heading");
            Assert.AreEqual(0, v.Links.Count);
            Assert.AreEqual(1, v.Page.childCount);
        }

        [Test] public void ActivatingALinkReportsItsTargetAndIgnoresUnknownIds()
        {
            MarkdownView v = Shown("[a](one.md) and [b](https://two.example)");
            var clicked = new List<string>();
            v.LinkClicked = clicked.Add;
            v.ActivateLink("1");
            v.ActivateLink("9");
            v.ActivateLink("nonsense");
            CollectionAssert.AreEqual(new[] { "https://two.example" }, clicked);
        }

        [Test] public void TheFirstBlockStartsFlushAndLaterOnesAreSpaced()
        {
            MarkdownView v = Shown("# Title\n\ntext\n\nmore");
            Assert.AreEqual(0f, v.Page[0].style.marginTop.value.value);
            Assert.Greater(v.Page[1].style.marginTop.value.value, 0f);
        }

        // ---------- link routing ----------

        [Test] public void WebAndMailLinksGoToTheSystem()
        {
            var urls = new List<string>(); var files = new List<string>();
            MarkdownPreview.OpenLink("https://example.com/x#y", "/p/README.md", urls.Add, files.Add);
            MarkdownPreview.OpenLink("mailto:a@example.com", "/p/README.md", urls.Add, files.Add);
            CollectionAssert.AreEqual(new[] { "https://example.com/x#y", "mailto:a@example.com" }, urls);
            Assert.IsEmpty(files);
        }

        [Test] public void RelativeLinksOpenTheExistingFileBesideThePreviewedOne()
        {
            string dir = TestFixtures.NewTempDir("mortise-mdlink");
            try
            {
                Directory.CreateDirectory(Path.Combine(dir, "docs"));
                string target = Path.Combine(dir, "docs", "my design.md");
                File.WriteAllText(target, "# d\n");
                var urls = new List<string>(); var files = new List<string>();

                MarkdownPreview.OpenLink("docs/my%20design.md#section", Path.Combine(dir, "README.md"), urls.Add, files.Add);
                MarkdownPreview.OpenLink("docs/missing.md", Path.Combine(dir, "README.md"), urls.Add, files.Add);
                MarkdownPreview.OpenLink("#anchor-only", Path.Combine(dir, "README.md"), urls.Add, files.Add);
                MarkdownPreview.OpenLink("docs/my%20design.md", "", urls.Add, files.Add);
                MarkdownPreview.OpenLink("ftp://example.com/x", Path.Combine(dir, "README.md"), urls.Add, files.Add);

                Assert.IsEmpty(urls);
                Assert.AreEqual(1, files.Count);
                Assert.AreEqual(Path.GetFullPath(target), files[0]);
            }
            finally { TestFixtures.DeleteTempDir(dir); }
        }
    }
}
