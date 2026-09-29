using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Controls;
using SpecViewer.Core;
using SpecViewer.Core.Updates;

namespace SpecViewer.App.Views;

/// <summary>MS Learn から出典の最新版を取得し、記録との差を確認する画面。</summary>
internal sealed class UpdateView : UserControl
{
    private readonly UpdateService _service;

    private readonly ComboBox _scope = new();
    private readonly Button _fetch = new();
    private readonly Button _cancel = new();
    private readonly ProgressBar _progress = new();
    private readonly Label _progressText = new();
    private readonly Label _summary = new();

    private readonly Button _open = new();
    private readonly Button _apply = new();
    private readonly Button _clearApplied = new();
    private readonly Button _showParams = new();
    private readonly Button _markdown = new();
    private readonly Button _csv = new();
    private readonly Button _folder = new();

    private readonly DataGridView _grid = TableGridFactory.NewGrid();
    private readonly RichTextBox _detail = new();
    private readonly SplitContainer _split = new();

    private IReadOnlyList<UpdateTarget> _targets = [];
    private IReadOnlyList<UpdateTarget> _visible = [];
    private CancellationTokenSource? _cts;
    private bool _splitInitialized;
    private bool _loading;

    /// <summary>その出典を根拠にしている行を一覧で見たい。</summary>
    internal event Action<string, string>? ParamFilterRequested;

    /// <summary>状況メッセージ。</summary>
    internal event Action<string>? StatusChanged;

    /// <summary>取得が終わった（更新のあった出典 ID）。</summary>
    internal event Action<IReadOnlyList<string>>? CheckCompleted;

    public UpdateView(SpecLibrary library, UpdateStore store)
    {
        _service = new UpdateService(library, store);
        Dock = DockStyle.Fill;
        BackColor = Theme.Surface;
        BuildLayout();
        Reload();
    }

    // ---------- 画面構築 ----------

    private void BuildLayout()
    {
        var title = new Label
        {
            Text = "最新情報の取得（MS Learn）",
            Font = Theme.Chapter,
            ForeColor = Theme.Accent,
            Dock = DockStyle.Top,
            Height = 34,
            AutoSize = false,
            Padding = new Padding(16, 6, 8, 0),
        };

        var bar = new Panel { Dock = DockStyle.Top, Height = 108, BackColor = Theme.SurfaceAlt };
        bar.Paint += (s, e) =>
        {
            using var pen = new Pen(Theme.Line);
            e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1);
        };

        var scopeCaption = new Label
        {
            Text = "対象",
            Bounds = new Rectangle(12, 10, 40, 24),
            Font = Theme.SmallBold,
            ForeColor = Theme.InkSub,
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _scope.DropDownStyle = ComboBoxStyle.DropDownList;
        _scope.SetBounds(54, 10, 260, 24);
        _scope.Font = Theme.Body;
        _scope.Items.AddRange(["すべての出典", "第I部（Windows 11）のみ", "第II部（レジストリ）のみ",
            "未取得・更新ありのみ", "取得に失敗したものだけ"]);
        _scope.SelectedIndex = 0;
        _scope.SelectedIndexChanged += (_, _) => Reload();

        _fetch.Text = "MS Learn から取得";
        _fetch.SetBounds(324, 9, 150, 27);
        _fetch.Font = Theme.Small;
        _fetch.Click += async (_, _) => await RunAsync();

        _cancel.Text = "中止";
        _cancel.SetBounds(480, 9, 70, 27);
        _cancel.Font = Theme.Small;
        _cancel.Enabled = false;
        _cancel.Click += (_, _) => _cts?.Cancel();

        _progress.SetBounds(560, 12, 240, 20);
        _progress.Style = ProgressBarStyle.Continuous;

        _progressText.SetBounds(810, 10, 420, 24);
        _progressText.Font = Theme.Small;
        _progressText.ForeColor = Theme.InkSub;
        _progressText.TextAlign = ContentAlignment.MiddleLeft;

        _summary.SetBounds(12, 40, 1200, 22);
        _summary.Font = Theme.Small;
        _summary.ForeColor = Theme.InkSub;

        Button MakeButton(Button b, string text, int x, int width)
        {
            b.Text = text;
            b.SetBounds(x, 70, width, 27);
            b.Font = Theme.Small;
            return b;
        }

        MakeButton(_open, "原文を開く", 12, 100).Click += (_, _) => OpenUrl();
        MakeButton(_showParams, "根拠にしている行を見る", 118, 160).Click += (_, _) => ShowParams();
        MakeButton(_apply, "反映済みとして記録", 284, 140).Click += (_, _) => MarkApplied();
        MakeButton(_clearApplied, "記録を取り消す", 430, 118).Click += (_, _) => ClearApplied();
        MakeButton(_markdown, "チェックリスト(Markdown)", 554, 170).Click += (_, _) => ExportMarkdown();
        MakeButton(_csv, "一覧(CSV)", 730, 96).Click += (_, _) => ExportCsv();
        MakeButton(_folder, "保存先を開く", 832, 110).Click += (_, _) => OpenStoreFolder();

        bar.Controls.AddRange([scopeCaption, _scope, _fetch, _cancel, _progress, _progressText, _summary,
            _open, _showParams, _apply, _clearApplied, _markdown, _csv, _folder]);

        BuildColumns();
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
        var detailHeader = new Label
        {
            Text = "選択した出典の詳細と、前回取得分との差分",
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
        _split.SizeChanged += (_, _) =>
        {
            if (_splitInitialized || _split.Height < 320) return;
            _split.Panel1MinSize = 160;
            _split.Panel2MinSize = 90;
            _split.SplitterDistance = (int)(_split.Height * 0.55);
            _splitInitialized = true;
        };

        Controls.Add(_split);
        Controls.Add(bar);
        Controls.Add(title);
    }

    private void BuildColumns()
    {
        _grid.Columns.Clear();
        void AddCol(string header, float weight, bool mono = false, bool center = false)
        {
            var col = new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                FillWeight = weight,
                SortMode = DataGridViewColumnSortMode.Automatic,
            };
            col.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            if (mono) col.DefaultCellStyle.Font = Theme.Mono;
            if (center) col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(col);
        }
        AddCol("出典ID", 8, mono: true);
        AddCol("部", 12);
        AddCol("原題", 30);
        AddCol("状態", 10, center: true);
        AddCol("記録の更新日", 11, mono: true, center: true);
        AddCol("MS Learn", 11, mono: true, center: true);
        AddCol("影響行", 7, center: true);
        AddCol("引用章", 7, center: true);
        AddCol("取得日時", 13, mono: true, center: true);
    }

    // ---------- 一覧 ----------

    /// <summary>保管庫を読み直して一覧を作る。</summary>
    internal void Reload()
    {
        _service.Store.Load();
        _targets = _service.BuildTargets();
        _visible = Filter(_targets);

        _loading = true;
        _grid.Rows.Clear();
        foreach (var t in _visible)
        {
            var state = _service.Store.State(t.SourceId);
            var status = state?.Status ?? t.Status;
            var index = _grid.Rows.Add(
                t.SourceId,
                ShortPart(t.Part),
                state?.Title is { Length: > 0 } title ? title : t.Title,
                ChecklistExport.Label(status),
                Date(t.RecordedDate),
                Date(state?.LearnDate),
                _service.AffectedRows(t.SourceId).Count,
                _service.AffectedChapters(t.SourceId).Count,
                state?.CheckedAt is null ? "—" : state.CheckedAt.Value.ToLocalTime().ToString("MM-dd HH:mm"));
            var row = _grid.Rows[index];
            row.Tag = t;
            row.Cells[3].Style.ForeColor = StatusColor(status);
            row.Cells[3].Style.BackColor = StatusBack(status);
            row.Cells[3].Style.Font = Theme.SmallBold;
        }
        _loading = false;

        UpdateSummary();
        if (_grid.Rows.Count > 0)
        {
            _grid.ClearSelection();
            _grid.Rows[0].Selected = true;
        }
        ShowDetail();
    }

    private IReadOnlyList<UpdateTarget> Filter(IReadOnlyList<UpdateTarget> all) => _scope.SelectedIndex switch
    {
        1 => [.. all.Where(t => t.Part == SpecLoader.Parts.Windows)],
        2 => [.. all.Where(t => t.Part == SpecLoader.Parts.Registry)],
        3 => [.. all.Where(t => Status(t) is CheckStatus.NotChecked or CheckStatus.DocumentUpdated
            or CheckStatus.BodyChanged or CheckStatus.NoRecord)],
        4 => [.. all.Where(t => Status(t) == CheckStatus.Failed)],
        _ => all,
    };

    private CheckStatus Status(UpdateTarget t) => _service.Store.State(t.SourceId)?.Status ?? t.Status;

    private void UpdateSummary()
    {
        var counts = new Dictionary<CheckStatus, int>();
        foreach (var t in _targets)
        {
            var s = Status(t);
            counts[s] = counts.TryGetValue(s, out var n) ? n + 1 : 1;
        }

        var parts = new List<string>();
        foreach (var s in new[]
                 {
                     CheckStatus.DocumentUpdated, CheckStatus.BodyChanged, CheckStatus.NoRecord, CheckStatus.UpToDate,
                     CheckStatus.Applied, CheckStatus.Failed, CheckStatus.NotChecked, CheckStatus.NoUrl,
                 })
        {
            if (counts.TryGetValue(s, out var n) && n > 0) parts.Add($"{ChecklistExport.Label(s)} {n}");
        }

        var last = _service.Store.LastRun;
        var when = last is null ? "未実行" : last.FinishedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        _summary.Text = $"出典 {_targets.Count} 件（表示 {_visible.Count} 件）　{string.Join(" / ", parts)}　　前回取得: {when}";
    }

    private static string ShortPart(string part) => part.Contains("レジストリ", StringComparison.Ordinal) ? "第II部" : "第I部";

    private static string Date(DateTimeOffset? value) =>
        value is null ? "—" : value.Value.ToLocalTime().ToString("yyyy-MM-dd");

    private static Color StatusColor(CheckStatus status) => status switch
    {
        CheckStatus.DocumentUpdated => ColorTranslator.FromHtml("#8F2B2B"),
        CheckStatus.BodyChanged => ColorTranslator.FromHtml("#7A5A12"),
        CheckStatus.NoRecord => ColorTranslator.FromHtml("#7A5A12"),
        CheckStatus.UpToDate => ColorTranslator.FromHtml("#1F6B3B"),
        CheckStatus.Applied => Theme.Accent,
        CheckStatus.Failed => ColorTranslator.FromHtml("#8F2B2B"),
        _ => Theme.InkSub,
    };

    private static Color StatusBack(CheckStatus status) => status switch
    {
        CheckStatus.DocumentUpdated => ColorTranslator.FromHtml("#FBEAEA"),
        CheckStatus.BodyChanged => Theme.WarnBg,
        CheckStatus.NoRecord => Theme.WarnBg,
        CheckStatus.UpToDate => ColorTranslator.FromHtml("#E8F5EC"),
        CheckStatus.Applied => Theme.NoteBg,
        CheckStatus.Failed => ColorTranslator.FromHtml("#FBEAEA"),
        _ => Color.White,
    };

    private UpdateTarget? Selected =>
        _grid.SelectedRows.Count > 0 ? _grid.SelectedRows[0].Tag as UpdateTarget
        : _grid.CurrentRow?.Tag as UpdateTarget;

    // ---------- 取得 ----------

    private async Task RunAsync()
    {
        if (_cts is not null) return;
        var targets = _visible.Where(t => t.Fetchable).ToList();
        if (targets.Count == 0)
        {
            StatusChanged?.Invoke("取得できる URL を持つ出典が表示されていません。");
            return;
        }

        _cts = new CancellationTokenSource();
        _fetch.Enabled = false;
        _cancel.Enabled = true;
        _progress.Value = 0;
        _progress.Maximum = targets.Count;
        _progressText.Text = $"0 / {targets.Count} 件";
        StatusChanged?.Invoke($"MS Learn から {targets.Count} 件を取得しています…");

        var progress = new Progress<UpdateProgress>(p =>
        {
            _progress.Value = Math.Min(p.Done, _progress.Maximum);
            _progressText.Text = $"{p.Done} / {p.Total} 件　直近: {p.Current}";
        });

        try
        {
            var run = await _service.RunAsync(targets, progress, _cts.Token);
            Reload();
            _progressText.Text = $"完了　更新 {run.Updated} / 本文変更 {run.BodyChanged} / 失敗 {run.Failed}";
            StatusChanged?.Invoke(
                $"取得しました：{run.Targets} 件中、更新あり {run.Updated} 件・本文変更 {run.BodyChanged} 件・失敗 {run.Failed} 件");
            CheckCompleted?.Invoke(run.UpdatedSourceIds);

            if (run.UpdatedSourceIds.Count > 0)
            {
                var first = _visible.FirstOrDefault(t => t.SourceId == run.UpdatedSourceIds[0]);
                if (first is not null) SelectRow(first.SourceId);
            }
        }
        catch (OperationCanceledException)
        {
            _progressText.Text = "中止しました。";
            StatusChanged?.Invoke("取得を中止しました。ここまでの結果は保存されています。");
            Reload();
        }
        catch (Exception ex)
        {
            _progressText.Text = "取得に失敗しました。";
            MessageBox.Show(this, ex.Message, "取得に失敗しました", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            _fetch.Enabled = true;
            _cancel.Enabled = false;
        }
    }

    private void SelectRow(string sourceId)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not UpdateTarget t || t.SourceId != sourceId) continue;
            _grid.ClearSelection();
            row.Selected = true;
            _grid.FirstDisplayedScrollingRowIndex = row.Index;
            return;
        }
    }

    // ---------- 詳細 ----------

    private void ShowDetail()
    {
        if (_loading) return;
        _detail.Clear();
        var target = Selected;
        if (target is null)
        {
            RichText.Append(_detail, "出典を選んでください。", Theme.Body, Theme.InkSub);
            SetButtons(null);
            return;
        }

        var state = _service.Store.State(target.SourceId);
        var status = state?.Status ?? target.Status;

        RichText.Append(_detail, target.SourceId + "　", Theme.MonoBold, Theme.Accent);
        RichText.Append(_detail, (state?.Title is { Length: > 0 } t ? t : target.Title) + "　", Theme.BodyBold, Theme.Ink);
        RichText.Append(_detail, ChecklistExport.Label(status) + "\n", Theme.SmallBold, StatusColor(status));

        RichText.Append(_detail, "記録の更新日：", Theme.SmallBold, Theme.InkSub);
        RichText.Append(_detail, Date(target.RecordedDate) + "　", Theme.Body, Theme.Ink);
        RichText.Append(_detail, "MS Learn：", Theme.SmallBold, Theme.InkSub);
        RichText.Append(_detail, Date(state?.LearnDate), Theme.Body,
            status == CheckStatus.DocumentUpdated ? StatusColor(status) : Theme.Ink);
        if (state is not null && (state.LearnArticleDate is not null || state.LearnUpdatedAt is not null))
        {
            RichText.Append(_detail,
                $"（記事 {Date(state.LearnArticleDate)} / 最終更新 {Date(state.LearnUpdatedAt)}）",
                Theme.Small, Theme.InkSub);
        }
        RichText.Append(_detail, "\n", Theme.Body, Theme.Ink);

        RichText.Append(_detail, "URL：", Theme.SmallBold, Theme.InkSub);
        RichText.Append(_detail, (target.Url ?? "—") + "\n", Theme.Mono, Theme.Accent2);

        if (state?.Error is { Length: > 0 } error)
        {
            RichText.Append(_detail, "取得エラー：", Theme.SmallBold, Theme.InkSub);
            RichText.Append(_detail, error + "\n", Theme.Body, ColorTranslator.FromHtml("#8F2B2B"));
        }

        if (state?.AppliedAt is not null)
        {
            RichText.Append(_detail, "反映記録：", Theme.SmallBold, Theme.InkSub);
            RichText.Append(_detail,
                $"{state.AppliedAt.Value.ToLocalTime():yyyy-MM-dd HH:mm}　{state.AppliedNote}\n", Theme.Body, Theme.Accent);
        }

        var rows = _service.AffectedRows(target.SourceId);
        var chapters = _service.AffectedChapters(target.SourceId);
        RichText.Append(_detail, "影響範囲：", Theme.SmallBold, Theme.InkSub);
        RichText.Append(_detail, $"パラメータ {rows.Count} 行 / 引用している章 {chapters.Count} 個", Theme.Body, Theme.Ink);
        if (chapters.Count > 0)
        {
            RichText.Append(_detail, "（" + string.Join("、", chapters.Take(4).Select(c => c.Chapter.Display))
                + (chapters.Count > 4 ? " ほか" : "") + "）", Theme.Small, Theme.InkSub);
        }
        RichText.Append(_detail, "\n", Theme.Body, Theme.Ink);

        AppendDiff(target.SourceId);
        _detail.Select(0, 0);
        SetButtons(state);
    }

    private void AppendDiff(string sourceId)
    {
        var diff = _service.Diff(sourceId, context: 1);
        if (diff.Count == 0)
        {
            RichText.Append(_detail, "\n前回取得分との差分はありません（初回取得、または本文に変化なし）。\n",
                Theme.Small, Theme.InkSub);
            return;
        }

        var (added, removed) = TextDiff.Count(diff);
        RichText.Append(_detail, $"\n前回取得分との差分　追加 {added} 行 / 削除 {removed} 行\n",
            Theme.SmallBold, Theme.Accent);

        var shown = 0;
        foreach (var line in diff)
        {
            if (shown++ >= 200)
            {
                RichText.Append(_detail, "…（以降は保存した本文ファイルで確認してください）\n", Theme.Small, Theme.InkSub);
                break;
            }
            switch (line.Kind)
            {
                case DiffKind.Added:
                    RichText.Append(_detail, "＋ " + line.Text + "\n", Theme.Mono, ColorTranslator.FromHtml("#1F6B3B"));
                    break;
                case DiffKind.Removed:
                    RichText.Append(_detail, "－ " + line.Text + "\n", Theme.Mono, ColorTranslator.FromHtml("#8F2B2B"));
                    break;
                default:
                    RichText.Append(_detail, "  " + line.Text + "\n", Theme.Mono, Theme.InkSub);
                    break;
            }
        }
    }

    private void SetButtons(SourceState? state)
    {
        var target = Selected;
        _open.Enabled = target?.Fetchable == true;
        _showParams.Enabled = target is not null && _service.AffectedRows(target.SourceId).Count > 0;
        _apply.Enabled = state?.Status is CheckStatus.DocumentUpdated or CheckStatus.BodyChanged or CheckStatus.NoRecord;
        _clearApplied.Enabled = state?.AppliedAt is not null;
    }

    // ---------- 操作 ----------

    private void OpenUrl()
    {
        var target = Selected;
        if (target?.Url is null) return;
        Process.Start(new ProcessStartInfo(target.Url) { UseShellExecute = true });
        StatusChanged?.Invoke($"{target.SourceId} の原文を開きました：{target.Url}");
    }

    private void ShowParams()
    {
        var target = Selected;
        if (target is null) return;
        var sheetCode = target.DocCode.StartsWith("W11E", StringComparison.Ordinal)
            ? "W11E-PARAM-2026-01"
            : "REG-PARAM-2026-01";
        ParamFilterRequested?.Invoke(sheetCode, target.SourceId);
    }

    private void MarkApplied()
    {
        var target = Selected;
        if (target is null) return;

        using var dialog = new AppliedNoteDialog(target.SourceId);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        _service.MarkApplied(target.SourceId, dialog.Note);
        Reload();
        SelectRow(target.SourceId);
        StatusChanged?.Invoke($"{target.SourceId} を反映済みとして記録しました。");
    }

    private void ClearApplied()
    {
        var target = Selected;
        if (target is null) return;
        _service.ClearApplied(target.SourceId);
        Reload();
        SelectRow(target.SourceId);
        StatusChanged?.Invoke($"{target.SourceId} の反映記録を取り消しました。");
    }

    private void ExportMarkdown()
    {
        using var dlg = new SaveFileDialog
        {
            Title = "更新チェックリストを保存",
            Filter = "Markdown (*.md)|*.md",
            FileName = $"出典更新チェックリスト_{DateTime.Now:yyyyMMdd_HHmm}.md",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, ChecklistExport.BuildMarkdown(_service, _targets), CsvExport.DefaultEncoding);
        StatusChanged?.Invoke($"チェックリストを保存しました：{dlg.FileName}");
    }

    private void ExportCsv()
    {
        using var dlg = new SaveFileDialog
        {
            Title = "取得結果の一覧を保存",
            Filter = "CSV ファイル (*.csv)|*.csv",
            FileName = $"出典更新一覧_{DateTime.Now:yyyyMMdd_HHmm}.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dlg.FileName, ChecklistExport.BuildCsv(_service, _visible), CsvExport.DefaultEncoding);
        StatusChanged?.Invoke($"一覧を保存しました：{dlg.FileName}");
    }

    private void OpenStoreFolder()
    {
        Directory.CreateDirectory(_service.Store.RootDirectory);
        Process.Start(new ProcessStartInfo(_service.Store.RootDirectory) { UseShellExecute = true });
        StatusChanged?.Invoke($"保存先を開きました：{_service.Store.RootDirectory}");
    }

    /// <summary>反映メモを入れてもらう小さなダイアログ。</summary>
    private sealed class AppliedNoteDialog : Form
    {
        private readonly TextBox _note = new();

        internal string Note => _note.Text.Trim();

        internal AppliedNoteDialog(string sourceId)
        {
            Text = $"{sourceId} を反映済みとして記録";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = false;
            MaximizeBox = false;
            ClientSize = new Size(460, 150);
            Font = Theme.Body;

            var caption = new Label
            {
                Text = "成果物のどこへ反映したかを残せます（空欄でも記録できます）。",
                Bounds = new Rectangle(14, 14, 430, 40),
                ForeColor = Theme.InkSub,
            };
            _note.SetBounds(14, 58, 430, 24);
            _note.PlaceholderText = "例：第I編 第3章と VER-012 を更新";

            var ok = new Button { Text = "記録する", DialogResult = DialogResult.OK, Bounds = new Rectangle(248, 100, 92, 28) };
            var cancel = new Button { Text = "やめる", DialogResult = DialogResult.Cancel, Bounds = new Rectangle(350, 100, 92, 28) };

            Controls.AddRange([caption, _note, ok, cancel]);
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
}
