using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class MarkdownParserTests
    {
        private static MdBlock[] Blocks(string md) => MarkdownParser.Parse(md).Blocks.ToArray();
        private static MdBlock One(string md)
        {
            var blocks = Blocks(md);
            Assert.AreEqual(1, blocks.Length, "expected one block from: " + md);
            return blocks[0];
        }

        // ---------- headings ----------

        [TestCase("# Title", 1, "Title")]
        [TestCase("###### Six", 6, "Six")]
        [TestCase("## Closed ##", 2, "Closed")]
        [TestCase("# foo#", 1, "foo#")]
        [TestCase("   ### Indented", 3, "Indented")]
        [TestCase("#", 1, "")]
        public void AtxHeadings(string md, int level, string text)
        {
            MdBlock h = One(md);
            Assert.AreEqual(MdKind.Heading, h.Kind);
            Assert.AreEqual(level, h.Level);
            Assert.AreEqual(text, h.Text);
        }

        [TestCase("#hashtag")]
        [TestCase("#5 bolt")]
        [TestCase("####### seven")]
        public void NotAHeadingWithoutASpaceOrPastSixHashes(string md) =>
            Assert.AreEqual(MdKind.Paragraph, One(md).Kind);

        [Test] public void SetextHeadingsTakeTheParagraphAboveThem()
        {
            MdBlock h1 = One("Title\nspans lines\n===");
            Assert.AreEqual(MdKind.Heading, h1.Kind);
            Assert.AreEqual(1, h1.Level);
            Assert.AreEqual("Title\nspans lines", h1.Text);
            // Directly under a paragraph, --- is an underline, not a rule.
            MdBlock h2 = One("Sub\n---");
            Assert.AreEqual(2, h2.Level);
        }

        [Test] public void AHeadingInterruptsAParagraph()
        {
            var b = Blocks("text\n# Head\nmore");
            CollectionAssert.AreEqual(new[] { MdKind.Paragraph, MdKind.Heading, MdKind.Paragraph }, b.Select(x => x.Kind));
        }

        // ---------- rules, paragraphs ----------

        [TestCase("---")]
        [TestCase("***")]
        [TestCase("_ _ _")]
        [TestCase(" - - - -")]
        public void ThematicBreaks(string md) => Assert.AreEqual(MdKind.Rule, One(md).Kind);

        [Test] public void ARuleAfterABlankLineIsARuleNotAnUnderline()
        {
            var b = Blocks("text\n\n---\n\nmore");
            CollectionAssert.AreEqual(new[] { MdKind.Paragraph, MdKind.Rule, MdKind.Paragraph }, b.Select(x => x.Kind));
        }

        [Test] public void ParagraphLinesJoinAndBlankLinesSplit()
        {
            var b = Blocks("one\ntwo\n\nthree");
            Assert.AreEqual(2, b.Length);
            Assert.AreEqual("one\ntwo", b[0].Text);
            Assert.AreEqual("three", b[1].Text);
        }

        // ---------- code ----------

        [Test] public void FencedCodeKeepsItsTextVerbatimAndItsLanguage()
        {
            MdBlock c = One("```csharp title\nvar x = 1;\n\n  # not a heading\n```");
            Assert.AreEqual(MdKind.Code, c.Kind);
            Assert.AreEqual("csharp", c.Info);
            Assert.AreEqual("var x = 1;\n\n  # not a heading", c.Text);
        }

        [Test] public void AFenceClosesOnlyOnTheSameCharacterAtLeastAsLong()
        {
            MdBlock c = One("````\n```\ninner\n~~~~\n````");
            Assert.AreEqual("```\ninner\n~~~~", c.Text);
        }

        [Test] public void AnUnclosedFenceRunsToTheEnd() =>
            Assert.AreEqual("a\nb", One("~~~\na\nb").Text);

        [Test] public void AFenceInterruptsAParagraphAndIndentedCodeDoesNot()
        {
            CollectionAssert.AreEqual(new[] { MdKind.Paragraph, MdKind.Code }, Blocks("text\n```\ncode\n```").Select(x => x.Kind));
            Assert.AreEqual("text\nstill text", One("text\n    still text").Text);
        }

        [Test] public void IndentedCodeDropsFourColumnsAndKeepsInnerBlankLines()
        {
            MdBlock c = One("    a\n\n      b\n");
            Assert.AreEqual(MdKind.Code, c.Kind);
            Assert.AreEqual("a\n\n  b", c.Text);
        }

        [Test] public void TabsIndentLikeFourColumnStops() =>
            Assert.AreEqual(MdKind.Code, One("\tcode").Kind);

        // ---------- quotes ----------

        [Test] public void BlockQuotesNestAndContinueLazily()
        {
            MdBlock q = One("> first\nlazy line\n>\n> > deeper");
            Assert.AreEqual(MdKind.Quote, q.Kind);
            Assert.AreEqual(2, q.Children.Count);
            Assert.AreEqual("first\nlazy line", q.Children[0].Text);
            Assert.AreEqual(MdKind.Quote, q.Children[1].Kind);
            Assert.AreEqual("deeper", q.Children[1].Children[0].Text);
        }

        [Test] public void AQuoteDoesNotSwallowTheListAfterIt()
        {
            var b = Blocks("> quote\n- item");
            CollectionAssert.AreEqual(new[] { MdKind.Quote, MdKind.List }, b.Select(x => x.Kind));
        }

        // ---------- lists ----------

        [Test] public void BulletListIsTightWithOneParagraphPerItem()
        {
            MdBlock l = One("- one\n- two\n- three");
            Assert.AreEqual(MdKind.List, l.Kind);
            Assert.IsFalse(l.Ordered);
            Assert.IsTrue(l.Tight);
            CollectionAssert.AreEqual(new[] { "one", "two", "three" }, l.Items.Select(i => i.Blocks[0].Text));
        }

        [Test] public void OrderedListKeepsItsStartNumber()
        {
            MdBlock l = One("3. three\n4. four");
            Assert.IsTrue(l.Ordered);
            Assert.AreEqual(3, l.Start);
            Assert.AreEqual(2, l.Items.Count);
        }

        [Test] public void ABlankLineBetweenItemsMakesTheListLoose() =>
            Assert.IsFalse(One("- one\n\n- two").Tight);

        [Test] public void NestedListsBelongToTheItemTheyAreIndentedUnder()
        {
            MdBlock l = One("- parent\n  - child a\n  - child b\n- sibling");
            Assert.AreEqual(2, l.Items.Count);
            MdBlock nested = l.Items[0].Blocks[1];
            Assert.AreEqual(MdKind.List, nested.Kind);
            Assert.AreEqual(2, nested.Items.Count);
            Assert.IsTrue(l.Tight, "blank-free nesting stays tight");
        }

        [Test] public void AnItemHoldsContinuationParagraphsAndCode()
        {
            MdBlock l = One("1. step\n\n   detail\n\n   ```\n   code\n   ```\n2. next");
            Assert.AreEqual(2, l.Items.Count);
            CollectionAssert.AreEqual(new[] { MdKind.Paragraph, MdKind.Paragraph, MdKind.Code }, l.Items[0].Blocks.Select(x => x.Kind));
            Assert.AreEqual("code", l.Items[0].Blocks[2].Text);
        }

        [Test] public void ChangingTheBulletStartsANewList()
        {
            var b = Blocks("- a\n- b\n* c");
            Assert.AreEqual(2, b.Length);
            Assert.AreEqual(2, b[0].Items.Count);
            Assert.AreEqual(1, b[1].Items.Count);
        }

        [Test] public void OnlyAListStartingAtOneInterruptsAParagraph()
        {
            Assert.AreEqual(1, Blocks("The year was\n1984. A good year.").Length);
            Assert.AreEqual(2, Blocks("Steps:\n1. first").Length);
            Assert.AreEqual(2, Blocks("Items:\n- first").Length);
        }

        [Test] public void TaskItemsCarryTheirStateAndLoseTheBox()
        {
            MdBlock l = One("- [ ] todo\n- [x] done\n- [X] also done\n- plain [x]");
            Assert.AreEqual(false, l.Items[0].Checked);
            Assert.AreEqual("todo", l.Items[0].Blocks[0].Text);
            Assert.AreEqual(true, l.Items[1].Checked);
            Assert.AreEqual(true, l.Items[2].Checked);
            Assert.IsNull(l.Items[3].Checked);
        }

        // ---------- tables ----------

        [Test] public void TableHasHeaderAlignmentsAndBodyRows()
        {
            MdBlock t = One("| Name | Count | Note |\n|:-----|------:|:----:|\n| a | 1 | x |\n| b | 2 | y |");
            Assert.AreEqual(MdKind.Table, t.Kind);
            CollectionAssert.AreEqual(new[] { "Name", "Count", "Note" }, t.Rows[0]);
            CollectionAssert.AreEqual(new[] { MdAlign.Left, MdAlign.Right, MdAlign.Center }, t.Aligns);
            Assert.AreEqual(3, t.Rows.Count);
            CollectionAssert.AreEqual(new[] { "b", "2", "y" }, t.Rows[2]);
        }

        [Test] public void TableRowsArePaddedAndTruncatedToTheHeader()
        {
            MdBlock t = One("a | b\n--|--\nonly\n1 | 2 | 3");
            CollectionAssert.AreEqual(new[] { "only", "" }, t.Rows[1]);
            CollectionAssert.AreEqual(new[] { "1", "2" }, t.Rows[2]);
        }

        [Test] public void AnEscapedPipeStaysInItsCell() =>
            CollectionAssert.AreEqual(new[] { "`a\\|b`".Replace("\\|", "|"), "c" }, MarkdownParser.SplitRow("| `a\\|b` | c |"));

        [Test] public void AMismatchedDelimiterRowIsNotATable() =>
            Assert.AreNotEqual(MdKind.Table, Blocks("| a | b |\n| --- |\n| 1 | 2 |")[0].Kind);

        [Test] public void ATableEndsAtABlankLineAndCanFollowAParagraph()
        {
            var b = Blocks("Intro:\n| a | b |\n|---|---|\n| 1 | 2 |\n\nafter");
            CollectionAssert.AreEqual(new[] { MdKind.Paragraph, MdKind.Table, MdKind.Paragraph }, b.Select(x => x.Kind));
        }

        // ---------- references, html, front matter ----------

        [Test] public void ReferenceDefinitionsAreCollectedNotDrawn()
        {
            MarkdownDocument doc = MarkdownParser.Parse("See [the docs][Docs].\n\n[docs]: https://example.com/a \"Title\"\n[Other  Label]: <https://example.com/b>");
            Assert.AreEqual(1, doc.Blocks.Count);
            Assert.AreEqual("https://example.com/a", doc.Refs["docs"]);
            Assert.AreEqual("https://example.com/b", doc.Refs["other label"]);
        }

        [Test] public void HtmlCommentsVanishAndHtmlBlocksKeepOnlyTheirText()
        {
            var b = Blocks("<!-- a note\nover two lines -->\n\n<p align=\"center\"><b>Mortise</b> &amp; friends</p>\n\ntext");
            Assert.AreEqual(2, b.Length);
            Assert.AreEqual(MdKind.Html, b[0].Kind);
            Assert.AreEqual("Mortise & friends", b[0].Text);
        }

        [Test] public void FrontMatterBecomesAYamlBlockNotARuleAndAHeading()
        {
            var b = Blocks("---\nname: skill\ndescription: thing\n---\n\n# Title");
            Assert.AreEqual(MdKind.Code, b[0].Kind);
            Assert.AreEqual("yaml", b[0].Info);
            Assert.AreEqual("name: skill\ndescription: thing", b[0].Text);
            Assert.AreEqual(MdKind.Heading, b[1].Kind);
        }

        [Test] public void EmptyAndNullInputProduceNothing()
        {
            Assert.AreEqual(0, Blocks("").Length);
            Assert.AreEqual(0, MarkdownParser.Parse(null).Blocks.Count);
            Assert.AreEqual(0, Blocks("\n\n  \n").Length);
        }

        [Test] public void WindowsLineEndingsParseTheSame() =>
            Assert.AreEqual(2, Blocks("# T\r\n\r\ntext\r\n").Length);
    }
}
