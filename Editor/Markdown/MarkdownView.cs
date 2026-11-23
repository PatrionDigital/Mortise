using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace PatrionDigital.Mortise.Editor
{
    /// <summary>
    /// A parsed Markdown document as UI Toolkit elements in a scroll view. This is the one
    /// part of Mortise that is not IMGUI: a wrapped paragraph with clickable links inside it
    /// is a label and an event here, and a hit-testing problem there.
    /// <para>
    /// Every element carries a class (<c>md-h1</c> … <c>md-h6</c>, <c>md-p</c>, <c>md-code</c>,
    /// <c>md-quote</c>, <c>md-list</c>, <c>md-item</c>, <c>md-task</c>, <c>md-table</c>,
    /// <c>md-row</c>, <c>md-cell</c>, <c>md-rule</c>, <c>md-html</c>) so tests can find what
    /// was built. Styling is inline; the classes are names, not a stylesheet.
    /// </para>
    /// </summary>
    internal sealed class MarkdownView
    {
        private static readonly int[] HeadingSizes = { 24, 20, 16, 14, 13, 12 };
        private const int BodySize = 13;

        internal readonly ScrollView Root = new ScrollView(ScrollViewMode.Vertical);
        private readonly VisualElement _page = new VisualElement { name = "md-page" };
        private MdInlineContext _ctx = new MdInlineContext();

        /// <summary>Called with a link's target when it is clicked.</summary>
        internal Action<string> LinkClicked;

        internal VisualElement Page => _page;
        internal IReadOnlyList<string> Links => _ctx.Links;

        private static bool Dark => EditorGUIUtility.isProSkin;
        private static Color Background => Dark ? new Color32(56, 56, 56, 255) : new Color32(200, 200, 200, 255);
        private static Color Border => Dark ? new Color(1f, 1f, 1f, 0.16f) : new Color(0f, 0f, 0f, 0.22f);
        private static Color Shade => Dark ? new Color(0f, 0f, 0f, 0.24f) : new Color(0f, 0f, 0f, 0.07f);
        private static Color Dim => Dark ? new Color32(160, 160, 160, 255) : new Color32(80, 80, 80, 255);
        private static string LinkHex => Dark ? "#6CB6FF" : "#0B57D0";
        private static string CodeHex => Dark ? "#E6B673" : "#8A3B00";

        internal MarkdownView(float top)
        {
            Root.name = "md-root";
            Root.style.position = Position.Absolute;
            Root.style.top = top;
            Root.style.left = 0;
            Root.style.right = 0;
            Root.style.bottom = 0;
            // Opaque: the Neovim grid's last frame is underneath.
            Root.style.backgroundColor = Background;
            _page.style.paddingLeft = 20;
            _page.style.paddingRight = 20;
            _page.style.paddingTop = 12;
            _page.style.paddingBottom = 24;
            _page.style.maxWidth = 920;
            _page.style.fontSize = BodySize;
            Root.Add(_page);
        }

        internal void Show(string markdown)
        {
            MarkdownDocument doc = MarkdownParser.Parse(markdown);
            _ctx = new MdInlineContext { Refs = doc.Refs, LinkColor = LinkHex, CodeColor = CodeHex };
            Root.style.backgroundColor = Background;
            _page.Clear();
            AddBlocks(_page, doc.Blocks, false);
        }

        internal void ScrollToTop() => Root.scrollOffset = Vector2.zero;

        /// <summary>What a click on the link with this rich-text id does.</summary>
        internal void ActivateLink(string linkId)
        {
            if (int.TryParse(linkId, out int i) && i >= 0 && i < _ctx.Links.Count) LinkClicked?.Invoke(_ctx.Links[i]);
        }

        private void AddBlocks(VisualElement parent, List<MdBlock> blocks, bool tight)
        {
            for (int i = 0; i < blocks.Count; i++)
            {
                VisualElement e = Build(blocks[i], tight);
                // Spacing sits between blocks, so a container's first child starts flush;
                // a block that set its own top margin (a heading, a rule) keeps it otherwise.
                if (i == 0) e.style.marginTop = 0;
                else if (!e.ClassListContains("md-heading") && !e.ClassListContains("md-rule")) e.style.marginTop = tight ? 2 : 10;
                parent.Add(e);
            }
        }

        private VisualElement Build(MdBlock block, bool tight)
        {
            switch (block.Kind)
            {
                case MdKind.Heading: return Heading(block);
                case MdKind.Paragraph: return Text(MarkdownInline.ToRichText(block.Text, _ctx), "md-p");
                case MdKind.Code: return Code(block);
                case MdKind.Quote: return Quote(block);
                case MdKind.List: return List(block);
                case MdKind.Table: return Table(block);
                case MdKind.Html:
                {
                    Label html = Text(MarkdownInline.Escape(block.Text), "md-html");
                    html.style.color = Dim;
                    return html;
                }
                default:
                {
                    var rule = new VisualElement();
                    rule.AddToClassList("md-rule");
                    rule.style.height = 1;
                    rule.style.backgroundColor = Border;
                    rule.style.marginTop = 14;
                    rule.style.marginBottom = 4;
                    return rule;
                }
            }
        }

        private Label Text(string richText, string className)
        {
            var label = new Label(richText) { enableRichText = true };
            label.AddToClassList(className);
            // PreWrap, not Normal: the inline renderer has already collapsed what Markdown
            // collapses, and what is left (a hard break's newline) has to survive.
            label.style.whiteSpace = WhiteSpace.PreWrap;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.paddingTop = 0;
            label.style.paddingBottom = 0;
            label.RegisterCallback<PointerUpLinkTagEvent>(e => ActivateLink(e.linkID));
            return label;
        }

        private VisualElement Heading(MdBlock block)
        {
            int level = Mathf.Clamp(block.Level, 1, 6);
            Label h = Text(MarkdownInline.ToRichText(block.Text, _ctx), "md-h" + level);
            h.AddToClassList("md-heading");
            h.style.fontSize = HeadingSizes[level - 1];
            h.style.unityFontStyleAndWeight = FontStyle.Bold;
            h.style.marginTop = level <= 2 ? 20 : 16;
            if (level <= 2)
            {
                h.style.paddingBottom = 4;
                h.style.borderBottomWidth = 1;
                h.style.borderBottomColor = Border;
            }
            if (level == 6) h.style.color = Dim;
            return h;
        }

        private VisualElement Code(MdBlock block)
        {
            var box = new VisualElement();
            box.AddToClassList("md-code");
            if (!string.IsNullOrEmpty(block.Info)) box.AddToClassList("md-code-" + block.Info);
            box.style.backgroundColor = Shade;
            box.style.borderTopLeftRadius = 4;
            box.style.borderTopRightRadius = 4;
            box.style.borderBottomLeftRadius = 4;
            box.style.borderBottomRightRadius = 4;
            box.style.paddingLeft = 10;
            box.style.paddingRight = 10;
            box.style.paddingTop = 8;
            box.style.paddingBottom = 8;

            // Literal text: no rich text, so nothing in the code can be read as a tag.
            var label = new Label(block.Text) { enableRichText = false };
            label.AddToClassList("md-code-text");
            label.style.whiteSpace = WhiteSpace.PreWrap;
            label.style.marginLeft = 0;
            label.style.marginRight = 0;
            label.style.marginTop = 0;
            label.style.marginBottom = 0;
            label.style.paddingLeft = 0;
            label.style.paddingRight = 0;
            label.style.fontSize = 12;
            Font mono = MonospaceFont.Face(12);
            if (mono != null) label.style.unityFontDefinition = FontDefinition.FromFont(mono);
            box.Add(label);
            return box;
        }

        private VisualElement Quote(MdBlock block)
        {
            var quote = new VisualElement();
            quote.AddToClassList("md-quote");
            quote.style.borderLeftWidth = 3;
            quote.style.borderLeftColor = Border;
            quote.style.paddingLeft = 12;
            quote.style.color = Dim;
            AddBlocks(quote, block.Children, false);
            return quote;
        }

        private VisualElement List(MdBlock block)
        {
            var list = new VisualElement();
            list.AddToClassList("md-list");
            list.AddToClassList(block.Ordered ? "md-ol" : "md-ul");
            for (int i = 0; i < block.Items.Count; i++)
            {
                MdListItem item = block.Items[i];
                var row = new VisualElement();
                row.AddToClassList("md-item");
                row.style.flexDirection = FlexDirection.Row;
                if (i > 0) row.style.marginTop = block.Tight ? 3 : 10;

                if (item.Checked.HasValue) row.Add(TaskBox(item.Checked.Value));
                else
                {
                    Label marker = Text(block.Ordered ? (block.Start + i) + "." : "•", "md-marker");
                    marker.style.width = block.Ordered ? 28 : 18;
                    marker.style.flexShrink = 0;
                    marker.style.unityTextAlign = block.Ordered ? TextAnchor.UpperRight : TextAnchor.UpperCenter;
                    marker.style.paddingRight = block.Ordered ? 6 : 0;
                    marker.style.color = Dim;
                    row.Add(marker);
                }

                var body = new VisualElement();
                body.AddToClassList("md-item-body");
                body.style.flexGrow = 1;
                body.style.flexShrink = 1;
                body.style.flexBasis = 0;
                AddBlocks(body, item.Blocks, block.Tight);
                row.Add(body);
                list.Add(row);
            }
            return list;
        }

        private static VisualElement TaskBox(bool done)
        {
            var box = new VisualElement();
            box.AddToClassList("md-task");
            box.AddToClassList(done ? "md-task-done" : "md-task-open");
            box.style.width = 11;
            box.style.height = 11;
            box.style.flexShrink = 0;
            box.style.marginTop = 2;
            box.style.marginLeft = 3;
            box.style.marginRight = 6;
            box.style.borderLeftWidth = 1;
            box.style.borderRightWidth = 1;
            box.style.borderTopWidth = 1;
            box.style.borderBottomWidth = 1;
            Color edge = done ? (Color)new Color32(76, 154, 255, 255) : Dim;
            box.style.borderLeftColor = edge;
            box.style.borderRightColor = edge;
            box.style.borderTopColor = edge;
            box.style.borderBottomColor = edge;
            box.style.borderTopLeftRadius = 2;
            box.style.borderTopRightRadius = 2;
            box.style.borderBottomLeftRadius = 2;
            box.style.borderBottomRightRadius = 2;
            if (done) box.style.backgroundColor = edge;
            return box;
        }

        private VisualElement Table(MdBlock block)
        {
            int columns = block.Rows[0].Length;
            // Column widths follow the longest cell, clamped so one long cell cannot starve the rest.
            var weights = new float[columns];
            float total = 0;
            for (int c = 0; c < columns; c++)
            {
                int longest = 0;
                foreach (string[] row in block.Rows) longest = Mathf.Max(longest, row[c].Length);
                weights[c] = Mathf.Clamp(longest, 6, 48);
                total += weights[c];
            }

            var table = new VisualElement();
            table.AddToClassList("md-table");
            table.style.borderLeftWidth = 1;
            table.style.borderTopWidth = 1;
            table.style.borderLeftColor = Border;
            table.style.borderTopColor = Border;

            for (int r = 0; r < block.Rows.Count; r++)
            {
                var row = new VisualElement();
                row.AddToClassList("md-row");
                if (r == 0) row.AddToClassList("md-header-row");
                row.style.flexDirection = FlexDirection.Row;
                if (r == 0) row.style.backgroundColor = Shade;
                for (int c = 0; c < columns; c++)
                {
                    Label cell = Text(MarkdownInline.ToRichText(block.Rows[r][c], _ctx), "md-cell");
                    cell.style.width = Length.Percent(100f * weights[c] / total);
                    cell.style.flexShrink = 0;
                    cell.style.paddingLeft = 8;
                    cell.style.paddingRight = 8;
                    cell.style.paddingTop = 4;
                    cell.style.paddingBottom = 4;
                    cell.style.borderRightWidth = 1;
                    cell.style.borderBottomWidth = 1;
                    cell.style.borderRightColor = Border;
                    cell.style.borderBottomColor = Border;
                    if (r == 0) cell.style.unityFontStyleAndWeight = FontStyle.Bold;
                    MdAlign align = c < block.Aligns.Length ? block.Aligns[c] : MdAlign.None;
                    cell.style.unityTextAlign = align == MdAlign.Center ? TextAnchor.UpperCenter
                        : align == MdAlign.Right ? TextAnchor.UpperRight : TextAnchor.UpperLeft;
                    row.Add(cell);
                }
                table.Add(row);
            }
            return table;
        }
    }
}
