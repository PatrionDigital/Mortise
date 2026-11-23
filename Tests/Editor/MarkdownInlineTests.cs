using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class MarkdownInlineTests
    {
        private const string L = "#LINK", C = "#CODE";
        private static MdInlineContext Ctx() => new MdInlineContext { LinkColor = L, CodeColor = C };
        private static string R(string md) => MarkdownInline.ToRichText(md, Ctx());
        private static string Link(int id, string inner) => "<link=\"" + id + "\"><color=" + L + "><u>" + inner + "</u></color></link>";
        private static string Code(string inner) => "<color=" + C + ">" + inner + "</color>";

        // ---------- emphasis ----------

        [TestCase("*a*", "<i>a</i>")]
        [TestCase("_a_", "<i>a</i>")]
        [TestCase("**a**", "<b>a</b>")]
        [TestCase("__a__", "<b>a</b>")]
        [TestCase("***a***", "<i><b>a</b></i>")]
        [TestCase("**bold and *nested* text**", "<b>bold and <i>nested</i> text</b>")]
        [TestCase("~~gone~~", "<s>gone</s>")]
        [TestCase("~gone~", "<s>gone</s>")]
        [TestCase("foo*bar*", "foo<i>bar</i>")]
        public void Emphasis(string md, string rich) => Assert.AreEqual(rich, R(md));

        [TestCase("snake_case_name")]
        [TestCase("2 * 3 * 4")]
        [TestCase("a * b")]
        [TestCase("*unclosed")]
        [TestCase("~~~three~~~")]
        [TestCase("** not bold **")]
        public void WhatIsNotEmphasisStaysLiteral(string md) => Assert.AreEqual(md, R(md));

        [Test] public void EscapedDelimitersAreLiteral() =>
            Assert.AreEqual("*not em* and \\ stays", R("\\*not em\\* and \\ stays"));

        // ---------- code ----------

        [Test] public void CodeSpansAreTintedAndTheirContentIsNotParsed() =>
            Assert.AreEqual("use " + Code("*x* [a](b)") + " here", R("use `*x* [a](b)` here"));

        [Test] public void DoubleBackticksHoldABacktickAndStripOnePaddingSpace() =>
            Assert.AreEqual(Code("a ` b"), R("`` a ` b ``"));

        [Test] public void AnUnclosedBacktickIsLiteral() => Assert.AreEqual("a ` b", R("a ` b"));

        // ---------- escaping for the label ----------

        [Test] public void AngleBracketsFromTheUserCannotBecomeRichTextTags()
        {
            Assert.AreEqual("a " + MarkdownInline.LiteralLt + " b", R("a < b"));
            Assert.AreEqual(Code("List" + MarkdownInline.LiteralLt + "b>"), R("`List<b>`"));
            Assert.AreEqual("x" + MarkdownInline.LiteralLt + "y", MarkdownInline.Escape("x<y"));
        }

        [Test] public void InlineHtmlTagsAreDroppedAndTheirTextKept()
        {
            Assert.AreEqual("press Ctrl now", R("press <kbd>Ctrl</kbd> now"));
            Assert.AreEqual("a\nb", R("a<br>b"));
            Assert.AreEqual("ab", R("a<!-- hidden -->b"));
        }

        [Test] public void EntitiesDecode() => Assert.AreEqual("a & b " + MarkdownInline.LiteralLt + " c", R("a &amp; b &lt; c"));

        // ---------- breaks and spaces ----------

        [Test] public void LineEndingsAreSpacesUnlessHard()
        {
            Assert.AreEqual("one two", R("one\ntwo"));
            Assert.AreEqual("one\ntwo", R("one  \ntwo"));
            Assert.AreEqual("one\ntwo", R("one\\\ntwo"));
        }

        [Test] public void RunsOfSpacesCollapse() => Assert.AreEqual("a b", R("a     b"));

        // ---------- links ----------

        [Test] public void InlineLinksRecordTheirTargetInOrder()
        {
            var ctx = Ctx();
            string rich = MarkdownInline.ToRichText("[one](https://a.example \"t\") and [**two**](<b c.md>)", ctx);
            Assert.AreEqual(Link(0, "one") + " and " + Link(1, "<b>two</b>"), rich);
            CollectionAssert.AreEqual(new[] { "https://a.example", "b c.md" }, ctx.Links);
        }

        [Test] public void ParenthesesInADestinationBalance()
        {
            var ctx = Ctx();
            MarkdownInline.ToRichText("[wiki](https://e.org/A_(b))", ctx);
            Assert.AreEqual("https://e.org/A_(b)", ctx.Links[0]);
        }

        [Test] public void ReferenceLinksResolveFullCollapsedAndShortcut()
        {
            var ctx = Ctx();
            ctx.Refs["docs"] = "https://docs.example";
            string rich = MarkdownInline.ToRichText("[text][Docs] [docs][] [DOCS] [missing]", ctx);
            Assert.AreEqual(Link(0, "text") + " " + Link(1, "docs") + " " + Link(2, "DOCS") + " [missing]", rich);
            Assert.AreEqual(3, ctx.Links.Count);
        }

        [Test] public void BracketsThatAreNotLinksStayLiteral()
        {
            Assert.AreEqual("[x] and [^1] and a[0]", R("[x] and [^1] and a[0]"));
        }

        [Test] public void AutolinksAndBareUrls()
        {
            var ctx = Ctx();
            string rich = MarkdownInline.ToRichText("<https://a.example/x> see https://b.example/y. (www.c.example)", ctx);
            Assert.AreEqual(Link(0, "https://a.example/x") + " see " + Link(1, "https://b.example/y") + ". (" + Link(2, "www.c.example") + ")", rich);
            CollectionAssert.AreEqual(new[] { "https://a.example/x", "https://b.example/y", "http://www.c.example" }, ctx.Links);
        }

        [Test] public void WordsThatOnlyStartLikeAUrlAreText() =>
            Assert.AreEqual("http and www and https://", R("http and www and https://"));

        [Test] public void ImagesBecomeALinkLabelledWithTheAltText()
        {
            var ctx = Ctx();
            string rich = MarkdownInline.ToRichText("![The window](docs/shot.png)", ctx);
            Assert.AreEqual(Link(0, "[image: The window]"), rich);
            Assert.AreEqual("docs/shot.png", ctx.Links[0]);
        }

        [Test] public void NullSourceIsEmpty() => Assert.AreEqual("", R(null));
    }
}
