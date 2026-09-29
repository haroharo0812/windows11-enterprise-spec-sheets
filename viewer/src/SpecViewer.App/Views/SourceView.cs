using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core;

namespace SpecViewer.App.Views;

/// <summary>出典一覧表を一覧・詳細で確認する画面。原文 URL はブラウザーで開く。</summary>
internal sealed class SourceView : UserControl
{
    private readonly Label _title = new();
    private readonly DataGridView _grid = TableGridFactory.NewGrid();
    private readonly RichTextBox _detail = new();
    private readonly Button _open = new();
    private readonly Button _copyUrl = new();
    private readonly Button _export = new();
    private readonly CheckBox _onlySecondHand = new();
    private readonly Label _count = new();
    private readonly SplitContainer _split = new();

    private SpecDocument? _doc;
    private IReadOnlyList<SourceEntry> _visible = [];
    private bool _loading;
    private bool _splitInitialized;

    /// <summary>状況メッセージ。</summary>
    internal event Action<string>? StatusChanged;

    public SourceView()
    {
        Dock = DockStyle.Fill;
        BackColor = Theme.Surface;
        BuildLayout();
    }

    private void BuildLayout()
    {
        _title.Font = Theme.Chapter;
        _title.ForeColor = Theme.Accent;
        _title.Dock = DockStyle.Top;
        _title.Height = 34;
        _title.AutoSize = false;
        _title.Padding = new Padding(16, 6, 8, 0);

        var bar = new Panel { Dock = DockStyle.Top, Height = 40, BackColor = Theme.SurfaceAlt };
        bar.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        _open.Text = "原文を既定のブラウザーで開く";
        _open.SetBounds(12, 7, 200, 26);
        _open.Font = Theme.Small;
        _open.Click += (_, _) => OpenUrl();

        _copyUrl.Text = "URL をコピー";
        _copyUrl.SetBounds(218, 7, 110, 26);
        _copyUrl.Font = Theme.Small;
        _copyUrl.Click += (_, _) => CopyUrl();

        _onlySecondHand.Text = "原文未取得（検索結果・要約）のみ";
        _onlySecondHand.SetBounds(340, 8, 252, 24);
        _onlySecondHand.Font = Theme.Body;
        _onlySecondHand.CheckedChanged += (_, _) => Reload();

        _export.Text = "CSV 出力";
        _export.SetBounds(598, 7, 96, 26);
        _export.Font = Theme.Small;
        _export.Click += (_, _) => ExportCsv();

        _count.SetBounds(708, 7, 380, 26);
        _count.Font = Theme.Small;
        _count.ForeColor = Theme.InkSub;
        _count.TextAlign = ContentAlignment.MiddleLeft;

        bar.Controls.AddRange([_open, _copyUrl, _onlySecondHand, _export, _count]);

        _grid.Dock = DockStyle.Fill;
        _grid.ScrollBars = ScrollBars.Both;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.SelectionChanged += (_, _) => ShowDetail();
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) OpenUrl(); };

        _detail.Dock = DockStyle.Fill;
        _detail.ReadOnly = true;
        _detail.BorderStyle = BorderStyle.None;
        _detail.BackColor = Theme.SurfaceAlt;
        _detail.Font = Theme.Body;
        _detail.ScrollBars = RichTextBoxScrollBars.Vertical;
        _detail.DetectUrls = false;

        var detailHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.SurfaceAlt, Padding = new Padding(14, 8, 10, 10) };
        detailHost.Controls.Add(_detail);

        _split.Dock = DockStyle.Fill;
        _split.Orientation = Orientation.Horizontal;
        _split.Panel1.Controls.Add(_grid);
        _split.Panel2.Controls.Add(detailHost);
        _split.SizeChanged += (_, _) =>
        {
            if (_splitInitialized || _split.Height < 320) return;
            _split.Panel1MinSize = 160;
            _split.Panel2MinSize = 90;
            _split.SplitterDistance = (int)(_split.Height * 0.60);
            _splitInitialized = true;
        };

        BuildColumns();

        Controls.Add(_split);
        Controls.Add(bar);
        Controls.Add(_title);
    }

    private void BuildColumns()
    {
        _grid.Columns.Clear();
        void AddCol(string header, float weight, bool mono = false)
        {
            var col = new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                FillWeight = weight,
                SortMode = DataGridViewColumnSortMode.Automatic,
            };
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            if (mono) col.DefaultCellStyle.Font = Theme.Mono;
            _grid.Columns.Add(col);
        }
        AddCol("出典ID", 8, mono: true);
        AddCol("原題", 34);
        AddCol("文書更新日", 11);
        AddCol("取得方法", 13);
        AddCol("主な参照箇所", 26);
        AddCol("URL", 8);
    }

    /// <summary>出典一覧表を表示する。</summary>
    internal void ShowDocument(SpecDocument doc)
    {
        _doc = doc;
        _title.Text = doc.Title;
        Reload();
    }

    /// <summary>出典 ID を指定して該当行を選択する。</summary>
    internal bool SelectById(string id)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is SourceEntry s && string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase))
            {
                _grid.ClearSelection();
                row.Selected = true;
                _grid.FirstDisplayedScrollingRowIndex = row.Index;
                ShowDetail();
                return true;
            }
        }
        return false;
    }

    private void Reload()
    {
        if (_doc is null) return;
        _visible = _onlySecondHand.Checked
            ? [.. _doc.Sources.Where(s => s.IsSecondHand)]
            : _doc.Sources;

        _loading = true;
        _grid.Rows.Clear();
        foreach (var s in _visible)
        {
            var index = _grid.Rows.Add(s.Id, s.Title, s.Updated, s.Method, NotesOnly(s), s.Url is null ? "—" : "あり");
            var row = _grid.Rows[index];
            row.Tag = s;
            if (s.IsSecondHand)
            {
                row.Cells[3].Style.BackColor = Theme.WarnBg;
                row.Cells[3].Style.ForeColor = ColorTranslator.FromHtml("#7A5A12");
                row.Cells[3].Style.Font = Theme.SmallBold;
            }
        }
        _loading = false;

        var second = _doc.Sources.Count(s => s.IsSecondHand);
        _count.Text = $"表示 {_visible.Count} 件 / 全 {_doc.Sources.Count} 件　うち原文未取得 {second} 件";
        if (_grid.Rows.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
        }
        ShowDetail();
        StatusChanged?.Invoke($"{_doc.Title}：{_visible.Count} 件を表示");
    }

    private SourceEntry? Selected =>
        _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as SourceEntry
        : _grid.CurrentRow?.Tag as SourceEntry;

    private void ShowDetail()
    {
        if (_loading) return;
        _detail.Clear();
        var s = Selected;
        if (s is null)
        {
            RichText.Append(_detail, "該当する出典がありません。", Theme.Body, Theme.InkSub);
            _open.Enabled = false;
            _copyUrl.Enabled = false;
            return;
        }

        RichText.Append(_detail, s.Id + "　", Theme.MonoBold, Theme.Accent);
        RichText.Append(_detail, s.Title + "\n", Theme.BodyBold, Theme.Ink);
        RichText.Append(_detail, "文書更新日：", Theme.SmallBold, Theme.InkSub);
        RichText.Append(_detail, s.Updated + "\n", Theme.Body, Theme.Ink);
        RichText.Append(_detail, "取得方法：", Theme.SmallBold, Theme.InkSub);
        RichText.Append(_detail, s.Method + "\n", Theme.Body, s.IsSecondHand ? ColorTranslator.FromHtml("#7A5A12") : Theme.Ink);
        if (s.Notes.Length > 0)
        {
            RichText.Append(_detail, "主な参照箇所：", Theme.SmallBold, Theme.InkSub);
            RichText.Append(_detail, NotesOnly(s) + "\n", Theme.Body, Theme.Ink);
        }
        if (s.Url is not null)
        {
            RichText.Append(_detail, "URL：", Theme.SmallBold, Theme.InkSub);
            RichText.Append(_detail, s.Url + "\n", Theme.Mono, Theme.Accent2);
        }
        if (s.IsSecondHand)
        {
            RichText.Append(_detail,
                "この出典は原文を取得できておらず、検索結果の要約などに基づきます。記載内容は原文で確認してください。\n",
                Theme.Small, ColorTranslator.FromHtml("#8F2B2B"));
        }
        _detail.Select(0, 0);
        _open.Enabled = s.Url is not null;
        _copyUrl.Enabled = s.Url is not null;
    }

    /// <summary>参照箇所の先頭に貼り付いている URL 表記を落とす（URL は別の欄で出す）。</summary>
    private static string NotesOnly(SourceEntry s)
    {
        var notes = s.Notes;
        if (s.Url is null) return notes;
        var shown = s.Url.Replace("https://", string.Empty).Replace("http://", string.Empty).TrimEnd('/');
        if (notes.StartsWith(shown, StringComparison.OrdinalIgnoreCase)) notes = notes[shown.Length..];
        return notes.TrimStart('　', ' ', '/');
    }

    private void OpenUrl()
    {
        var s = Selected;
        if (s?.Url is null)
        {
            StatusChanged?.Invoke("この出典には URL がありません。");
            return;
        }
        Process.Start(new ProcessStartInfo(s.Url) { UseShellExecute = true });
        StatusChanged?.Invoke($"{s.Id} の原文を開きました：{s.Url}");
    }

    private void CopyUrl()
    {
        var s = Selected;
        if (s?.Url is null) return;
        Clipboard.SetText(s.Url);
        StatusChanged?.Invoke($"{s.Id} の URL をコピーしました。");
    }

    private void ExportCsv()
    {
        if (_doc is null || _visible.Count == 0) return;
        using var dlg = new SaveFileDialog
        {
            Title = "出典一覧を CSV に保存",
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"{_doc.Code}_出典{_visible.Count}件.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, CsvExport.BuildSourceCsv(_visible), CsvExport.DefaultEncoding);
        StatusChanged?.Invoke($"{_visible.Count} 件を保存しました：{dlg.FileName}");
    }
}
