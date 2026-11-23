using System.Collections.Generic;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>One `hl_attr_define` entry. Colours are 0xRRGGBB; -1 means "use the default".</summary>
    internal struct Highlight
    {
        internal int Foreground, Background, Special;
        internal bool Bold, Italic, Underline, Undercurl, Strikethrough, Reverse;

        internal static readonly Highlight Default = new Highlight { Foreground = -1, Background = -1, Special = -1 };

        internal static Highlight FromAttrMap(Dictionary<object, object> rgb)
        {
            var h = Default;
            if (rgb == null) return h;
            h.Foreground = Colour(rgb, "foreground");
            h.Background = Colour(rgb, "background");
            h.Special = Colour(rgb, "special");
            h.Bold = Flag(rgb, "bold");
            h.Italic = Flag(rgb, "italic");
            h.Underline = Flag(rgb, "underline") || Flag(rgb, "underdouble") || Flag(rgb, "underdotted") || Flag(rgb, "underdashed");
            h.Undercurl = Flag(rgb, "undercurl");
            h.Strikethrough = Flag(rgb, "strikethrough");
            h.Reverse = Flag(rgb, "reverse");
            return h;
        }

        private static int Colour(Dictionary<object, object> m, string key) =>
            m.TryGetValue(key, out object v) && v is long l ? (int)l : -1;

        private static bool Flag(Dictionary<object, object> m, string key) =>
            m.TryGetValue(key, out object v) && v is bool b && b;
    }
}
