using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core;

namespace SpecViewer.App.Views;

/// <summary>パラメータシートを絞り込みながら確認する画面。</summary>
internal sealed class ParamView : UserControl
{
    private readonly ComboBox _group = new();
    private readonly ComboBox _confidence = new();
    private readonly TextBox _keyword = new();
    private readonly CheckBox _needsVerification = new();
    private readonly Button _clear = new();
    private readonly Button _export = new();
    private readonly Label _count = new();
    private readonly Label _title = new();
    private readonly Label _sourceChip = new();
    private readonly Button _sourceClear = new();
    private readonly DataGridView _grid = TableGridFactory.NewGrid();
    private readonly RichTextBox _detail = new();
    private readonly SplitContainer _split = new();

    private ParamSheet? _sheet;
    private string? _sourceId;
    private IReadOnlyList<ParamRow> _visible = [];
    private bool _loading;
    private bool _splitInitialized;

    /// <summary>出典 ID が選ばれたときに発火する。</summary>
    internal event Action<string, string>? SourceRequested;

    /// <summary>状況メッセージを出したいときに発火する。</summary>
    internal event Action<string>? StatusChanged;

    public ParamView()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Surface;
        BuildLayout();
    }

    // ---------- 画面構築 ----------

    private void BuildLayout()
    {
        _title.Text = string.Empty;
        _title.Font = Theme.Chapter;
        _title.ForeColor = Theme.Accent;
        _title.AutoSize = false;
        _title.Height = 34;
        _title.Dock = DockStyle.Top;
        _title.Padding = new Padding(16, 6, 8, 0);

        var filterBar = BuildFilterBar();

        _grid.ScrollBars = ScrollBars.Both;
        _grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.MultiSelect = true;
        _grid.Dock = DockStyle.Fill;
        _grid.SelectionChanged += (_, _) => ShowDetail();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenSourceOfSelected(); };
        _grid.KeyDown += Grid_KeyDown;
        _grid.ContextMenuStrip = BuildGridMenu();

        _detail.Dock = DockStyle.Fill;
        _detail.ReadOnly = true;
        _detail.BorderStyle = BorderStyle.None;
        _detail.BackColor = Theme.SurfaceAlt;
        _detail.Font = Theme.Body;
        _detail.ScrollBars = RichTextBoxScrollBars.Vertical;
        _detail.DetectUrls = false;

        var detailHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceAlt, Padding = new Padding(14, 10, 10, 10) };
        detailHost.Controls.Add(_detail);
        var detailHeader = new Label
        {
            Text = "選択した行の内容（Enter または ダブルクリックで出典を開く）",
            Dock = DockStyle.Top,
            Height = 22,
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            BackColor = Theme.SurfaceAlt,
            Padding = new Padding(14, 4, 0, 0),
        };

        _split.Dock = DockStyle.Fill;
        _split.Orientation = Orientation.Horizontal;
        _split.Panel1.Controls.Add(_grid);
        _split.Panel2.Controls.Add(detailHost);
        _split.Panel2.Controls.Add(detailHeader);
        _split.SizeChanged += InitializeSplitter;

        Controls.Add(_split);
        Controls.Add(filterBar);
        Controls.Add(_title);
    }

    private Control BuildFilterBar()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Theme.SurfaceAlt };
        bar.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        Label Caption(string text, int x, int y) => new()
        {
            Text = text,
            Left = x,
            Top = y,
            Width = 64,
            Height = 20,
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _group.DropDownStyle = ComboBoxStyle.DropDownList;
        _group.SetBounds(82, 10, 300, 24);
        _group.Font = Theme.Body;
        _group.SelectedIndexChanged += (_, _) => ApplyFilter();

        _confidence.DropDownStyle = ComboBoxStyle.DropDownList;
        _confidence.SetBounds(82, 42, 140, 24);
        _confidence.Font = Theme.Body;
        _confidence.SelectedIndexChanged += (_, _) => ApplyFilter();

        _keyword.SetBounds(470, 10, 300, 24);
        _keyword.Font = Theme.Body;
        _keyword.PlaceholderText = "キーワード（空白区切りで AND）";
        _keyword.TextChanged += (_, _) => ApplyFilter();

        _needsVerification.Text = "推測・未確認のみ";
        _needsVerification.SetBounds(240, 42, 150, 24);
        _needsVerification.Font = Theme.Body;
        _needsVerification.ForeColor = ColorTranslator.FromHtml("#5A3183");
        _needsVerification.CheckedChanged += (_, _) => ApplyFilter();

        _clear.Text = "条件をクリア";
        _clear.SetBounds(400, 42, 110, 26);
        _clear.Font = Theme.Small;
        _clear.Click += (_, _) => ClearFilter();

        _export.Text = "表示中を CSV 出力";
        _export.SetBounds(640, 42, 130, 26);
        _export.Font = Theme.Small;
        _export.Click += (_, _) => ExportCsv();

        _sourceChip.SetBounds(786, 12, 300, 22);
        _sourceChip.Font = Theme.SmallBold;
        _sourceChip.ForeColor = Theme.Accent;
        _sourceChip.BackColor = Theme.NoteBg;
        _sourceChip.TextAlign = ContentAlignment.MiddleLeft;
        _sourceChip.Padding = new Padding(6, 0, 0, 0);
        _sourceChip.Visible = false;

        _sourceClear.Text = "解除";
        _sourceClear.SetBounds(1090, 11, 56, 24);
        _sourceClear.Font = Theme.Small;
        _sourceClear.Visible = false;
        _sourceClear.Click += (_, _) => FilterBySource(null);

        _count.SetBounds(786, 12, 260, 56);
        _count.Font = Theme.Small;
        _count.ForeColor = Theme.InkSub;
        _count.TextAlign = ContentAlignment.TopLeft;

        bar.Controls.AddRange([
            Caption("区分", 12, 10), _group,
            Caption("確度", 12, 42), _confidence,
            Caption("検索", 404, 10), _keyword,
            _needsVerification, _clear, _export, _count, _sourceChip, _sourceClear,
        ]);
        return bar;
    }

    private ContextMenuStrip BuildGridMenu()
    {
        var menu = new ContextMenuStrip { Font = Theme.Body };
        menu.Items.Add("選択行をコピー", null, (_, _) => CopySelection());
        menu.Items.Add("この行の出典を開く", null, (_, _) => OpenSourceOfSelected());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("表示中をすべて CSV 出力", null, (_, _) => ExportCsv());
        return menu;
    }

    private void InitializeSplitter(object? sender, EventArgs e)
    {
        // SplitterDistance も Panel*MinSize も既定サイズのままでは設定できないので、
        // 最初に実サイズが決まった時点でまとめて割り当てる
        if (_splitInitialized || _split.Height < 320) return;
        _split.Panel1MinSize = 160;
        _split.Panel2MinSize = 90;
        _split.SplitterDistance = (int)(_split.Height * 0.62);
        _splitInitialized = true;
    }

    // ---------- データ ----------

    /// <summary>表示するシートを差し替える。</summary>
    internal void ShowSheet(ParamSheet sheet, string? groupCode = null)
    {
        _loading = true;
        _sheet = sheet;
        _title.Text = sheet.Title;
        if (_sourceId is not null)
        {
            _sourceId = null;
            _sourceChip.Visible = false;
            _sourceClear.Visible = false;
            _count.Visible = true;
        }

        _group.Items.Clear();
        _group.Items.Add(new Item(null, $"すべての区分（{sheet.Rows.Count}）"));
        foreach (var g in sheet.Groups) _group.Items.Add(new Item(g.Code, g.Display));
        _group.SelectedIndex = 0;

        _confidence.Items.Clear();
        _confidence.Items.Add(new Item(null, "すべて"));
        var counts = sheet.ConfidenceCounts();
        foreach (var c in Confidence.Primary)
        {
            if (counts.TryGetValue(c, out var n) && n > 0) _confidence.Items.Add(new Item(c, $"{c}（{n}）"));
        }
        if (counts.TryGetValue(Confidence.Other, out var other) && other > 0)
        {
            _confidence.Items.Add(new Item(Confidence.Other, $"その他（{other}）"));
        }
        _confidence.SelectedIndex = 0;

        BuildColumns(sheet);
        _loading = false;

        if (groupCode is not null) SelectGroup(groupCode);
        else ApplyFilter();
    }

    /// <summary>区分を選択する（ツリーからの遷移で使う）。</summary>
    internal void SelectGroup(string? groupCode)
    {
        for (var i = 0; i < _group.Items.Count; i++)
        {
            if (_group.Items[i] is Item it && it.Value == groupCode)
            {
                _group.SelectedIndex = i;
                return;
            }
        }
        ApplyFilter();
    }

    /// <summary>確度で絞る（ホーム画面の内訳から呼ぶ）。</summary>
    internal void ApplyConfidence(string? confidence)
    {
        for (var i = 0; i < _confidence.Items.Count; i++)
        {
            if (_confidence.Items[i] is Item it && it.Value == confidence)
            {
                _confidence.SelectedIndex = i;
                return;
            }
        }
    }

    /// <summary>「推測・未確認のみ」の状態を外部から切り替える。</summary>
    internal void SetNeedsVerificationOnly(bool only)
    {
        if (_needsVerification.Checked == only) return;
        _needsVerification.Checked = only;
    }

    /// <summary>検索結果から飛ぶ前に絞り込みを解除する（対象行が隠れないようにする）。</summary>
    internal void ClearFilterForJump() => ClearFilter();

    /// <summary>ID を指定して該当行を選択する。</summary>
    internal bool SelectById(string id)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is ParamRow p && p.Id == id)
            {
                _grid.ClearSelection();
                row.Selected = true;
                _grid.FirstDisplayedScrollingRowIndex = row.Index;
                return true;
            }
        }
        return false;
    }

    private void BuildColumns(ParamSheet sheet)
    {
        _grid.Columns.Clear();
        var groupCol = new DataGridViewTextBoxColumn
        {
            HeaderText = "区分",
            FillWeight = 7,
            SortMode = DataGridViewColumnSortMode.Automatic,
        };
        groupCol.DefaultCellStyle.Font = Theme.Mono;
        groupCol.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
        _grid.Columns.Add(groupCol);

        foreach (var name in sheet.Columns)
        {
            var col = new DataGridViewTextBoxColumn
            {
                HeaderText = name,
                FillWeight = name switch
                {
                    "ID" => 10,
                    "確度" => 7,
                    "出典" => 8,
                    "単位" => 6,
                    "型" => 9,
                    "適用スコープ" => 10,
                    "既定値" or "既定値・本機値" => 13,
                    "設定可能範囲・上限／内容" or "意味・設定可能範囲" => 42,
                    "キー パス／対象" => 26,
                    "値の名前・要素" => 20,
                    _ => 24,
                },
                SortMode = DataGridViewColumnSortMode.Automatic,
            };
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            if (name is "ID" or "出典") col.DefaultCellStyle.Font = Theme.Mono;
            if (name is "確度")
            {
                col.DefaultCellStyle.Font = Theme.SmallBold;
                col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }
            _grid.Columns.Add(col);
        }
    }

    private void ApplyFilter()
    {
        if (_loading || _sheet is null) return;

        var filter = new ParamFilter(
            (_group.SelectedItem as Item)?.Value,
            (_confidence.SelectedItem as Item)?.Value,
            _keyword.Text,
            _needsVerification.Checked,
            _sourceId);

        _visible = filter.Apply(_sheet.Rows);

        var confIndex = ColumnIndex(_sheet, "確度");

        _loading = true;
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var r in _visible)
        {
            var values = new object[1 + _sheet.Columns.Count];
            values[0] = r.GroupCode;
            for (var i = 0; i < _sheet.Columns.Count; i++)
            {
                values[i + 1] = i < r.Values.Count ? r.Values[i] : string.Empty;
            }
            var index = _grid.Rows.Add(values);
            var row = _grid.Rows[index];
            row.Tag = r;

            if (confIndex >= 0)
            {
                var cell = row.Cells[confIndex + 1];
                cell.Style.ForeColor = Theme.BadgeColor(r.Confidence);
                cell.Style.BackColor = Theme.ConfidenceBack(r.Confidence);
            }
        }
        _grid.ResumeLayout();
        _loading = false;

        var total = _sheet.Rows.Count;
        var summary = $"表示 {_visible.Count} 件 / 全 {total} 件{Environment.NewLine}{SummaryOf(_visible)}";
        _count.Text = summary;
        if (_sourceId is not null) _sourceChip.Text = $"出典 {_sourceId}：{_visible.Count} 行";

        if (_grid.Rows.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
        }
        ShowDetail();
        StatusChanged?.Invoke($"{_sheet.Title}：{_visible.Count} / {total} 件を表示");
    }

    private static int ColumnIndex(ParamSheet sheet, string name)
    {
        for (var i = 0; i < sheet.Columns.Count; i++)
        {
            if (sheet.Columns[i] == name) return i;
        }
        return -1;
    }

    private static string SummaryOf(IReadOnlyList<ParamRow> rows)
    {
        if (rows.Count == 0) return "該当なし";
        var parts = new List<string>();
        foreach (var c in Confidence.Primary)
        {
            var n = rows.Count(r => r.Confidence == c);
            if (n > 0) parts.Add($"{c} {n}");
        }
        var others = rows.Count(r => r.Confidence == Confidence.Other);
        if (others > 0) parts.Add($"その他 {others}");
        return string.Join(" / ", parts);
    }

    /// <summary>出典 ID で絞り込む（null で解除）。</summary>
    internal void FilterBySource(string? sourceId)
    {
        _sourceId = string.IsNullOrWhiteSpace(sourceId) ? null : sourceId;
        var active = _sourceId is not null;
        _sourceChip.Text = active ? $"出典 {_sourceId} を根拠にしている行だけ" : string.Empty;
        _sourceChip.Visible = active;
        _sourceClear.Visible = active;
        _count.Visible = !active;
        ApplyFilter();
    }

    private void ClearFilter()
    {
        _loading = true;
        if (_group.Items.Count > 0) _group.SelectedIndex = 0;
        if (_confidence.Items.Count > 0) _confidence.SelectedIndex = 0;
        _keyword.Text = string.Empty;
        _needsVerification.Checked = false;
        _loading = false;
        if (_sourceId is not null)
        {
            FilterBySource(null);
            return;
        }
        ApplyFilter();
    }

    private ParamRow? Selected =>
        _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as ParamRow
        : _grid.CurrentRow?.Tag as ParamRow;

    private void ShowDetail()
    {
        if (_loading || _sheet is null) return;
        var row = Selected;
        _detail.Clear();
        if (row is null)
        {
            RichText.Append(_detail, "該当する行がありません。条件を緩めてください。", Theme.Body, Theme.InkSub);
            return;
        }

        RichText.Append(_detail, $"{row.Id}  ", Theme.MonoBold, Theme.Accent);
        RichText.Append(_detail, $"[{row.GroupCode}｜{row.GroupName}]  ", Theme.Small, Theme.InkSub);
        RichText.Append(_detail, $"【{row.Confidence}】", Theme.SmallBold, Theme.BadgeColor(row.Confidence));
        RichText.Append(_detail, "\n", Theme.Body, Theme.Ink);

        for (var i = 0; i < _sheet.Columns.Count; i++)
        {
            var name = _sheet.Columns[i];
            if (name is "ID" or "確度") continue;
            var value = i < row.Values.Count ? row.Values[i] : string.Empty;
            if (string.IsNullOrWhiteSpace(value) || value == "—") continue;
            RichText.Append(_detail, $"{name}：", Theme.SmallBold, Theme.InkSub);
            RichText.Append(_detail, value + "\n", name is "出典" ? Theme.Mono : Theme.Body, Theme.Ink);
        }

        if (row.NeedsVerification)
        {
            RichText.Append(_detail,
                "\nこの行は確度が「" + row.Confidence + "」です。設計・実装の根拠には使わず、出典の原文または実機で検証してください。\n",
                Theme.Small, ColorTranslator.FromHtml("#8F2B2B"));
        }
        _detail.Select(0, 0);
    }

    private void Grid_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter)
        {
            OpenSourceOfSelected();
            e.Handled = true;
        }
        else if (e.Control && e.KeyCode == Keys.C)
        {
            CopySelection();
            e.Handled = true;
        }
    }

    private void OpenSourceOfSelected()
    {
        var row = Selected;
        if (row is null) return;
        var ids = row.SourceIds;
        if (ids.Count == 0)
        {
            StatusChanged?.Invoke($"{row.Id} は実機実測のため出典を持ちません。");
            return;
        }
        var srcDoc = _sheet!.Code.StartsWith("W11E", StringComparison.Ordinal) ? "W11E-SRC-2026-01" : "REG-SRC-2026-01";
        SourceRequested?.Invoke(srcDoc, ids[0]);
    }

    private void CopySelection()
    {
        if (_grid.SelectedRows.Count == 0) return;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join("\t", new[] { "区分" }.Concat(_sheet!.Columns)));
        foreach (DataGridViewRow r in _grid.SelectedRows)
        {
            if (r.Tag is not ParamRow p) continue;
            sb.AppendLine(string.Join("\t", new[] { p.GroupCode }.Concat(p.Values)));
        }
        Clipboard.SetText(sb.ToString());
        StatusChanged?.Invoke($"{_grid.SelectedRows.Count} 行をクリップボードにコピーしました。");
    }

    private void ExportCsv()
    {
        if (_sheet is null || _visible.Count == 0) return;
        using var dlg = new SaveFileDialog
        {
            Title = "表示中のパラメータを CSV に保存",
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"{_sheet.Code}_抽出{_visible.Count}件.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, CsvExport.BuildParameterCsv(_sheet, _visible), CsvExport.DefaultEncoding);
        StatusChanged?.Invoke($"{_visible.Count} 件を保存しました：{dlg.FileName}");
    }

    /// <summary>コンボボックスの項目。</summary>
    private sealed record Item(string? Value, string Label)
    {
        public override string ToString() => Label;
    }
}
