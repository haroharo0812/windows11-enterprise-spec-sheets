using System.Drawing;
using System.Windows.Forms;
using SpecViewer.Core;

namespace SpecViewer.App.Controls;

/// <summary>本文ブロック（見出し・段落・箇条書き・注記・表・コード例）を縦に並べて表示する。</summary>
internal sealed class DocumentPanel : Panel
{
    private readonly List<Control> _elements = [];
    private readonly List<(Block Block, Control Control)> _anchors = [];
    private bool _laying;
    private int _extraPasses;

    public DocumentPanel()
    {
        AutoScroll = true;
        BackColor = Theme.Surface;
        Padding = new Padding(20, 16, 24, 24);
        DoubleBuffered = true;
    }

    /// <summary>表示中のブロックを差し替える。</summary>
    internal void SetBlocks(IEnumerable<Block> blocks, string? heading = null, string? subHeading = null)
    {
        SuspendLayout();
        foreach (var c in _elements) { Controls.Remove(c); c.Dispose(); }
        _elements.Clear();
        _anchors.Clear();
        AutoScrollPosition = new Point(0, 0);

        if (heading is not null) Add(MakeTitle(heading, subHeading));
        foreach (var b in blocks) AddBlock(b);

        ResumeLayout();
        _extraPasses = 2;
        LayoutElements();
    }

    /// <summary>任意のコントロールを末尾に足す（ホーム画面などで使う）。</summary>
    internal void AddControl(Control c) => Add(c);

    /// <summary>ブロックを末尾に足す（消さずに継ぎ足す）。</summary>
    internal void AddBlocks(IEnumerable<Block> blocks)
    {
        foreach (var b in blocks) AddBlock(b);
    }

    /// <summary>並べ直す。</summary>
    internal void Relayout() => LayoutElements();

    /// <summary>先頭までスクロールする。</summary>
    internal void ScrollToTop() => AutoScrollPosition = new Point(0, 0);

    /// <summary>指定した見出しの位置までスクロールする。</summary>
    internal bool ScrollToHeading(Block block)
    {
        foreach (var (b, c) in _anchors)
        {
            if (!ReferenceEquals(b, block)) continue;
            ScrollControlIntoView(c);
            // AutoScrollPosition の取得値は負、代入値は正で扱う
            var virtualTop = c.Top - AutoScrollPosition.Y;
            AutoScrollPosition = new Point(0, Math.Max(0, virtualTop - 8));
            return true;
        }
        return false;
    }

    private void Add(Control c)
    {
        _elements.Add(c);
        Controls.Add(c);
    }

    private void AddBlock(Block b)
    {
        switch (b)
        {
            case HeadingBlock h:
                var label = MakeHeading(h);
                Add(label);
                _anchors.Add((h, label));
                break;
            case ParagraphBlock p:
                Add(MakeParagraph(p.Runs));
                break;
            case ListBlock l:
                Add(MakeList(l));
                break;
            case CalloutBlock c:
                Add(MakeCallout(c));
                break;
            case PreBlock pre:
                Add(MakePre(pre.Text));
                break;
            case TableBlock t:
                Add(MakeTable(t));
                break;
            case FooterBlock f:
                Add(MakeFooter(f.Runs));
                break;
            case TocBlock:
                break;
        }
    }

    // ---------- 要素の生成 ----------

    private static Control MakeTitle(string text, string? sub)
    {
        var panel = new Panel { BackColor = Theme.Surface, Tag = "title" };
        var title = new Label
        {
            Text = text,
            Font = Theme.Chapter,
            ForeColor = Theme.Accent,
            AutoSize = false,
            TextAlign = ContentAlignment.MiddleLeft,
            Dock = DockStyle.Top,
            Height = 34,
        };
        panel.Controls.Add(title);
        if (!string.IsNullOrEmpty(sub))
        {
            var s = new Label
            {
                Text = sub,
                Font = Theme.Small,
                ForeColor = Theme.InkSub,
                AutoSize = false,
                Dock = DockStyle.Top,
                Height = 20,
            };
            panel.Controls.Add(s);
            s.BringToFront();
            title.SendToBack();
            panel.Height = 58;
        }
        else
        {
            panel.Height = 40;
        }
        panel.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Accent, 2);
            e.Graphics.DrawLine(pen, 0, panel.Height - 2, panel.Width, panel.Height - 2);
        };
        return panel;
    }

    private static Control MakeHeading(HeadingBlock h)
    {
        var label = new Label
        {
            Text = h.Number.Length > 0 && h.Level == 2 ? $"第{h.Number}章　{h.Text}" : h.Text,
            Font = h.Level switch { 2 => Theme.Chapter, 3 => Theme.Section, _ => Theme.SubSection },
            ForeColor = h.Level switch { 2 => Theme.Accent, 3 => Theme.Ink, _ => Theme.Accent2 },
            AutoSize = false,
            TextAlign = ContentAlignment.BottomLeft,
            Height = h.Level switch { 2 => 38, 3 => 30, _ => 26 },
            Tag = "h" + h.Level,
        };
        return label;
    }

    private static Control MakeParagraph(IReadOnlyList<Run> runs)
    {
        var box = new AutoHeightRichTextBox();
        RichText.SetRuns(box, runs);
        return box;
    }

    private static Control MakeList(ListBlock l)
    {
        var box = new AutoHeightRichTextBox { Margin = new Padding(12, 0, 0, 0) };
        box.Clear();
        for (var i = 0; i < l.Items.Count; i++)
        {
            RichText.AppendBullet(box, l.Ordered ? $"({i + 1})" : "・", l.Items[i], i == 0);
        }
        return box;
    }

    private static Control MakeCallout(CalloutBlock c)
    {
        var warn = c.Kind == "warn";
        var host = new Panel
        {
            BackColor = warn ? Theme.WarnBg : Theme.NoteBg,
            Padding = new Padding(14, 10, 12, 10),
            Tag = "callout",
        };
        var box = new AutoHeightRichTextBox { BackColor = host.BackColor, Dock = DockStyle.Top };
        box.Clear();
        RichText.Append(box, warn ? "注意\n" : "補足\n", Theme.SmallBold, warn ? ColorTranslator.FromHtml("#8A6A14") : Theme.Accent2);

        var first = true;
        foreach (var inner in c.Blocks)
        {
            if (!first) RichText.Append(box, "\n", Theme.Body, Theme.Ink);
            first = false;
            switch (inner)
            {
                case ParagraphBlock p:
                    RichText.AppendRuns(box, p.Runs);
                    break;
                case ListBlock l:
                    for (var i = 0; i < l.Items.Count; i++)
                        RichText.AppendBullet(box, l.Ordered ? $"({i + 1})" : "・", l.Items[i], i == 0);
                    break;
            }
        }
        host.Controls.Add(box);
        host.Tag = box;
        return host;
    }

    private static Control MakePre(string text)
    {
        var host = new Panel
        {
            BackColor = Theme.SurfaceAlt,
            Padding = new Padding(14, 10, 12, 10),
        };
        var box = new AutoHeightRichTextBox
        {
            BackColor = Theme.SurfaceAlt,
            Font = Theme.Mono,
            WordWrap = false,
            Dock = DockStyle.Top,
        };
        box.Text = text.Replace("\r\n", "\n").TrimEnd();
        box.SelectAll();
        box.SelectionFont = Theme.Mono;
        box.SelectionColor = Theme.Ink;
        box.Select(0, 0);
        host.Controls.Add(box);
        host.Tag = box;
        host.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawRectangle(pen, 0, 0, host.Width - 1, host.Height - 1);
        };
        return host;
    }

    private static Control MakeFooter(IReadOnlyList<Run> runs)
    {
        var box = new AutoHeightRichTextBox { BackColor = Theme.SurfaceAlt, Tag = "footer" };
        RichText.SetRuns(box, runs, Theme.InkSub, Theme.Small);
        return box;
    }

    private static Control MakeTable(TableBlock t) => TableGridFactory.Create(t);

    // ---------- レイアウト ----------

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        _extraPasses = Math.Max(_extraPasses, 1);
        LayoutElements();
    }

    private void LayoutElements()
    {
        if (_laying || _elements.Count == 0) return;
        _laying = true;
        try
        {
            SuspendLayout();
            var width = Math.Max(320, ClientSize.Width - Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            var offset = AutoScrollPosition.Y;   // 取得値は負（スクロール量）
            var y = Padding.Top;

            foreach (var c in _elements)
            {
                var indent = c.Margin.Left;
                c.Left = Padding.Left + indent;
                c.Width = width - indent;

                switch (c)
                {
                    case AutoHeightRichTextBox rtb:
                        rtb.Height = Math.Max(20, rtb.ContentHeight);
                        break;
                    case Panel p when p.Tag is AutoHeightRichTextBox inner:
                        inner.Width = p.Width - p.Padding.Horizontal;
                        p.Height = inner.ContentHeight + p.Padding.Vertical;
                        break;
                    case DataGridView grid:
                        // 幅が確定した後でないと行の折り返しが決まらないので、2 度測って大きい方を採る
                        grid.Height = TableGridFactory.MeasureHeight(grid);
                        var again = TableGridFactory.MeasureHeight(grid);
                        if (again > grid.Height) grid.Height = again;
                        break;
                }

                c.Top = y + offset;
                y += c.Height + SpacingAfter(c);
            }

            AutoScrollMinSize = new Size(0, y + Padding.Bottom);
        }
        finally
        {
            ResumeLayout();
            _laying = false;

            // 折り返しが確定するのは 1 度描画した後なので、数回だけ測り直す
            if (_extraPasses > 0 && IsHandleCreated)
            {
                _extraPasses--;
                BeginInvoke(new Action(LayoutElements));
            }
        }
    }

    private static int SpacingAfter(Control c) => c.Tag switch
    {
        "h2" => 8,
        "h3" => 4,
        "h4" => 4,
        "title" => 14,
        "footer" => 4,
        _ => c is DataGridView ? 16 : 10,
    };
}
