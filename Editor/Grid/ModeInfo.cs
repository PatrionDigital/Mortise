using System.Collections.Generic;

namespace PatrionDigital.Mortise.Editor
{
    internal sealed class ModeInfo
    {
        internal string Name = "normal";
        internal string CursorShape = "block";
        internal int CellPercentage;
        internal int AttrId;

        internal static readonly ModeInfo Fallback = new ModeInfo();

        internal static ModeInfo FromMap(Dictionary<object, object> m)
        {
            var info = new ModeInfo();
            if (m == null) return info;
            if (m.TryGetValue("name", out object n) && n is string ns) info.Name = ns;
            if (m.TryGetValue("cursor_shape", out object s) && s is string ss) info.CursorShape = ss;
            if (m.TryGetValue("cell_percentage", out object p) && p is long pl) info.CellPercentage = (int)pl;
            if (m.TryGetValue("attr_id", out object a) && a is long al) info.AttrId = (int)al;
            return info;
        }
    }
}
