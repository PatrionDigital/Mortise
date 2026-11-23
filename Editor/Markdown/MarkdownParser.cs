using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PatrionDigital.Mortise.Editor
{
    internal enum MdKind { Heading, Paragraph, Code, Quote, List, Rule, Table, Html }
    internal enum MdAlign { None, Left, Center, Right }

    internal sealed class MdBlock
    {
        internal MdKind Kind;
        /// <summary>Heading level 1–6.</summary>
        internal int Level;
        /// <summary>Inline source for a heading or paragraph; literal text for code; tag-stripped text for HTML.</summary>
        internal string Text;
        /// <summary>A code block's language (the first word of the info string), or null.</summary>
        internal string Info;
        /// <summary>A block quote's content.</summary>
        internal List<MdBlock> Children;
        internal List<MdListItem> Items;
        internal bool Ordered;
        internal int Start = 1;
        /// <summary>A tight list draws its items without paragraph spacing.</summary>
        internal bool Tight = true;
        internal MdAlign[] Aligns;
        /// <summary>Table rows of inline source; row 0 is the header.</summary>
        internal List<string[]> Rows;
    }

    internal sealed class MdListItem
    {
        internal readonly List<MdBlock> Blocks = new List<MdBlock>();
        /// <summary>Null for an ordinary item; otherwise a task item's state.</summary>
        internal bool? Checked;
    }

    internal sealed class MarkdownDocument
    {
        internal readonly List<MdBlock> Blocks = new List<MdBlock>();
        /// <summary>Link reference definitions, keyed by normalised label.</summary>
        internal readonly Dictionary<string, string> Refs = new Dictionary<string, string>();
    }

    /// <summary>
    /// Markdown's block structure, written for this package against the GitHub Flavored
    /// Markdown spec (0.29-gfm, itself CommonMark plus tables, task lists, strikethrough and
    /// extended autolinks). The spec was the reference; no parser's code was copied.
    /// <para>
    /// It is a line-oriented recursive parser, not the spec's two-phase container algorithm,
    /// and it is meant for reading READMEs and design docs, not for conformance. Known
    /// departures: tabs are expanded to four-column stops up front; a list is loose only when
    /// a blank line separates two items or an item holds two paragraphs; HTML blocks are
    /// shown as their text with the tags removed, and HTML comments are dropped.
    /// </para>
    /// </summary>
    internal static class MarkdownParser
    {
        private static readonly Regex FenceRx = new Regex(@"^( {0,3})(`{3,}|~{3,})(.*)$");
        private static readonly Regex CloseFenceRx = new Regex(@"^ {0,3}(`{3,}|~{3,})\s*$");
        private static readonly Regex AtxRx = new Regex(@"^ {0,3}(#{1,6})(?:[ ]+(.*))?$");
        private static readonly Regex AtxCloseRx = new Regex(@"(?:^|[ ]+)#+[ ]*$");
        private static readonly Regex HrRx = new Regex(@"^ {0,3}([-_*])(?:[ ]*\1){2,}[ ]*$");
        private static readonly Regex QuoteRx = new Regex(@"^ {0,3}> ?(.*)$");
        private static readonly Regex ListRx = new Regex(@"^( {0,3})([-+*]|\d{1,9}[.)])( +|$)(.*)$");
        private static readonly Regex SetextRx = new Regex(@"^ {0,3}(=+|-+)[ ]*$");
        private static readonly Regex DelimRowRx = new Regex(@"^ {0,3}\|?[ ]*:?-+:?[ ]*(?:\|[ ]*:?-+:?[ ]*)*\|?[ ]*$");
        private static readonly Regex TaskRx = new Regex(@"^\[([ xX])\][ ]+(?=\S)");
        private static readonly Regex RefRx = new Regex(
            @"^ {0,3}\[((?:[^\]\\]|\\.)+)\]:[ ]*(?:<([^>]*)>|(\S+))(?:[ ]+(?:""[^""]*""|'[^']*'|\([^)]*\)))?[ ]*$");
        private static readonly Regex FrontMatterKeyRx = new Regex(@"^[A-Za-z_][\w-]*[ ]*:");
        private static readonly Regex HtmlBlockTagRx = new Regex(
            @"^ {0,3}</?(?:address|article|aside|blockquote|center|dd|details|dialog|div|dl|dt|fieldset|figcaption|figure|footer|form|" +
            @"h[1-6]|header|hr|iframe|li|main|nav|ol|p|picture|pre|script|section|style|summary|table|tbody|td|tfoot|th|thead|tr|ul)" +
            @"(?:\s|/?>|$)", RegexOptions.IgnoreCase);
        private static readonly Regex HtmlLoneTagRx = new Regex(@"^ {0,3}</?[A-Za-z][^<>]*>[ ]*$");
        private static readonly Regex HtmlTagRx = new Regex(@"<!--.*?-->|</?[A-Za-z][^<>]*>", RegexOptions.Singleline);
        private static readonly Regex WhitespaceRx = new Regex(@"\s+");

        internal static MarkdownDocument Parse(string text)
        {
            var doc = new MarkdownDocument();
            var lines = new List<string>();
            foreach (string raw in (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
                lines.Add(ExpandTabs(raw));

            int start = 0;
            // YAML front matter, as skill files and some docs carry: shown as a code block
            // instead of as a rule followed by a run-on paragraph.
            if (lines.Count > 2 && lines[0].TrimEnd() == "---" && FrontMatterKeyRx.IsMatch(lines[1]))
            {
                int end = lines.FindIndex(1, l => l.TrimEnd() == "---" || l.TrimEnd() == "...");
                if (end > 1)
                {
                    doc.Blocks.Add(new MdBlock { Kind = MdKind.Code, Info = "yaml", Text = string.Join("\n", lines.GetRange(1, end - 1)) });
                    start = end + 1;
                }
            }

            ParseBlocks(lines.GetRange(start, lines.Count - start), doc.Blocks, doc.Refs);
            return doc;
        }

        /// <summary>Case-folded, whitespace-collapsed link label, the key reference links match on.</summary>
        internal static string NormalizeLabel(string label) =>
            WhitespaceRx.Replace(label ?? "", " ").Trim().ToLowerInvariant();

        internal static string StripHtml(string html) =>
            WhitespaceRx.Replace(System.Net.WebUtility.HtmlDecode(HtmlTagRx.Replace(html ?? "", " ")), " ").Trim();

        private static void ParseBlocks(List<string> lines, List<MdBlock> output, Dictionary<string, string> refs)
        {
            int i = 0;
            while (i < lines.Count)
            {
                string line = lines[i];
                if (IsBlank(line)) { i++; continue; }

                if (Indent(line) >= 4)
                {
                    var code = new List<string>();
                    while (i < lines.Count && (IsBlank(lines[i]) || Indent(lines[i]) >= 4))
                    {
                        code.Add(lines[i].Length >= 4 ? lines[i].Substring(4) : "");
                        i++;
                    }
                    while (code.Count > 0 && IsBlank(code[code.Count - 1])) code.RemoveAt(code.Count - 1);
                    output.Add(new MdBlock { Kind = MdKind.Code, Text = string.Join("\n", code) });
                    continue;
                }

                Match m = FenceRx.Match(line);
                if (IsFenceOpen(m))
                {
                    int fenceIndent = m.Groups[1].Length;
                    char fenceChar = m.Groups[2].Value[0];
                    int fenceLength = m.Groups[2].Length;
                    string info = m.Groups[3].Value.Trim();
                    int space = info.IndexOf(' ');
                    if (space >= 0) info = info.Substring(0, space);
                    var code = new List<string>();
                    i++;
                    while (i < lines.Count)
                    {
                        Match close = CloseFenceRx.Match(lines[i]);
                        if (close.Success && close.Groups[1].Value[0] == fenceChar && close.Groups[1].Length >= fenceLength) { i++; break; }
                        code.Add(StripIndent(lines[i], fenceIndent));
                        i++;
                    }
                    output.Add(new MdBlock { Kind = MdKind.Code, Info = info.Length > 0 ? info : null, Text = string.Join("\n", code) });
                    continue;
                }

                m = AtxRx.Match(line);
                if (m.Success)
                {
                    output.Add(new MdBlock { Kind = MdKind.Heading, Level = m.Groups[1].Length, Text = AtxCloseRx.Replace(m.Groups[2].Value, "").Trim() });
                    i++;
                    continue;
                }

                if (HrRx.IsMatch(line)) { output.Add(new MdBlock { Kind = MdKind.Rule }); i++; continue; }

                if (QuoteRx.IsMatch(line))
                {
                    var inner = new List<string>();
                    while (i < lines.Count)
                    {
                        Match q = QuoteRx.Match(lines[i]);
                        if (q.Success) inner.Add(q.Groups[1].Value);
                        else if (!IsBlank(lines[i]) && LazyOk(inner) && !StartsBlock(lines, i)) inner.Add(lines[i]);
                        else break;
                        i++;
                    }
                    var quote = new MdBlock { Kind = MdKind.Quote, Children = new List<MdBlock>() };
                    ParseBlocks(inner, quote.Children, refs);
                    output.Add(quote);
                    continue;
                }

                if (ListRx.IsMatch(line)) { output.Add(ParseList(lines, ref i, refs)); continue; }

                if (IsTableStart(lines, i)) { output.Add(ParseTable(lines, ref i)); continue; }

                if (line.TrimStart().StartsWith("<!--", StringComparison.Ordinal))
                {
                    // A comment is an author's note to other authors; a reader sees nothing.
                    while (i < lines.Count && lines[i].IndexOf("-->", StringComparison.Ordinal) < 0) i++;
                    i++;
                    continue;
                }

                if (HtmlBlockTagRx.IsMatch(line) || HtmlLoneTagRx.IsMatch(line))
                {
                    var html = new List<string>();
                    while (i < lines.Count && !IsBlank(lines[i])) { html.Add(lines[i]); i++; }
                    string text = StripHtml(string.Join("\n", html));
                    if (text.Length > 0) output.Add(new MdBlock { Kind = MdKind.Html, Text = text });
                    continue;
                }

                m = RefRx.Match(line);
                if (m.Success && !m.Groups[1].Value.StartsWith("^", StringComparison.Ordinal))
                {
                    string key = NormalizeLabel(m.Groups[1].Value);
                    string dest = m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value;
                    if (!refs.ContainsKey(key)) refs[key] = dest;   // the first definition wins
                    i++;
                    continue;
                }

                // Paragraph, or a setext heading if an underline follows it.
                var para = new List<string> { line.TrimStart() };
                i++;
                int level = 0;
                while (i < lines.Count)
                {
                    string l = lines[i];
                    if (IsBlank(l)) break;
                    Match setext = SetextRx.Match(l);
                    if (setext.Success) { level = setext.Groups[1].Value[0] == '=' ? 1 : 2; i++; break; }
                    if (StartsBlock(lines, i) || IsTableStart(lines, i)) break;
                    para.Add(l.TrimStart());
                    i++;
                }
                string joined = string.Join("\n", para).TrimEnd();
                output.Add(level > 0
                    ? new MdBlock { Kind = MdKind.Heading, Level = level, Text = joined }
                    : new MdBlock { Kind = MdKind.Paragraph, Text = joined });
            }
        }

        private static MdBlock ParseList(List<string> lines, ref int i, Dictionary<string, string> refs)
        {
            Match first = ListRx.Match(lines[i]);
            char type = ListType(first);
            var list = new MdBlock { Kind = MdKind.List, Items = new List<MdListItem>(), Ordered = char.IsDigit(first.Groups[2].Value[0]) };
            if (list.Ordered) list.Start = ParseStart(first.Groups[2].Value);

            while (i < lines.Count)
            {
                Match m = ListRx.Match(lines[i]);
                if (!m.Success || ListType(m) != type || HrRx.IsMatch(lines[i])) break;

                int spaces = m.Groups[3].Length;
                string rest = m.Groups[4].Value;
                // Content starts W+N columns in; a marker followed by 5+ spaces is one space
                // and an indented code block, and an empty first line counts as one space.
                bool oneSpace = spaces == 0 || spaces > 4 || rest.Length == 0;
                int contentIndent = m.Groups[1].Length + m.Groups[2].Length + (oneSpace ? 1 : spaces);
                var body = new List<string> { spaces > 4 ? new string(' ', spaces - 1) + rest : rest };
                i++;

                int pendingBlanks = 0;
                while (i < lines.Count)
                {
                    string l = lines[i];
                    if (IsBlank(l)) { pendingBlanks++; i++; continue; }
                    if (Indent(l) >= contentIndent)
                    {
                        for (; pendingBlanks > 0; pendingBlanks--) body.Add("");
                        body.Add(l.Substring(contentIndent));
                        i++;
                        continue;
                    }
                    // A lazy line continues the item's paragraph, but any list marker out here
                    // is a sibling or a new list: "4." cannot interrupt a paragraph, yet it
                    // does follow "3.".
                    if (pendingBlanks == 0 && LazyOk(body) && !StartsBlock(lines, i) && !ListRx.IsMatch(l)) { body.Add(l.TrimStart()); i++; continue; }
                    break;
                }

                var item = new MdListItem();
                ParseBlocks(body, item.Blocks, refs);
                if (item.Blocks.Count > 0 && item.Blocks[0].Kind == MdKind.Paragraph)
                {
                    Match task = TaskRx.Match(item.Blocks[0].Text);
                    if (task.Success)
                    {
                        item.Checked = task.Groups[1].Value != " ";
                        item.Blocks[0].Text = item.Blocks[0].Text.Substring(task.Length);
                    }
                }
                list.Items.Add(item);

                int paragraphs = 0;
                foreach (MdBlock b in item.Blocks) if (b.Kind == MdKind.Paragraph) paragraphs++;
                if (paragraphs > 1) list.Tight = false;

                bool another = false;
                if (i < lines.Count)
                {
                    Match next = ListRx.Match(lines[i]);
                    another = next.Success && ListType(next) == type && !HrRx.IsMatch(lines[i]);
                }
                if (!another) break;
                if (pendingBlanks > 0) list.Tight = false;
            }
            return list;
        }

        private static MdBlock ParseTable(List<string> lines, ref int i)
        {
            string[] header = SplitRow(lines[i]);
            string[] delims = SplitRow(lines[i + 1]);
            var table = new MdBlock { Kind = MdKind.Table, Rows = new List<string[]> { header }, Aligns = new MdAlign[header.Length] };
            for (int c = 0; c < delims.Length; c++)
            {
                bool left = delims[c].StartsWith(":", StringComparison.Ordinal), right = delims[c].EndsWith(":", StringComparison.Ordinal);
                table.Aligns[c] = left && right ? MdAlign.Center : right ? MdAlign.Right : left ? MdAlign.Left : MdAlign.None;
            }
            i += 2;
            while (i < lines.Count && !IsBlank(lines[i]) && !StartsBlock(lines, i))
            {
                // Short rows are padded with empty cells; extra cells are dropped.
                string[] cells = SplitRow(lines[i]);
                var row = new string[header.Length];
                for (int c = 0; c < row.Length; c++) row[c] = c < cells.Length ? cells[c] : "";
                table.Rows.Add(row);
                i++;
            }
            return table;
        }

        private static bool IsTableStart(List<string> lines, int i)
        {
            if (i + 1 >= lines.Count || lines[i].IndexOf('|') < 0 || !DelimRowRx.IsMatch(lines[i + 1])) return false;
            return SplitRow(lines[i]).Length == SplitRow(lines[i + 1]).Length;
        }

        /// <summary>Splits a table row on unescaped pipes; <c>\|</c> is a literal pipe, in code spans too.</summary>
        internal static string[] SplitRow(string line)
        {
            string s = line.Trim();
            if (s.StartsWith("|", StringComparison.Ordinal)) s = s.Substring(1);
            if (s.EndsWith("|", StringComparison.Ordinal) && !s.EndsWith("\\|", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
            var cells = new List<string>();
            var cell = new StringBuilder();
            for (int k = 0; k < s.Length; k++)
            {
                if (s[k] == '\\' && k + 1 < s.Length && s[k + 1] == '|') { cell.Append('|'); k++; }
                else if (s[k] == '|') { cells.Add(cell.ToString().Trim()); cell.Clear(); }
                else cell.Append(s[k]);
            }
            cells.Add(cell.ToString().Trim());
            return cells.ToArray();
        }

        /// <summary>True when the line would open a block that may interrupt a paragraph.</summary>
        private static bool StartsBlock(List<string> lines, int i)
        {
            string line = lines[i];
            if (AtxRx.IsMatch(line) || HrRx.IsMatch(line) || QuoteRx.IsMatch(line) || IsFenceOpen(FenceRx.Match(line))) return true;
            if (HtmlBlockTagRx.IsMatch(line) || line.TrimStart().StartsWith("<!--", StringComparison.Ordinal)) return true;
            Match m = ListRx.Match(line);
            if (!m.Success || m.Groups[4].Value.Length == 0) return false;      // an empty item cannot interrupt
            string marker = m.Groups[2].Value;
            return !char.IsDigit(marker[0]) || ParseStart(marker) == 1;          // nor can an ordered list not starting at 1
        }

        /// <summary>Whether the collected lines end in an open paragraph a lazy line could continue.</summary>
        private static bool LazyOk(List<string> collected)
        {
            if (collected.Count == 0) return false;
            string last = collected[collected.Count - 1];
            if (IsBlank(last) || Indent(last) >= 4 || AtxRx.IsMatch(last) || HrRx.IsMatch(last)) return false;
            bool inFence = false;
            foreach (string l in collected) if (IsFenceOpen(FenceRx.Match(l)) || (inFence && CloseFenceRx.IsMatch(l))) inFence = !inFence;
            return !inFence;
        }

        // A backtick fence's info string cannot itself contain a backtick: that is a code span.
        private static bool IsFenceOpen(Match m) =>
            m.Success && !(m.Groups[2].Value[0] == '`' && m.Groups[3].Value.IndexOf('`') >= 0);

        // Changing the bullet character or the ordered delimiter starts a new list.
        private static char ListType(Match m)
        {
            string marker = m.Groups[2].Value;
            return marker[marker.Length - 1];
        }

        private static int ParseStart(string marker) =>
            int.TryParse(marker.Substring(0, marker.Length - 1), out int n) ? n : 1;

        private static bool IsBlank(string line) => string.IsNullOrWhiteSpace(line);

        private static int Indent(string line)
        {
            int n = 0;
            while (n < line.Length && line[n] == ' ') n++;
            return n;
        }

        private static string StripIndent(string line, int max)
        {
            int n = Math.Min(Indent(line), max);
            return line.Substring(n);
        }

        private static string ExpandTabs(string line)
        {
            if (line.IndexOf('\t') < 0) return line;
            var sb = new StringBuilder(line.Length + 8);
            foreach (char c in line)
            {
                if (c == '\t') do sb.Append(' '); while (sb.Length % 4 != 0);
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
