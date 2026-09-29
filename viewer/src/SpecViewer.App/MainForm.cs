using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using SpecViewer.App.Views;
using SpecViewer.Core;
using SpecViewer.Core.Updates;

namespace SpecViewer.App;

/// <summary>調査結果ビューアーの親ウィンドウ。左の目次で選び、右に内容を出す。</summary>
internal sealed class MainForm : Form
{
    private readonly SpecLibrary _library;
    private readonly UpdateStore _store = UpdateStore.Default();

    private readonly TreeView _nav = new();
    private readonly Panel _host = new();
    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusText = new();
    private readonly ToolStripStatusLabel _statusData = new();
    private readonly ToolStripTextBox _quickSearch = new();
    private readonly ToolStripButton _needsVerification = new();
    private readonly SplitContainer _split = new();

    private readonly HomeView _home;
    private readonly DocumentView _document = new();
    private readonly ParamView _param = new();
    private readonly SourceView _source = new();
    private readonly SearchView _search;
    private readonly UpdateView _update;

    private bool _navigating;

    public MainForm(SpecLibrary library)
    {
        _library = library;
        _home = new HomeView(library);
        _search = new SearchView(library);
        _update = new UpdateView(library, _store);

        Text = "Windows 11 Enterprise ／ レジストリ 調査結果ビューアー";
        Icon = LoadAppIcon();
        MinimumSize = new Size(1080, 720);
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
        BackColor = Theme.Surface;
        Font = Theme.Body;
        KeyPreview = true;

        BuildChrome();
        BuildNavigation();
        WireEvents();

        ShowView(_home);
        _statusText.Text = "左の目次から文書を選んでください。";
        _statusData.Text = $"データ: {library.DataDirectory}";
        ShowLastRunNotice();
    }

    /// <summary>前回（定期実行を含む）の取得で動きがあれば、起動時に知らせる。</summary>
    private void ShowLastRunNotice()
    {
        _store.Load();
        var run = _store.LastRun;
        if (run is null) return;

        var moved = run.Updated + run.BodyChanged;
        var pending = _store.States.Count(s => s.Status is CheckStatus.DocumentUpdated
            or CheckStatus.BodyChanged or CheckStatus.NoRecord);

        if (moved == 0 && pending == 0)
        {
            SetStatus($"前回の取得（{run.FinishedAt.ToLocalTime():yyyy-MM-dd HH:mm}）では 45 件すべて変化なしでした。");
            return;
        }

        SetStatus($"前回の取得（{run.FinishedAt.ToLocalTime():yyyy-MM-dd HH:mm}）で動きがあります："
                  + $"更新あり {run.Updated} 件／本文変更 {run.BodyChanged} 件／要確認 {pending} 件。"
                  + "「最新情報の取得」で内容を確認してください。");

        var node = Find(_nav.Nodes, "update");
        if (node is null) return;
        node.Text = $"最新情報の取得（MS Learn）　★{pending}　";
        node.ForeColor = ColorTranslator.FromHtml("#8F2B2B");
    }

    /// <summary>埋め込んだ app.ico を読む。取れなければ既定のまま。</summary>
    private static Icon? LoadAppIcon()
    {
        try
        {
            using var stream = typeof(MainForm).Assembly.GetManifestResourceStream("SpecViewer.app.ico");
            return stream is null ? null : new Icon(stream);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    // ---------- 画面の骨組み ----------

    private void BuildChrome()
    {
        var menu = new MenuStrip { Font = Theme.Body };

        var fileMenu = new ToolStripMenuItem("ファイル(&F)");
        fileMenu.DropDownItems.Add("成果物フォルダーを開く(&O)", null, (_, _) => OpenDeliverableFolder());
        fileMenu.DropDownItems.Add("読み込んだデータの場所を開く(&D)", null, (_, _) => OpenFolder(_library.DataDirectory));
        fileMenu.DropDownItems.Add("取得した最新情報の保存先を開く(&U)", null,
            (_, _) => OpenFolder(UpdateStore.Default().RootDirectory));
        fileMenu.DropDownItems.Add(new ToolStripSeparator());
        fileMenu.DropDownItems.Add("終了(&X)", null, (_, _) => Close());

        var viewMenu = new ToolStripMenuItem("表示(&V)");
        viewMenu.DropDownItems.Add("ホーム(&H)", null, (_, _) => SelectNode("home"));
        viewMenu.DropDownItems.Add(new ToolStripSeparator());
        foreach (var d in _library.Documents)
        {
            var code = d.Code;
            viewMenu.DropDownItems.Add(d.Title, null, (_, _) => SelectNode("doc:" + code));
        }
        foreach (var s in _library.Sheets)
        {
            var code = s.Code;
            viewMenu.DropDownItems.Add(s.Title, null, (_, _) => SelectNode("sheet:" + code));
        }
        viewMenu.DropDownItems.Add(new ToolStripSeparator());
        var searchItem = new ToolStripMenuItem("横断検索(&S)", null, (_, _) => SelectNode("search"))
        {
            ShortcutKeys = Keys.Control | Keys.F,
        };
        viewMenu.DropDownItems.Add(searchItem);
        viewMenu.DropDownItems.Add("最新情報の取得(&U)", null, (_, _) => SelectNode("update"));

        var helpMenu = new ToolStripMenuItem("ヘルプ(&H)");
        helpMenu.DropDownItems.Add("確度の凡例と使い方(&A)", null, (_, _) => ShowAbout());

        menu.Items.AddRange([fileMenu, viewMenu, helpMenu]);
        MainMenuStrip = menu;

        var tools = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Font = Theme.Body,
            RenderMode = ToolStripRenderMode.System,
        };
        _quickSearch.Size = new Size(240, 24);
        _quickSearch.ToolTipText = "全文検索（Enter で実行）";
        _quickSearch.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            RunQuickSearch();
            e.Handled = true;
            e.SuppressKeyPress = true;
        };
        var go = new ToolStripButton("検索") { DisplayStyle = ToolStripItemDisplayStyle.Text };
        go.Click += (_, _) => RunQuickSearch();

        _needsVerification.Text = "推測・未確認のみ";
        _needsVerification.DisplayStyle = ToolStripItemDisplayStyle.Text;
        _needsVerification.CheckOnClick = true;
        _needsVerification.ToolTipText = "パラメータ一覧を確度「推測」「未確認」だけに絞る";
        _needsVerification.CheckedChanged += (_, _) => ShowNeedsVerification();

        tools.Items.Add(new ToolStripLabel("キーワード"));
        tools.Items.Add(_quickSearch);
        tools.Items.Add(go);
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add(_needsVerification);

        _statusText.Spring = true;
        _statusText.TextAlign = ContentAlignment.MiddleLeft;
        _statusData.TextAlign = ContentAlignment.MiddleRight;
        _status.Items.AddRange([_statusText, _statusData]);
        _status.Font = Theme.Small;

        _nav.Dock = DockStyle.Fill;
        _nav.BorderStyle = BorderStyle.None;
        _nav.Font = Theme.Body;
        _nav.HideSelection = false;
        _nav.ShowLines = true;
        _nav.ItemHeight = 22;
        _nav.BackColor = Theme.SurfaceAlt;

        _host.Dock = DockStyle.Fill;
        _host.BackColor = Theme.Surface;

        _split.Dock = DockStyle.Fill;
        _split.FixedPanel = FixedPanel.Panel1;
        _split.Panel1.Controls.Add(_nav);
        _split.Panel2.Controls.Add(_host);
        _split.SizeChanged += SplitInit;

        Controls.Add(_split);
        Controls.Add(tools);
        Controls.Add(menu);
        Controls.Add(_status);
    }

    private bool _splitDone;

    private void SplitInit(object? sender, EventArgs e)
    {
        if (_splitDone || _split.Width < 700) return;
        _split.Panel1MinSize = 200;
        _split.Panel2MinSize = 420;
        _split.SplitterDistance = 320;
        _splitDone = true;
    }

    private void BuildNavigation()
    {
        _nav.Nodes.Clear();
        var home = _nav.Nodes.Add("home", "ホーム（全体像）　");
        home.NodeFont = Theme.BodyBold;

        foreach (var part in new[] { SpecLoader.Parts.Windows, SpecLoader.Parts.Registry })
        {
            var partNode = _nav.Nodes.Add("part:" + part, part + "　");
            partNode.NodeFont = Theme.BodyBold;
            partNode.ForeColor = Theme.Accent;

            foreach (var d in _library.Documents.Where(d => d.Part == part))
            {
                var docNode = partNode.Nodes.Add("doc:" + d.Code, d.Title);
                if (d.Kind == DocKind.TechSpec)
                {
                    for (var i = 0; i < d.Chapters.Count; i++)
                    {
                        var ch = d.Chapters[i];
                        docNode.Nodes.Add($"ch:{d.Code}:{i}", ch.Display);
                    }
                }
            }

            foreach (var s in _library.Sheets.Where(s => s.Part == part))
            {
                var sheetNode = partNode.Nodes.Add("sheet:" + s.Code, s.Title);
                foreach (var g in s.Groups)
                {
                    sheetNode.Nodes.Add($"grp:{s.Code}:{g.Code}", g.Display);
                }
            }
        }

        var search = _nav.Nodes.Add("search", "横断検索　");
        search.NodeFont = Theme.BodyBold;

        var update = _nav.Nodes.Add("update", "最新情報の取得（MS Learn）　");
        update.NodeFont = Theme.BodyBold;

        _nav.Nodes[1].Expand();
        _nav.Nodes[2].Expand();
        _nav.SelectedNode = home;
    }

    private void WireEvents()
    {
        _nav.AfterSelect += (_, e) => Navigate(e.Node?.Name);

        _home.DocumentRequested += code => SelectNode(
            _library.Sheet(code) is not null ? "sheet:" + code : "doc:" + code);
        _home.ConfidenceRequested += (sheetCode, confidence) =>
        {
            SelectNode("sheet:" + sheetCode);
            _param.ApplyConfidence(confidence);
        };

        _document.ChapterChanged += (code, index) => SyncTree($"ch:{code}:{index}");
        _document.StatusChanged += SetStatus;

        _param.StatusChanged += SetStatus;
        _param.SourceRequested += (docCode, sourceId) =>
        {
            SelectNode("doc:" + docCode);
            if (!_source.SelectById(sourceId)) SetStatus($"{sourceId} は出典一覧に見つかりませんでした。");
        };

        _source.StatusChanged += SetStatus;

        _update.StatusChanged += SetStatus;
        _update.ParamFilterRequested += (sheetCode, sourceId) =>
        {
            SelectNode("sheet:" + sheetCode);
            _param.FilterBySource(sourceId);
        };
        _update.CheckCompleted += ids =>
        {
            if (ids.Count == 0) return;
            SetStatus($"更新のあった出典 {ids.Count} 件：{string.Join("、", ids.Take(8))}"
                      + (ids.Count > 8 ? " ほか" : string.Empty));
        };
        _search.StatusChanged += SetStatus;
        _search.HitActivated += OpenHit;
    }

    // ---------- 遷移 ----------

    private void Navigate(string? key)
    {
        if (_navigating || string.IsNullOrEmpty(key)) return;
        _navigating = true;
        try
        {
            if (key == "home") { ShowView(_home); return; }
            if (key == "search") { ShowView(_search); _search.FocusKeyword(); return; }
            if (key == "update") { ShowView(_update); return; }

            var parts = key.Split(':');
            switch (parts[0])
            {
                case "part":
                    return;

                case "doc" when _library.Document(parts[1]) is { } doc:
                    if (doc.Kind == DocKind.SourceList) { _source.ShowDocument(doc); ShowView(_source); }
                    else { _document.ShowDocument(doc); ShowView(_document); }
                    return;

                case "ch" when _library.Document(parts[1]) is { } d2:
                    _document.ShowChapter(d2, int.Parse(parts[2]));
                    ShowView(_document);
                    return;

                case "sheet" when _library.Sheet(parts[1]) is { } sheet:
                    _param.ShowSheet(sheet);
                    _param.SetNeedsVerificationOnly(_needsVerification.Checked);
                    ShowView(_param);
                    return;

                case "grp" when _library.Sheet(parts[1]) is { } sheet2:
                    _param.ShowSheet(sheet2, parts[2]);
                    ShowView(_param);
                    return;
            }
        }
        finally
        {
            _navigating = false;
        }
    }

    private void ShowView(Control view)
    {
        if (_host.Controls.Count == 1 && ReferenceEquals(_host.Controls[0], view)) return;
        _host.SuspendLayout();
        _host.Controls.Clear();
        _host.Controls.Add(view);
        _host.ResumeLayout();
        view.BringToFront();
    }

    private void SelectNode(string key)
    {
        var node = Find(_nav.Nodes, key);
        if (node is null)
        {
            Navigate(key);
            return;
        }
        node.EnsureVisible();
        _nav.SelectedNode = node;
    }

    private void SyncTree(string key)
    {
        var node = Find(_nav.Nodes, key);
        if (node is null || ReferenceEquals(node, _nav.SelectedNode)) return;
        var keep = _navigating;
        _navigating = true;
        try
        {
            node.EnsureVisible();
            _nav.SelectedNode = node;
        }
        finally
        {
            _navigating = keep;
        }
    }

    private static TreeNode? Find(TreeNodeCollection nodes, string key)
    {
        foreach (TreeNode n in nodes)
        {
            if (n.Name == key) return n;
            var hit = Find(n.Nodes, key);
            if (hit is not null) return hit;
        }
        return null;
    }

    private void OpenHit(SearchHit hit)
    {
        switch (hit.Kind)
        {
            case HitKind.Chapter when _library.Document(hit.DocCode) is { } doc:
                var index = 0;
                for (var i = 0; i < doc.Chapters.Count; i++)
                {
                    if (doc.Chapters[i].Display != hit.Location) continue;
                    index = i;
                    break;
                }
                SelectNode($"ch:{doc.Code}:{index}");
                break;

            case HitKind.Parameter when _library.Sheet(hit.DocCode) is { } sheet:
                // 絞り込みが残っていると飛び先の行が隠れるため、先に解除する
                if (_needsVerification.Checked) _needsVerification.Checked = false;
                SelectNode("sheet:" + sheet.Code);
                _param.ClearFilterForJump();
                if (!_param.SelectById(hit.Location)) SetStatus($"{hit.Location} が一覧に見つかりませんでした。");
                break;

            case HitKind.Source when _library.Document(hit.DocCode) is { } srcDoc:
                SelectNode("doc:" + srcDoc.Code);
                _source.SelectById(hit.Location);
                break;
        }
    }

    private void RunQuickSearch()
    {
        var keyword = _quickSearch.Text.Trim();
        if (keyword.Length == 0)
        {
            SelectNode("search");
            return;
        }
        SelectNode("search");
        _search.Run(keyword);
    }

    private void ShowNeedsVerification()
    {
        if (_host.Controls.Count == 1 && ReferenceEquals(_host.Controls[0], _param))
        {
            _param.SetNeedsVerificationOnly(_needsVerification.Checked);
            return;
        }
        if (!_needsVerification.Checked) return;
        // パラメータ一覧を開いていなければ第 II 編から見せる
        SelectNode("sheet:" + (_library.Sheets.Count > 0 ? _library.Sheets[0].Code : string.Empty));
        _param.SetNeedsVerificationOnly(true);
    }

    private void SetStatus(string text) => _statusText.Text = text;

    // ---------- その他 ----------

    private void OpenDeliverableFolder()
    {
        // data ディレクトリ（build\ または App の data\）から成果物フォルダーへ辿る
        var dir = new DirectoryInfo(_library.DataDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "index.html")))
            {
                OpenFolder(dir.FullName);
                return;
            }
            dir = dir.Parent;
        }
        OpenFolder(_library.DataDirectory);
    }

    private void OpenFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            SetStatus($"フォルダーが見つかりません：{path}");
            return;
        }
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        SetStatus($"フォルダーを開きました：{path}");
    }

    private void ShowAbout()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("Windows 11 Enterprise ／ Windows レジストリ 調査結果ビューアー");
        sb.AppendLine();
        sb.AppendLine($"技術仕様書 {_library.TotalChapters} 章 / パラメータ {_library.TotalParameters} 行 / 出典 {_library.TotalSources} 件");
        sb.AppendLine();
        sb.AppendLine("確度の区分");
        sb.AppendLine("　公式　　出典一覧表の原文で確認した記述");
        sb.AppendLine("　実機　　この端末で実測した値");
        sb.AppendLine("　推測　　公開情報では確認できず、挙動などから推定した内容");
        sb.AppendLine("　未確認　原文を取得できていない項目");
        sb.AppendLine();
        sb.AppendLine("「推測」「未確認」は設計・実装の根拠には使えません。");
        sb.AppendLine("ツールバーの「推測・未確認のみ」で該当行だけを抜き出せます。");
        sb.AppendLine();
        sb.AppendLine($"データ: {_library.DataDirectory}");
        MessageBox.Show(this, sb.ToString(), "このアプリについて", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Control && e.KeyCode == Keys.E)
        {
            _quickSearch.Focus();
            e.Handled = true;
        }
    }
}
