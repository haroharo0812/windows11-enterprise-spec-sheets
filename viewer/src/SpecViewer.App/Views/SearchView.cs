using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core;

namespace SpecViewer.App.Views;

/// <summary>本文・パラメータ・出典を横断して検索する画面。</summary>
internal sealed class SearchView : UserControl
{
    private readonly TextBox _keyword = new();
    private readonly Button _run = new();
    private readonly Button _export = new();
    private readonly CheckedListBox _kinds = new();
    private readonly Label _count = new();
    private readonly DataGridView _grid = TableGridFactory.NewGrid();

    private readonly SpecLibrary _library;
    private IReadOnlyList<SearchHit> _hits = [];
    private IReadOnlyList<SearchHit> _visible = [];

    /// <summary>ヒットを開くよう要求された（ダブルクリック・Enter）。</summary>
    internal event Action<SearchHit>? HitActivated;

    /// <summary>状況メッセージ。</summary>
    internal event Action<string>? StatusChanged;

    public SearchView(SpecLibrary library)
    {
        _library = library;
        Dock = DockStyle.Fill;
        BackColor = Theme.Surface;
        BuildLayout();
    }

    private void BuildLayout()
    {
        var title = new Label
        {
            Text = "横断検索",
            Font = Theme.Chapter,
            ForeColor = Theme.Accent,
            Dock = DockStyle.Top,
            Height = 34,
            AutoSize = false,
            Padding = new Padding(16, 6, 8, 0),
        };

        var bar = new Panel { Dock = DockStyle.Top, Height = 84, BackColor = Theme.SurfaceAlt };
        bar.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        var caption = new Label
        {
            Text = "キーワード",
            Left = 12,
            Top = 12,
            Width = 76,
            Height = 24,
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _keyword.SetBounds(90, 12, 400, 24);
        _keyword.Font = Theme.Body;
        _keyword.PlaceholderText = "空白区切りで AND 検索（例: BitLocker 既定）";
        _keyword.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            Run();
            e.Handled = true;
            e.SuppressKeyPress = true;
        };

        _run.Text = "検索";
        _run.SetBounds(498, 11, 80, 26);
        _run.Font = Theme.Small;
        _run.Click += (_, _) => Run();

        _export.Text = "結果を CSV 出力";
        _export.SetBounds(586, 11, 120, 26);
        _export.Font = Theme.Small;
        _export.Click += (_, _) => ExportCsv();

        var kindCaption = new Label
        {
            Text = "対象",
            Left = 12,
            Top = 46,
            Width = 76,
            Height = 24,
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            TextAlign = ContentAlignment.MiddleLeft,
        };

        _kinds.SetBounds(90, 44, 400, 26);
        _kinds.Font = Theme.Small;
        _kinds.MultiColumn = true;
        _kinds.ColumnWidth = 130;
        _kinds.CheckOnClick = true;
        _kinds.BorderStyle = BorderStyle.FixedSingle;
        _kinds.IntegralHeight = false;
        _kinds.Items.Add("本文（技術仕様書）", true);
        _kinds.Items.Add("パラメータ", true);
        _kinds.Items.Add("出典", true);
        _kinds.ItemCheck += (_, _) => BeginInvoke(FilterAndBind);

        _count.SetBounds(510, 44, 500, 26);
        _count.Font = Theme.Small;
        _count.ForeColor = Theme.InkSub;
        _count.TextAlign = ContentAlignment.MiddleLeft;

        bar.Controls.AddRange([caption, _keyword, _run, _export, kindCaption, _kinds, _count]);

        _grid.Dock = DockStyle.Fill;
        _grid.ScrollBars = ScrollBars.Both;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ActivateHit(e.RowIndex); };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter || _grid.CurrentRow is null) return;
            ActivateHit(_grid.CurrentRow.Index);
            e.Handled = true;
        };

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
        AddCol("種別", 8);
        AddCol("文書", 20);
        AddCol("位置", 16, mono: true);
        AddCol("見出し・項目", 20);
        AddCol("該当箇所", 40);

        Controls.Add(_grid);
        Controls.Add(bar);
        Controls.Add(title);
    }

    /// <summary>外部（ツールバー）から検索語を渡して実行する。</summary>
    internal void Run(string keyword)
    {
        _keyword.Text = keyword;
        Run();
    }

    /// <summary>入力欄にフォーカスを当てる。</summary>
    internal void FocusKeyword()
    {
        _keyword.Focus();
        _keyword.SelectAll();
    }

    private void Run()
    {
        var keyword = _keyword.Text.Trim();
        if (keyword.Length == 0)
        {
            _hits = [];
            FilterAndBind();
            StatusChanged?.Invoke("キーワードを入力してください。");
            return;
        }

        Cursor = Cursors.WaitCursor;
        try
        {
            _hits = SearchEngine.Search(_library, keyword);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
        FilterAndBind();
    }

    private void FilterAndBind()
    {
        var allow = new HashSet<HitKind>();
        if (_kinds.GetItemChecked(0)) allow.Add(HitKind.Chapter);
        if (_kinds.GetItemChecked(1)) allow.Add(HitKind.Parameter);
        if (_kinds.GetItemChecked(2)) allow.Add(HitKind.Source);

        _visible = [.. _hits.Where(h => allow.Contains(h.Kind))];

        _grid.Rows.Clear();
        foreach (var h in _visible)
        {
            var index = _grid.Rows.Add(h.KindLabel, h.DocTitle, h.Location, h.Title, h.Snippet);
            var row = _grid.Rows[index];
            row.Tag = h;
            row.Cells[0].Style.ForeColor = h.Kind switch
            {
                HitKind.Chapter => Theme.Accent,
                HitKind.Parameter => ColorTranslator.FromHtml("#1F6B3B"),
                _ => ColorTranslator.FromHtml("#7A5A12"),
            };
            row.Cells[0].Style.Font = Theme.SmallBold;
            row.Cells[0].Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
        }

        var capped = _hits.Count >= SearchEngine.MaxHits ? $"（上限 {SearchEngine.MaxHits} 件で打ち切り）" : string.Empty;
        _count.Text = _hits.Count == 0
            ? "該当なし。ダブルクリックまたは Enter で該当箇所へ移動します。"
            : $"{_visible.Count} 件を表示 / ヒット {_hits.Count} 件{capped}　ダブルクリックで該当箇所へ移動";
        StatusChanged?.Invoke($"検索：{_visible.Count} 件");
    }

    private void ActivateHit(int rowIndex)
    {
        if (_grid.Rows[rowIndex].Tag is SearchHit h) HitActivated?.Invoke(h);
    }

    /// <summary>ファイル名に使えない文字を落とす。</summary>
    private static string SafeName(string keyword)
    {
        var t = keyword.Trim();
        foreach (var c in Path.GetInvalidFileNameChars()) t = t.Replace(c, '_');
        return t.Length > 30 ? t[..30] : t;
    }

    private void ExportCsv()
    {
        if (_visible.Count == 0) return;
        using var dlg = new SaveFileDialog
        {
            Title = "検索結果を CSV に保存",
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"検索結果_{SafeName(_keyword.Text)}_{_visible.Count}件.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, CsvExport.BuildSearchCsv(_visible), CsvExport.DefaultEncoding);
        StatusChanged?.Invoke($"{_visible.Count} 件を保存しました：{dlg.FileName}");
    }
}
