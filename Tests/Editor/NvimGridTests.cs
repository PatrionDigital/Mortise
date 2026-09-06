using System.Collections.Generic;
using NUnit.Framework;
using PatrionDigital.Mortise.Editor;

namespace PatrionDigital.Mortise.Tests
{
    public class NvimGridTests
    {
        // Builders in the exact shape MsgPack.Decode produces: object[] and Dictionary<object,object>, longs for ints.
        private static object[] E(string name, params object[][] calls)
        {
            var arr = new object[calls.Length + 1];
            arr[0] = name;
            for (int i = 0; i < calls.Length; i++) arr[i + 1] = calls[i];
            return arr;
        }
        private static object[] C(params object[] args) => args;
        private static object[] Cell(string text, long? hl = null, long? repeat = null) =>
            repeat.HasValue ? new object[] { text, hl.Value, repeat.Value } : hl.HasValue ? new object[] { text, hl.Value } : new object[] { text };
        private static Dictionary<object, object> M(params (string k, object v)[] kv)
        {
            var d = new Dictionary<object, object>();
            foreach (var (k, v) in kv) d[k] = v;
            return d;
        }
        private static string Row(NvimGrid g, int row)
        {
            var sb = new System.Text.StringBuilder();
            for (int c = 0; c < g.Cols; c++) sb.Append(g.CellText(row, c));
            return sb.ToString();
        }

        private static NvimGrid Sized(int cols, int rows)
        {
            var g = new NvimGrid();
            g.ApplyRedraw(new object[] { E("grid_resize", C(1L, (long)cols, (long)rows)) });
            return g;
        }

        [Test] public void ResizeFillsWithSpacesAndDefaultHighlight()
        {
            var g = Sized(4, 2);
            Assert.AreEqual(4, g.Cols); Assert.AreEqual(2, g.Rows);
            Assert.AreEqual("    ", Row(g, 0));
            Assert.AreEqual(0, g.CellHl(1, 3));
            Assert.IsFalse(g.Dirty);
        }

        [Test] public void GridLineWritesCellsWithStickyHighlightAndRepeat()
        {
            var g = Sized(8, 1);
            g.ApplyRedraw(new object[] {
                E("grid_line", C(1L, 0L, 1L, new object[] { Cell("a", 5), Cell("b"), Cell("-", 7, 3) }, false)),
            });
            Assert.AreEqual(" ab---  ", Row(g, 0));
            Assert.AreEqual(5, g.CellHl(0, 1));
            Assert.AreEqual(5, g.CellHl(0, 2), "hl is sticky within one call");
            Assert.AreEqual(7, g.CellHl(0, 4));
            Assert.AreEqual(0, g.CellHl(0, 6), "untouched cells keep their highlight");
        }

        [Test] public void DoubleWidthRightHalfIsEmptyString()
        {
            var g = Sized(4, 1);
            g.ApplyRedraw(new object[] { E("grid_line", C(1L, 0L, 0L, new object[] { Cell("日", 1), Cell(""), Cell("x") }, false)) });
            Assert.AreEqual("日", g.CellText(0, 0));
            Assert.AreEqual("", g.CellText(0, 1));
            Assert.AreEqual("x", g.CellText(0, 2));
        }

        [Test] public void FlushMarksDirtyAndClearDirtyResets()
        {
            var g = Sized(2, 1);
            g.ApplyRedraw(new object[] { E("flush", C()) });
            Assert.IsTrue(g.Dirty);
            g.ClearDirty();
            Assert.IsFalse(g.Dirty);
        }

        [Test] public void ScrollMovesRowsUpAndLeavesVacatedRowsForNvimToRedraw()
        {
            var g = Sized(3, 4);
            for (long r = 0; r < 4; r++)
                g.ApplyRedraw(new object[] { E("grid_line", C(1L, r, 0L, new object[] { Cell(r.ToString(), 1, 3) }, false)) });
            // scroll region rows 0..4, cols 0..3, by +1 (content moves up)
            g.ApplyRedraw(new object[] { E("grid_scroll", C(1L, 0L, 4L, 0L, 3L, 1L, 0L)) });
            Assert.AreEqual("111", Row(g, 0));
            Assert.AreEqual("222", Row(g, 1));
            Assert.AreEqual("333", Row(g, 2));
            // row 3 is whatever was there; nvim sends grid_line for it next. We do not assert on it.
            g.ApplyRedraw(new object[] { E("grid_scroll", C(1L, 0L, 4L, 0L, 3L, -2L, 0L)) });
            Assert.AreEqual("111", Row(g, 2));
        }

        [Test] public void ScrollWithInvertedRegionIsIgnored()
        {
            var g = Sized(3, 4);
            for (long r = 0; r < 4; r++)
                g.ApplyRedraw(new object[] { E("grid_line", C(1L, r, 0L, new object[] { Cell(r.ToString(), 1, 3) }, false)) });
            // left (3) > right (0) after clamping to Cols=3: an inverted region, not a real scroll.
            Assert.DoesNotThrow(() => g.ApplyRedraw(new object[] { E("grid_scroll", C(1L, 0L, 4L, 3L, 0L, 1L, 0L)) }));
            Assert.AreEqual("000", Row(g, 0));
            Assert.AreEqual("111", Row(g, 1));
            Assert.AreEqual("222", Row(g, 2));
            Assert.AreEqual("333", Row(g, 3));
        }

        [Test] public void ClearBlanksEverything()
        {
            var g = Sized(2, 1);
            g.ApplyRedraw(new object[] { E("grid_line", C(1L, 0L, 0L, new object[] { Cell("z", 4, 2) }, false)) });
            g.ApplyRedraw(new object[] { E("grid_clear", C(1L)) });
            Assert.AreEqual("  ", Row(g, 0));
            Assert.AreEqual(0, g.CellHl(0, 0));
        }

        [Test] public void CursorAndBusyAndMouseAndTitle()
        {
            var g = Sized(5, 5);
            g.ApplyRedraw(new object[] {
                E("grid_cursor_goto", C(1L, 2L, 3L)), E("busy_start", C()), E("mouse_off", C()), E("set_title", C("Foo.cs")),
            });
            Assert.AreEqual(2, g.CursorRow); Assert.AreEqual(3, g.CursorCol);
            Assert.IsTrue(g.Busy); Assert.IsFalse(g.MouseEnabled); Assert.AreEqual("Foo.cs", g.Title);
            g.ApplyRedraw(new object[] { E("busy_stop", C()), E("mouse_on", C()) });
            Assert.IsFalse(g.Busy); Assert.IsTrue(g.MouseEnabled);
        }

        [Test] public void HighlightsAndDefaultColors()
        {
            var g = Sized(1, 1);
            g.ApplyRedraw(new object[] {
                E("default_colors_set", C(0xABCDEFL, 0x102030L, 0xFF0000L, -1L, -1L)),
                E("hl_attr_define", C(3L, M(("foreground", 0x112233L), ("bold", true), ("reverse", true)), M(), new object[0])),
            });
            Assert.AreEqual(0xABCDEF, g.DefaultColors.Foreground);
            Assert.AreEqual(0x102030, g.DefaultColors.Background);
            var h = g.HighlightFor(3);
            Assert.AreEqual(0x112233, h.Foreground);
            Assert.AreEqual(-1, h.Background, "unset colour means default");
            Assert.IsTrue(h.Bold); Assert.IsTrue(h.Reverse); Assert.IsFalse(h.Italic);
            Assert.AreEqual(-1, g.HighlightFor(0).Foreground, "id 0 is the default highlight");
            Assert.AreEqual(-1, g.HighlightFor(999).Foreground, "unknown ids fall back to default rather than throwing");
        }

        [Test] public void ModesAreTrackedByIndex()
        {
            var g = Sized(1, 1);
            g.ApplyRedraw(new object[] {
                E("mode_info_set", C(true, new object[] {
                    M(("name", "normal"), ("cursor_shape", "block"), ("cell_percentage", 0L), ("attr_id", 0L)),
                    M(("name", "insert"), ("cursor_shape", "vertical"), ("cell_percentage", 25L), ("attr_id", 0L)),
                })),
                E("mode_change", C("insert", 1L)),
            });
            Assert.AreEqual(2, g.Modes.Count);
            Assert.AreEqual("vertical", g.CurrentMode.CursorShape);
            Assert.AreEqual(25, g.CurrentMode.CellPercentage);
        }

        [Test] public void UnknownEventsAreCountedNotThrown()
        {
            var g = Sized(1, 1);
            g.ApplyRedraw(new object[] { E("win_viewport", C(2L, 1000L, 0L, 10L, 0L, 0L, 20L, 0L)), E("option_set", C("ambiwidth", "single")) });
            Assert.AreEqual(1, g.UnknownEvents, "option_set is known-and-ignored; win_viewport is unknown");
            CollectionAssert.Contains(g.UnknownEventNames, "win_viewport");
        }

        [Test] public void OutOfRangeWritesAreIgnored()
        {
            var g = Sized(2, 1);
            Assert.DoesNotThrow(() => g.ApplyRedraw(new object[] {
                E("grid_line", C(1L, 5L, 0L, new object[] { Cell("x", 1) }, false)),
                E("grid_line", C(1L, 0L, 1L, new object[] { Cell("y", 1, 5) }, false)),
                E("grid_cursor_goto", C(1L, 9L, 9L)),
            }));
            Assert.AreEqual(" y", Row(g, 0));
        }
    }
}
