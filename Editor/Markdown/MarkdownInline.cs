using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>What inline rendering needs from the document, and where it records the links it finds.</summary>
    internal sealed class MdInlineContext
    {
        internal Dictionary<string, string> Refs = new Dictionary<string, string>();
        /// <summary>Link targets in order of appearance; a link's rich-text id is its index here.</summary>
        internal readonly List<string> Links = new List<string>();
        internal string LinkColor = "#4C9AFF";
        internal string CodeColor = "#D19A66";
    }

    /// <summary>
    /// Markdown's inline syntax, rendered to the rich text a UI Toolkit label draws:
    /// <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;s&gt;</c>, <c>&lt;u&gt;</c>, <c>&lt;color&gt;</c> and
    /// <c>&lt;link&gt;</c>. Emphasis follows the GFM spec's delimiter-run rules (left- and
    /// right-flanking runs, the intraword underscore rule, the multiple-of-three rule).
    /// <para>
    /// Rich text cannot change font inside a label, so a code span is tinted, not monospaced.
    /// Images are not drawn; one becomes a link to its source labelled with its alt text.
    /// Inline HTML tags are dropped and their content kept.
    /// </para>
    /// </summary>
    internal static class MarkdownInline
    {
        // A label would read the user's own "<b>" as a tag. A zero-width space after the
        // angle bracket makes every such sequence an invalid tag, which is drawn literally.
        internal const string LiteralLt = "<​";

        private const string AsciiPunctuation = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";

        private static readonly Regex EntityRx = new Regex(@"\G&(?:#\d{1,7}|#[xX][0-9a-fA-F]{1,6}|[A-Za-z][A-Za-z0-9]{1,31});");
        private static readonly Regex UriAutolinkRx = new Regex(@"\G<([A-Za-z][A-Za-z0-9+.\-]{1,31}:[^\s<>]*)>");
        private static readonly Regex EmailAutolinkRx = new Regex(@"\G<([^\s<>@]+@[^\s<>@]+\.[^\s<>@]+)>");
        private static readonly Regex BreakTagRx = new Regex(@"\G<br\s*/?>", RegexOptions.IgnoreCase);
        private static readonly Regex CommentRx = new Regex(@"\G<!--.*?-->", RegexOptions.Singleline);
        private static readonly Regex TagRx = new Regex(@"\G</?[A-Za-z][A-Za-z0-9\-]*(?:\s[^<>]*)?/?>");
        private static readonly Regex BareUrlRx = new Regex(@"\G(?:https?://|www\.)[^\s<]+");

        private sealed class Node
        {
            internal string Text;
            internal bool IsDelim;
            internal char Delim;
            internal int Count, Original;
            internal bool CanOpen, CanClose;
        }

        internal static string ToRichText(string source, MdInlineContext ctx)
        {
            var nodes = new List<Node>();
            Scan(source ?? "", ctx, nodes);
            ProcessEmphasis(nodes);
            var sb = new StringBuilder();
            foreach (Node n in nodes) sb.Append(n.IsDelim ? new string(n.Delim, n.Count) : n.Text);
            return sb.ToString();
        }

        /// <summary>Escapes literal text (a code block, a cell that is not inline source) for a rich-text label.</summary>
        internal static string Escape(string text) => (text ?? "").Replace("<", LiteralLt);

        private static void Scan(string s, MdInlineContext ctx, List<Node> nodes)
        {
            var cur = new StringBuilder();
            void Flush() { if (cur.Length > 0) { nodes.Add(new Node { Text = cur.ToString() }); cur.Clear(); } }
            void Lit(char c) { if (c == '<') cur.Append(LiteralLt); else cur.Append(c); }
            void TrimSpaces() { while (cur.Length > 0 && cur[cur.Length - 1] == ' ') cur.Length--; }

            int pos = 0, n = s.Length;
            while (pos < n)
            {
                char c = s[pos];
                switch (c)
                {
                    case '\\':
                        if (pos + 1 < n && s[pos + 1] == '\n') { TrimSpaces(); cur.Append('\n'); pos += 2; pos = SkipSpaces(s, pos); continue; }
                        if (pos + 1 < n && AsciiPunctuation.IndexOf(s[pos + 1]) >= 0) { Lit(s[pos + 1]); pos += 2; continue; }
                        break;

                    case '`':
                    {
                        int run = RunLength(s, pos, '`');
                        int close = FindBacktickRun(s, pos + run, run);
                        if (close < 0) { cur.Append('`', run); pos += run; continue; }
                        string code = s.Substring(pos + run, close - pos - run).Replace('\n', ' ');
                        if (code.Length >= 2 && code[0] == ' ' && code[code.Length - 1] == ' ' && code.Trim(' ').Length > 0)
                            code = code.Substring(1, code.Length - 2);
                        cur.Append("<color=").Append(ctx.CodeColor).Append('>').Append(Escape(code)).Append("</color>");
                        pos = close + run;
                        continue;
                    }

                    case '\n':
                    {
                        // Two trailing spaces make a hard break; any other line ending is a space.
                        bool hard = pos >= 2 && s[pos - 1] == ' ' && s[pos - 2] == ' ';
                        TrimSpaces();
                        cur.Append(hard ? '\n' : ' ');
                        pos = SkipSpaces(s, pos + 1);
                        continue;
                    }

                    case ' ':
                        // A label keeps runs of spaces; a browser would collapse them.
                        if (cur.Length == 0 || cur[cur.Length - 1] != ' ') cur.Append(' ');
                        pos++;
                        continue;

                    case '&':
                    {
                        Match m = EntityRx.Match(s, pos);
                        if (m.Success)
                        {
                            string decoded = System.Net.WebUtility.HtmlDecode(m.Value);
                            if (decoded != m.Value)
                            {
                                foreach (char d in decoded) Lit(d == ' ' ? ' ' : d);
                                pos += m.Length;
                                continue;
                            }
                        }
                        break;
                    }

                    case '<':
                    {
                        Match m = UriAutolinkRx.Match(s, pos);
                        if (m.Success) { AppendLink(cur, ctx, m.Groups[1].Value, Escape(m.Groups[1].Value)); pos += m.Length; continue; }
                        m = EmailAutolinkRx.Match(s, pos);
                        if (m.Success) { AppendLink(cur, ctx, "mailto:" + m.Groups[1].Value, Escape(m.Groups[1].Value)); pos += m.Length; continue; }
                        m = BreakTagRx.Match(s, pos);
                        if (m.Success) { TrimSpaces(); cur.Append('\n'); pos += m.Length; continue; }
                        m = CommentRx.Match(s, pos);
                        if (!m.Success) m = TagRx.Match(s, pos);
                        if (m.Success) { pos += m.Length; continue; }
                        break;
                    }

                    case '!':
                        if (pos + 1 < n && s[pos + 1] == '[' && TryLink(s, pos + 1, ctx, out int imageEnd, out string alt, out string src))
                        {
                            string label = alt.Trim().Length > 0 ? "image: " + alt.Trim() : "image";
                            AppendLink(cur, ctx, src, "[" + Escape(label) + "]");
                            pos = imageEnd;
                            continue;
                        }
                        break;

                    case '[':
                        if (TryLink(s, pos, ctx, out int linkEnd, out string text, out string url))
                        {
                            AppendLink(cur, ctx, url, ToRichText(text, ctx));
                            pos = linkEnd;
                            continue;
                        }
                        break;

                    case '*':
                    case '_':
                    case '~':
                    {
                        int run = RunLength(s, pos, c);
                        if (c == '~' && run > 2) { cur.Append('~', run); pos += run; continue; }
                        char before = pos > 0 ? s[pos - 1] : ' ';
                        char after = pos + run < n ? s[pos + run] : ' ';
                        bool left = !char.IsWhiteSpace(after) && (!IsPunctuation(after) || char.IsWhiteSpace(before) || IsPunctuation(before));
                        bool right = !char.IsWhiteSpace(before) && (!IsPunctuation(before) || char.IsWhiteSpace(after) || IsPunctuation(after));
                        Flush();
                        nodes.Add(new Node
                        {
                            IsDelim = true, Delim = c, Count = run, Original = run,
                            // An underscore inside a word is not emphasis: snake_case stays snake_case.
                            CanOpen = c == '_' ? left && (!right || IsPunctuation(before)) : left,
                            CanClose = c == '_' ? right && (!left || IsPunctuation(after)) : right,
                        });
                        pos += run;
                        continue;
                    }

                    case 'h':
                    case 'w':
                        if (pos == 0 || char.IsWhiteSpace(s[pos - 1]) || "*_~(".IndexOf(s[pos - 1]) >= 0)
                        {
                            Match m = BareUrlRx.Match(s, pos);
                            if (m.Success)
                            {
                                string bare = TrimBareUrl(m.Value);
                                bool www = bare.StartsWith("www.", StringComparison.Ordinal);
                                if (bare.Length > (www ? 4 : bare.IndexOf("//", StringComparison.Ordinal) + 2) && bare.IndexOf('.') > 0)
                                {
                                    AppendLink(cur, ctx, www ? "http://" + bare : bare, Escape(bare));
                                    pos += bare.Length;
                                    continue;
                                }
                            }
                        }
                        break;
                }

                Lit(c);
                pos++;
            }
            Flush();
        }

        private static void AppendLink(StringBuilder cur, MdInlineContext ctx, string url, string richText)
        {
            int id = ctx.Links.Count;
            ctx.Links.Add(url);
            cur.Append("<link=\"").Append(id).Append("\"><color=").Append(ctx.LinkColor).Append("><u>")
               .Append(richText).Append("</u></color></link>");
        }

        // The spec's process-emphasis pass: each closer looks back for the nearest opener of
        // its kind, pairs with it, and anything unpaired stays as the literal characters.
        private static void ProcessEmphasis(List<Node> nodes)
        {
            for (int c = 0; c < nodes.Count; c++)
            {
                Node closer = nodes[c];
                if (!closer.IsDelim || !closer.CanClose || closer.Count == 0) continue;

                int o = c - 1;
                for (; o >= 0; o--)
                {
                    Node candidate = nodes[o];
                    if (!candidate.IsDelim || candidate.Delim != closer.Delim || !candidate.CanOpen || candidate.Count == 0) continue;
                    if (closer.Delim == '~')
                    {
                        if (candidate.Count != closer.Count) continue;
                    }
                    else if ((candidate.CanClose || closer.CanOpen) && (candidate.Original + closer.Original) % 3 == 0
                             && !(candidate.Original % 3 == 0 && closer.Original % 3 == 0))
                    {
                        continue;
                    }
                    break;
                }
                if (o < 0) continue;

                Node opener = nodes[o];
                int use = closer.Delim == '~' ? closer.Count : (opener.Count >= 2 && closer.Count >= 2 ? 2 : 1);
                string tag = closer.Delim == '~' ? "s" : use == 2 ? "b" : "i";
                opener.Count -= use;
                closer.Count -= use;

                for (int k = o + 1; k < c; k++)
                {
                    if (!nodes[k].IsDelim) continue;
                    nodes[k].Text = new string(nodes[k].Delim, nodes[k].Count);
                    nodes[k].IsDelim = false;
                }
                // Innermost first: a later pairing of the same runs wraps outside these tags.
                nodes.Insert(o + 1, new Node { Text = "<" + tag + ">" });
                nodes.Insert(c + 1, new Node { Text = "</" + tag + ">" });
                c += 2;                          // the closer's new index
                if (closer.Count > 0) c--;       // it has characters left: try it again
            }
        }

        /// <summary>
        /// Parses a link starting at the <c>[</c> at <paramref name="open"/>: inline
        /// <c>[text](dest "title")</c>, full <c>[text][label]</c>, collapsed <c>[label][]</c>
        /// or shortcut <c>[label]</c>.
        /// </summary>
        private static bool TryLink(string s, int open, MdInlineContext ctx, out int end, out string text, out string url)
        {
            end = 0; text = null; url = null;
            int close = FindClosingBracket(s, open);
            if (close < 0) return false;
            text = s.Substring(open + 1, close - open - 1);
            if (text.StartsWith("^", StringComparison.Ordinal)) return false;       // a footnote, not a link

            int p = close + 1;
            if (p < s.Length && s[p] == '(' && TryInlineDestination(s, p, out end, out url)) return true;

            if (p < s.Length && s[p] == '[')
            {
                int labelClose = s.IndexOf(']', p + 1);
                if (labelClose > 0)
                {
                    string label = s.Substring(p + 1, labelClose - p - 1);
                    if (ctx.Refs.TryGetValue(MarkdownParser.NormalizeLabel(label.Length > 0 ? label : text), out url))
                    {
                        end = labelClose + 1;
                        return true;
                    }
                    return false;
                }
            }

            if (ctx.Refs.TryGetValue(MarkdownParser.NormalizeLabel(text), out url)) { end = close + 1; return true; }
            return false;
        }

        private static bool TryInlineDestination(string s, int openParen, out int end, out string url)
        {
            end = 0; url = null;
            int p = SkipWhitespace(s, openParen + 1);
            var dest = new StringBuilder();
            if (p < s.Length && s[p] == '<')
            {
                int gt = s.IndexOf('>', p + 1);
                if (gt < 0 || s.IndexOf('\n', p, gt - p) >= 0) return false;
                dest.Append(s, p + 1, gt - p - 1);
                p = gt + 1;
            }
            else
            {
                int depth = 0;
                for (; p < s.Length; p++)
                {
                    char c = s[p];
                    if (c == '\\' && p + 1 < s.Length && AsciiPunctuation.IndexOf(s[p + 1]) >= 0) { dest.Append(s[p + 1]); p++; continue; }
                    if (char.IsWhiteSpace(c)) break;
                    if (c == '(') depth++;
                    else if (c == ')') { if (depth == 0) break; depth--; }
                    dest.Append(c);
                }
            }

            p = SkipWhitespace(s, p);
            if (p < s.Length && (s[p] == '"' || s[p] == '\'' || s[p] == '('))
            {
                char closer = s[p] == '(' ? ')' : s[p];
                int titleEnd = p + 1;
                while (titleEnd < s.Length && s[titleEnd] != closer) titleEnd += s[titleEnd] == '\\' ? 2 : 1;
                if (titleEnd >= s.Length) return false;
                p = SkipWhitespace(s, titleEnd + 1);
            }
            if (p >= s.Length || s[p] != ')') return false;
            end = p + 1;
            url = dest.ToString();
            return true;
        }

        // Brackets nest in link text; escapes and code spans hide them.
        private static int FindClosingBracket(string s, int open)
        {
            int depth = 0;
            for (int p = open; p < s.Length; p++)
            {
                char c = s[p];
                if (c == '\\') { p++; continue; }
                if (c == '`')
                {
                    int run = RunLength(s, p, '`');
                    int close = FindBacktickRun(s, p + run, run);
                    p = close < 0 ? p + run - 1 : close + run - 1;
                    continue;
                }
                if (c == '[') depth++;
                else if (c == ']' && --depth == 0) return p;
            }
            return -1;
        }

        // A code span closes on a backtick run of exactly the opener's length.
        private static int FindBacktickRun(string s, int from, int length)
        {
            for (int p = from; p < s.Length; p++)
            {
                if (s[p] != '`') continue;
                int run = RunLength(s, p, '`');
                if (run == length) return p;
                p += run - 1;
            }
            return -1;
        }

        // Extended autolinks leave trailing punctuation, and an unmatched closing paren, outside.
        private static string TrimBareUrl(string url)
        {
            while (url.Length > 0)
            {
                char last = url[url.Length - 1];
                if ("?!.,:*_~".IndexOf(last) >= 0) { url = url.Substring(0, url.Length - 1); continue; }
                if (last == ')' && Count(url, ')') > Count(url, '(')) { url = url.Substring(0, url.Length - 1); continue; }
                break;
            }
            return url;
        }

        private static int Count(string s, char c) { int n = 0; foreach (char x in s) if (x == c) n++; return n; }
        private static int RunLength(string s, int pos, char c) { int p = pos; while (p < s.Length && s[p] == c) p++; return p - pos; }
        private static int SkipSpaces(string s, int pos) { while (pos < s.Length && s[pos] == ' ') pos++; return pos; }
        private static int SkipWhitespace(string s, int pos) { while (pos < s.Length && char.IsWhiteSpace(s[pos])) pos++; return pos; }
        private static bool IsPunctuation(char c) => char.IsPunctuation(c) || char.IsSymbol(c);
    }
}
