using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core;

namespace SpecViewer.App.Views;

/// <summary>調査結果の全体像（件数・確度の内訳・文書の一覧）を示す最初の画面。</summary>
internal sealed class HomeView : UserControl
{
    private readonly SpecLibrary _library;
    private readonly DocumentPanel _body = new() { Dock = DockStyle.Fill };

    /// <summary>文書を開くよう要求された。</summary>
    internal event Action<string>? DocumentRequested;

    /// <summary>確度で絞ったパラメータを開くよう要求された（シートコード, 確度）。</summary>
    internal event Action<string, string>? ConfidenceRequested;

    public HomeView(SpecLibrary library)
    {
        _library = library;
        Dock = DockStyle.Fill;
        BackColor = Theme.Surface;
        Controls.Add(_body);
        Build();
    }

    private void Build()
    {
        _body.SetBlocks([], "Windows 11 Enterprise ／ Windows レジストリ 調査結果ビューアー",
            $"データ: {_library.DataDirectory}");

        _body.AddControl(MakeKpiStrip());
        _body.AddControl(MakeHeading("収録している文書"));
        _body.AddControl(MakeDocumentList());
        _body.AddControl(MakeHeading("確度の内訳（クリックでその確度だけを一覧表示）"));
        foreach (var sheet in _library.Sheets) _body.AddControl(MakeConfidenceStrip(sheet));

        var facts = KeyFacts();
        if (facts.Count > 0)
        {
            _body.AddControl(MakeHeading("特に注意すべき確定事実（表紙より）"));
            _body.AddBlocks(facts);
        }

        _body.AddControl(MakeNote());
        _body.Relayout();
    }

    /// <summary>表紙にある「特に注意すべき確定事実」の見出しと表だけを抜き出す。</summary>
    private IReadOnlyList<Block> KeyFacts()
    {
        var picked = new List<Block>();
        var blocks = _library.Overview;
        for (var i = 0; i < blocks.Count; i++)
        {
            if (blocks[i] is not HeadingBlock h || !h.Text.Contains("確定事実", StringComparison.Ordinal)) continue;
            picked.Add(h);
            for (var j = i + 1; j < blocks.Count; j++)
            {
                if (blocks[j] is TableBlock t) { picked.Add(t); break; }
                if (blocks[j] is HeadingBlock) break;
            }
        }
        return picked;
    }

    // ---------- 部品 ----------

    private static Control MakeHeading(string text) => new Label
    {
        Text = text,
        Font = Theme.Section,
        ForeColor = Theme.Accent,
        AutoSize = false,
        Height = 30,
        TextAlign = ContentAlignment.BottomLeft,
        Tag = "h3",
    };

    private Control MakeKpiStrip()
    {
        var host = new Panel { Height = 92, BackColor = Theme.Surface };
        var items = new (string Label, string Value, string Unit)[]
        {
            ("技術仕様書", _library.TotalChapters.ToString(), "章"),
            ("パラメータ", _library.TotalParameters.ToString(), "行"),
            ("出典", _library.TotalSources.ToString(), "件"),
            ("文書", _library.Documents.Count + _library.Sheets.Count + " ", "部"),
        };

        var cards = new List<Panel>();
        for (var i = 0; i < items.Length; i++)
        {
            var card = new Panel { BackColor = Theme.SurfaceAlt, Height = 84 };
            card.Paint += (s, e) =>
            {
                using var pen = new Pen(Theme.Line);
                e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
                using var bar = new SolidBrush(Theme.Accent);
                e.Graphics.FillRectangle(bar, 0, 0, 4, card.Height);
            };
            var caption = new Label
            {
                Text = items[i].Label,
                Font = Theme.SmallBold,
                ForeColor = Theme.InkSub,
                AutoSize = false,
                Bounds = new Rectangle(14, 10, 160, 18),
            };
            var value = new Label
            {
                Text = items[i].Value,
                Font = Theme.Kpi,
                ForeColor = Theme.Accent,
                AutoSize = false,
                Bounds = new Rectangle(12, 30, 110, 40),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            var unit = new Label
            {
                Text = items[i].Unit,
                Font = Theme.Body,
                ForeColor = Theme.InkSub,
                AutoSize = false,
                Bounds = new Rectangle(124, 46, 60, 22),
            };
            card.Controls.AddRange([caption, value, unit]);
            cards.Add(card);
            host.Controls.Add(card);
        }

        host.Resize += (_, _) =>
        {
            var gap = 12;
            var w = Math.Max(120, (host.Width - gap * (cards.Count - 1)) / cards.Count);
            for (var i = 0; i < cards.Count; i++) cards[i].SetBounds(i * (w + gap), 4, w, 84);
        };
        return host;
    }

    private Control MakeDocumentList()
    {
        var grid = TableGridFactory.NewGrid();
        grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        grid.MultiSelect = false;

        void AddCol(string header, float weight, bool mono = false)
        {
            var col = new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                FillWeight = weight,
                SortMode = DataGridViewColumnSortMode.NotSortable,
            };
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            if (mono) col.DefaultCellStyle.Font = Theme.Mono;
            grid.Columns.Add(col);
        }
        AddCol("文書番号", 16, mono: true);
        AddCol("文書名", 40);
        AddCol("区分", 12);
        AddCol("規模", 16);
        AddCol("対象", 10);

        foreach (var d in _library.Documents)
        {
            var scale = d.Kind == DocKind.SourceList
                ? $"出典 {d.Sources.Count} 件"
                : $"{d.Chapters.Count} 章 / 表 {d.Chapters.Sum(c => c.Tables.Count)} 点";
            var index = grid.Rows.Add(d.Code, d.Title, KindLabel(d.Kind), scale, d.Part);
            grid.Rows[index].Tag = d.Code;
        }
        foreach (var s in _library.Sheets)
        {
            var index = grid.Rows.Add(s.Code, s.Title, "パラメータシート",
                $"{s.Rows.Count} 行 / {s.Groups.Count} 区分", s.Part);
            grid.Rows[index].Tag = s.Code;
        }

        grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            if (grid.Rows[e.RowIndex].Tag is string code) DocumentRequested?.Invoke(code);
        };
        grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || grid.CurrentRow?.Tag is not string code) return;
            DocumentRequested?.Invoke(code);
            e.Handled = true;
        };
        return grid;
    }

    private static string KindLabel(DocKind kind) => kind switch
    {
        DocKind.TechSpec => "技術仕様書",
        DocKind.ParamSheet => "パラメータシート",
        DocKind.SourceList => "出典一覧表",
        _ => string.Empty,
    };

    private Control MakeConfidenceStrip(ParamSheet sheet)
    {
        var host = new Panel { Height = 84, BackColor = Theme.Surface };
        var caption = new Label
        {
            Text = $"{sheet.Code}　{sheet.Title}（{sheet.Rows.Count} 行）",
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            AutoSize = false,
            Bounds = new Rectangle(0, 2, 900, 18),
        };
        host.Controls.Add(caption);

        var counts = sheet.ConfidenceCounts();
        var labels = new List<string>();
        foreach (var c in Confidence.Primary) if (counts.TryGetValue(c, out var n) && n > 0) labels.Add(c);
        if (counts.TryGetValue(Confidence.Other, out var o) && o > 0) labels.Add(Confidence.Other);

        var buttons = new List<Button>();
        foreach (var label in labels)
        {
            var n = counts[label];
            var pct = sheet.Rows.Count == 0 ? 0 : n * 100.0 / sheet.Rows.Count;
            var b = new Button
            {
                Text = $"{label}　{n} 行（{pct:0.0}％）",
                Font = Theme.Small,
                ForeColor = Theme.BadgeColor(label),
                BackColor = Theme.ConfidenceBack(label),
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleCenter,
                Tag = label,
            };
            b.FlatAppearance.BorderColor = Theme.Line;
            b.FlatAppearance.MouseOverBackColor = Theme.GroupRow;
            b.Click += (_, _) => ConfidenceRequested?.Invoke(sheet.Code, label);
            buttons.Add(b);
            host.Controls.Add(b);
        }

        host.Resize += (_, _) =>
        {
            caption.Width = host.Width;
            if (buttons.Count == 0) return;
            var gap = 10;
            var w = Math.Max(110, (host.Width - gap * (buttons.Count - 1)) / buttons.Count);
            for (var i = 0; i < buttons.Count; i++) buttons[i].SetBounds(i * (w + gap), 26, w, 34);
        };
        return host;
    }

    private static Control MakeNote()
    {
        var host = new Panel { BackColor = Theme.WarnBg, Padding = new Padding(14, 10, 12, 10) };
        var box = new AutoHeightRichTextBox { BackColor = Theme.WarnBg, Dock = DockStyle.Top };
        box.Clear();
        RichText.Append(box, "確度の読み方\n", Theme.SmallBold, ColorTranslator.FromHtml("#8A6A14"));
        RichText.Append(box, "公式", Theme.SmallBold, Theme.BadgeColor(Confidence.Official));
        RichText.Append(box, "＝出典一覧表の原文で確認した記述。", Theme.Body, Theme.Ink);
        RichText.Append(box, "実機", Theme.SmallBold, Theme.BadgeColor(Confidence.Measured));
        RichText.Append(box, "＝この端末（Windows 11 Pro 26300）で実測した値。", Theme.Body, Theme.Ink);
        RichText.Append(box, "推測", Theme.SmallBold, Theme.BadgeColor(Confidence.Estimated));
        RichText.Append(box, "＝公開情報では確認できず、挙動や周辺情報から推定した内容。", Theme.Body, Theme.Ink);
        RichText.Append(box, "未確認", Theme.SmallBold, Theme.BadgeColor(Confidence.Unconfirmed));
        RichText.Append(box, "＝原文を取得できていない項目。\n", Theme.Body, Theme.Ink);
        RichText.Append(box,
            "「推測」「未確認」は設計・実装の根拠には使えません。ツールバーの「推測・未確認のみ」で該当行だけを抜き出せます。",
            Theme.Body, ColorTranslator.FromHtml("#8F2B2B"));
        host.Controls.Add(box);
        host.Tag = box;
        return host;
    }
}
