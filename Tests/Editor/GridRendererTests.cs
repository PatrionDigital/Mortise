using System.Linq;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class GridRendererTests
    {
        [Test] public void RunsCoalesceEqualHighlightsAndSplitOnChange()
        {
            var g = new NvimGrid();
            g.ApplyRedraw(new object[] {
                new object[] { "grid_resize", new object[] { 1L, 6L, 1L } },
                new object[] { "grid_line", new object[] { 1L, 0L, 0L, new object[] {
                    new object[] { "a", 1L }, new object[] { "b" }, new object[] { "c", 2L }, new object[] { " ", 0L, 3L } }, false } },
            });
            var runs = GridRenderer.Runs(g, 0).ToList();
            Assert.AreEqual((0, 2, 1), runs[0]);
            Assert.AreEqual((2, 1, 2), runs[1]);
            Assert.AreEqual((3, 3, 0), runs[2]);
            Assert.AreEqual(3, runs.Count);
        }

        [Test] public void DoubleWidthRightHalvesStayInTheirRun()
        {
            var g = new NvimGrid();
            g.ApplyRedraw(new object[] {
                new object[] { "grid_resize", new object[] { 1L, 3L, 1L } },
                new object[] { "grid_line", new object[] { 1L, 0L, 0L, new object[] {
                    new object[] { "日", 1L }, new object[] { "" }, new object[] { "x", 1L } }, false } },
            });
            var runs = GridRenderer.Runs(g, 0).ToList();
            Assert.AreEqual(1, runs.Count);
            Assert.AreEqual((0, 3, 1), runs[0]);
        }
    }
}
