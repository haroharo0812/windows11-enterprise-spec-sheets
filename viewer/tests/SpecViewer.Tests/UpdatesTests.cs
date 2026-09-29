using System.Net;
using SpecViewer.Core;
using SpecViewer.Core.Updates;

namespace SpecViewer.Tests;

/// <summary>MS Learn からの取得・照合まわり。通信はせず、実物と同じ形の HTML で確かめる。</summary>
[Collection(SpecLibraryCollection.Name)]
public sealed class UpdatesTests(SpecLibraryFixture fixture) : IDisposable
{
    private SpecLibrary Library => fixture.Library;

    private readonly List<string> _tempDirs = [];

    private string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SpecViewerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (var d in _tempDirs)
        {
            try { Directory.Delete(d, recursive: true); } catch (IOException) { }
        }
    }

    // MS Learn のページと同じ並びの抜粋
    private const string SampleHtml = """
        <!DOCTYPE html><html lang="en-us"><head>
        <title>Windows 11 - release information | Microsoft Learn</title>
        <meta charset="utf-8" />
        <meta name="ms.topic" content="release-notes" />
        <meta name="ms.date" content="2026-09-22T00:00:00Z" />
        <meta name="updated_at" content="2026-09-22T19:47:00Z" />
        <meta name="original_content_git_url" content="https://github.com/MicrosoftDocs/windows-release-pr/blob/live/a.md" />
        </head><body>
        <header>ヘッダーは本文ではない</header>
        <main id="main">
        <div class="page-actions">Read in English<button>Edit</button></div>
        <h1>Windows 11 release information</h1>
        <p>Windows 11 has an annual feature update cadence.</p>
        <script>var x = 1;</script>
        <table><tr><td>26H1</td><td>28000</td></tr><tr><td>25H2</td><td>26200</td></tr></table>
        <p>&#x3053;&#x3093;&#x306b;&#x3061;&#x306f; &amp; ok</p>
        </main>
        <footer>フッター</footer></body></html>
        """;

    // ---------- HTML の読み取り ----------

    [Fact]
    public void メタ情報と題名を読み取れる()
    {
        var doc = LearnHtml.Parse("https://learn.microsoft.com/x", SampleHtml, DateTimeOffset.Now);

        Assert.Equal("Windows 11 - release information", doc.Title);
        Assert.Equal(new DateTimeOffset(2026, 9, 22, 0, 0, 0, TimeSpan.Zero), doc.ArticleDate);
        Assert.Equal(new DateTimeOffset(2026, 9, 22, 19, 47, 0, TimeSpan.Zero), doc.UpdatedAt);
        Assert.Equal("https://github.com/MicrosoftDocs/windows-release-pr/blob/live/a.md", doc.GitUrl);
        Assert.True(doc.Ok);
    }

    [Fact]
    public void 本文はmain要素の見出し以降だけを取る()
    {
        var text = LearnHtml.ExtractArticleText(SampleHtml);

        Assert.Contains("Windows 11 release information", text);
        Assert.Contains("annual feature update cadence", text);
        Assert.Contains("26H1", text);
        Assert.DoesNotContain("ヘッダーは本文ではない", text);
        Assert.DoesNotContain("フッター", text);
        Assert.DoesNotContain("Read in English", text);   // h1 より前は捨てる
        Assert.DoesNotContain("var x = 1", text);         // script は落とす
        Assert.DoesNotContain("<", text);
    }

    [Fact]
    public void 実体参照を戻す()
    {
        var text = LearnHtml.ExtractArticleText(SampleHtml);
        Assert.Contains("こんにちは & ok", text);
    }

    [Theory]
    [InlineData("2026-09-22T00:00:00Z", "2026-09-22")]
    [InlineData("09/22/2026", "2026-09-22")]
    [InlineData("2026/09/22", "2026-09-22")]
    [InlineData("2026-09-22", "2026-09-22")]
    public void 日付の表記ゆれを吸収する(string raw, string expected)
    {
        var d = LearnHtml.ParseDate(raw);
        Assert.NotNull(d);
        Assert.Equal(expected, d!.Value.ToString("yyyy-MM-dd"));
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("2026（正確な日付未確認）", null)]
    [InlineData("2026-09-14", "2026-09-14")]
    [InlineData("2026-09-14（更新 2026-09-18）", "2026-09-14")]
    [InlineData("2024-09-18（更新 2026-02-10）", "2024-09-18")]
    public void 出典一覧の日付は記事日付を先に取る(string raw, string? expected)
    {
        // 括弧内は Learn の updated_at にあたる。ms.date と比べる相手は先頭の日付
        var d = LearnHtml.ParseRecordedDate(raw);
        Assert.Equal(expected, d?.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public void 出典一覧の括弧内の更新日も取れる()
    {
        Assert.Equal("2026-09-18", LearnHtml.ParseRecordedUpdated("2026-09-14（更新 2026-09-18）")!.Value.ToString("yyyy-MM-dd"));
        Assert.Null(LearnHtml.ParseRecordedUpdated("2026-09-14"));
        Assert.Null(LearnHtml.ParseRecordedUpdated("未確認"));
    }

    [Fact]
    public void 記事日付が古いまま更新日だけ新しい記録でも取りこぼさない()
    {
        // 第II部の Win32 系ページ（記事 2018-05-31／更新 2025-03-11）で取りこぼしていた形
        var recorded = LearnHtml.ParseRecordedDate("2018-05-31（更新 2025-03-11）");
        var state = new SourceState { SourceId = "R-01", RecordedDate = recorded };

        Assert.Equal(CheckStatus.UpToDate, UpdateService.Evaluate(state, Doc("2018-05-31")));
        Assert.Equal(CheckStatus.DocumentUpdated, UpdateService.Evaluate(state, Doc("2026-09-01")));
    }

    [Fact]
    public void 照合に使う日付は記事日付を優先する()
    {
        // updated_at は表記修正などでも動くため判定に使わない（実測で 45 件中 41 件が更新扱いになった）
        var doc = new LearnDocument
        {
            Url = "u",
            FetchedAt = DateTimeOffset.Now,
            HttpStatus = 200,
            ArticleDate = LearnHtml.ParseDate("2018-05-31"),
            UpdatedAt = LearnHtml.ParseDate("2025-03-11"),
        };
        Assert.Equal("2018-05-31", doc.EffectiveDate!.Value.ToString("yyyy-MM-dd"));

        // ms.date が無いページだけ updated_at で代用する
        var noArticleDate = doc with { ArticleDate = null };
        Assert.Equal("2025-03-11", noArticleDate.EffectiveDate!.Value.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public void 本文が同じならハッシュも同じ()
    {
        var a = LearnHtml.Parse("u", SampleHtml, DateTimeOffset.Now);
        var b = LearnHtml.Parse("u", SampleHtml, DateTimeOffset.Now.AddHours(1));
        Assert.Equal(a.TextHash, b.TextHash);
        Assert.NotEqual(a.TextHash, LearnHtml.Hash(a.Text + "追記"));
    }

    // ---------- 取得 ----------

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            return Task.FromResult(respond(request));
        }
    }

    [Fact]
    public async Task 取得できたらページを組み立てる()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(SampleHtml),
        });
        using var fetcher = new LearnFetcher(handler);

        var doc = await fetcher.FetchAsync("https://learn.microsoft.com/x");

        Assert.True(doc.Ok);
        Assert.Equal(200, doc.HttpStatus);
        Assert.Equal("Windows 11 - release information", doc.Title);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task HTTP404は再試行せずに失敗として返す()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        using var fetcher = new LearnFetcher(handler);

        var doc = await fetcher.FetchAsync("https://learn.microsoft.com/none");

        Assert.False(doc.Ok);
        Assert.Equal(404, doc.HttpStatus);
        Assert.Contains("404", doc.Error);
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public void 要求ヘッダーはASCIIだけにする()
    {
        // 非 ASCII を入れると送信時に「Request headers must contain only ASCII characters」で必ず失敗する
        Assert.All(LearnFetcher.UserAgent, c => Assert.InRange(c, ' ', '~'));
    }

    [Fact]
    public async Task 実際に要求を組み立てて送れる()
    {
        HttpRequestMessage? sent = null;
        using var handler = new StubHandler(req =>
        {
            sent = req;
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(SampleHtml) };
        });
        using var fetcher = new LearnFetcher(handler);

        var doc = await fetcher.FetchAsync("https://learn.microsoft.com/x");

        Assert.True(doc.Ok);
        Assert.NotNull(sent);
        Assert.Contains("SpecViewer", sent!.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task URLが空なら通信しない()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK));
        using var fetcher = new LearnFetcher(handler);

        var doc = await fetcher.FetchAsync("   ");

        Assert.False(doc.Ok);
        Assert.Equal(0, handler.Calls);
    }

    // ---------- 保管庫 ----------

    [Fact]
    public void 保存して読み直せる()
    {
        var dir = NewTempDir();
        var store = new UpdateStore(dir);
        store.Put(new SourceState
        {
            SourceId = "S-01",
            DocCode = "W11E-SRC-2026-01",
            Title = "Windows 11 - release information",
            Url = "https://learn.microsoft.com/x",
            RecordedDate = LearnHtml.ParseDate("2026-09-18"),
            LearnDate = LearnHtml.ParseDate("2026-09-22"),
            Status = CheckStatus.DocumentUpdated,
            TextHash = "abc",
        });
        store.AddRun(new CheckRun { StartedAt = DateTimeOffset.Now, Targets = 1, Updated = 1 });
        store.Save();

        var again = new UpdateStore(dir);
        again.Load();

        var state = again.State("S-01");
        Assert.NotNull(state);
        Assert.Equal(CheckStatus.DocumentUpdated, state!.Status);
        Assert.Equal("2026-09-22", state.LearnDate!.Value.ToString("yyyy-MM-dd"));
        Assert.Single(again.History);
        Assert.Equal(1, again.LastRun!.Updated);
    }

    [Fact]
    public void 本文は世代を限って残す()
    {
        var dir = NewTempDir();
        var store = new UpdateStore(dir);
        var at = new DateTimeOffset(2026, 9, 1, 10, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < UpdateStore.KeepSnapshots + 2; i++)
        {
            store.WriteSnapshot("S-01", at.AddMinutes(i), $"本文 {i}");
        }
        store.TrimSnapshots("S-01");

        var files = Directory.GetFiles(store.SnapshotDirectory, "S-01_*.txt");
        Assert.Equal(UpdateStore.KeepSnapshots, files.Length);
    }

    [Fact]
    public void 壊れたファイルは読み飛ばす()
    {
        var dir = NewTempDir();
        File.WriteAllText(Path.Combine(dir, "sources.json"), "{壊れている");
        var store = new UpdateStore(dir);

        store.Load();

        Assert.Empty(store.States);
    }

    // ---------- 照合 ----------

    private static LearnDocument Doc(string date, string hash = "h1") => new()
    {
        Url = "u",
        FetchedAt = DateTimeOffset.Now,
        HttpStatus = 200,
        ArticleDate = LearnHtml.ParseDate(date),
        Text = "本文",
        TextHash = hash,
    };

    [Fact]
    public void 記録より新しければ更新ありとする()
    {
        var state = new SourceState { SourceId = "S-01", RecordedDate = LearnHtml.ParseDate("2026-09-18") };
        Assert.Equal(CheckStatus.DocumentUpdated, UpdateService.Evaluate(state, Doc("2026-09-22")));
    }

    [Fact]
    public void 同じ日付で本文も同じなら変化なし()
    {
        var state = new SourceState
        {
            SourceId = "S-01",
            RecordedDate = LearnHtml.ParseDate("2026-09-18"),
            PreviousTextHash = "h1",
        };
        Assert.Equal(CheckStatus.UpToDate, UpdateService.Evaluate(state, Doc("2026-09-18")));
    }

    [Fact]
    public void 日付が同じでも本文が変われば本文変更とする()
    {
        var state = new SourceState
        {
            SourceId = "S-01",
            RecordedDate = LearnHtml.ParseDate("2026-09-18"),
            PreviousTextHash = "h0",
        };
        Assert.Equal(CheckStatus.BodyChanged, UpdateService.Evaluate(state, Doc("2026-09-18", "h1")));
    }

    [Fact]
    public void 反映済みとして記録した版までは反映済みのまま()
    {
        var state = new SourceState
        {
            SourceId = "S-01",
            RecordedDate = LearnHtml.ParseDate("2026-09-18"),
            AppliedForDate = LearnHtml.ParseDate("2026-09-22"),
            AppliedHash = "h1",
        };
        Assert.Equal(CheckStatus.Applied, UpdateService.Evaluate(state, Doc("2026-09-22", "h1")));

        // さらに新しくなったら、また「更新あり」に戻る
        Assert.Equal(CheckStatus.DocumentUpdated, UpdateService.Evaluate(state, Doc("2026-09-30", "h2")));
    }

    [Fact]
    public void 日付の記録が無い出典は記録なしとして残る()
    {
        // 原文未取得のまま載せた出典（別冊B の R-15 がこれだった）。
        // 取得できた以上「変化なし」で埋もれさせない。
        var state = new SourceState { SourceId = "R-15", RecordedDate = null };
        Assert.Equal(CheckStatus.NoRecord, UpdateService.Evaluate(state, Doc("2026-02-12")));

        state.AppliedHash = "h1";
        Assert.Equal(CheckStatus.Applied, UpdateService.Evaluate(state, Doc("2026-02-12", "h1")));
    }

    [Fact]
    public void 取得に失敗したら失敗として残す()
    {
        var state = new SourceState { SourceId = "S-01" };
        var failed = new LearnDocument { Url = "u", FetchedAt = DateTimeOffset.Now, Error = "HTTP 500" };
        Assert.Equal(CheckStatus.Failed, UpdateService.Evaluate(state, failed));
    }

    // ---------- 対象と影響範囲（実データ） ----------

    [Fact]
    public void 出典一覧の全件が取得対象になる()
    {
        var service = new UpdateService(Library, new UpdateStore(NewTempDir()));
        var targets = service.BuildTargets();

        Assert.Equal(Library.TotalSources, targets.Count);
        Assert.Contains(targets, t => t.SourceId == "S-01" && t.DocCode == "W11E-SRC-2026-01");
        Assert.Contains(targets, t => t.SourceId.StartsWith("R-", StringComparison.Ordinal));
        Assert.All(targets.Where(t => t.Fetchable),
            t => Assert.StartsWith("http", t.Url!, StringComparison.Ordinal));
    }

    [Fact]
    public void 記録の更新日が対象に入っている()
    {
        var service = new UpdateService(Library, new UpdateStore(NewTempDir()));
        var s01 = service.BuildTargets().First(t => t.SourceId == "S-01");

        // 2026-09-29 に MS Learn を取り直して反映した時点の値（記事日付／括弧内が updated_at）
        Assert.NotNull(s01.RecordedDate);
        Assert.Equal("2026-09-22", s01.RecordedDate!.Value.ToString("yyyy-MM-dd"));
        Assert.Equal("2026-09-23", LearnHtml.ParseRecordedUpdated("2026-09-22（更新 2026-09-23）")!.Value.ToString("yyyy-MM-dd"));
    }

    [Fact]
    public void 出典から影響するパラメータと章を引ける()
    {
        var service = new UpdateService(Library, new UpdateStore(NewTempDir()));

        var rows = service.AffectedRows("S-03");
        var chapters = service.AffectedChapters("S-03");

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Contains("S-03", r.SourceRefs));
        Assert.NotEmpty(chapters);
    }

    [Fact]
    public void 出典IDの前方一致で誤検出しない()
    {
        var service = new UpdateService(Library, new UpdateStore(NewTempDir()));

        // S-1 は存在しない ID。S-11 や S-12、SID の S-1-5-18 を拾ってはいけない
        Assert.Empty(service.AffectedRows("S-1"));
        Assert.Empty(service.AffectedChapters("S-1"));

        // 実在する ID は取れる
        Assert.NotEmpty(service.AffectedChapters("S-11"));
    }

    // ---------- 差分 ----------

    [Fact]
    public void 追加と削除を行単位で拾う()
    {
        var before = "1 行目\n2 行目\n3 行目";
        var after = "1 行目\n2 行目を直した\n3 行目\n4 行目";

        var diff = TextDiff.Compare(before, after, context: 0);
        var (added, removed) = TextDiff.Count(diff);

        Assert.Equal(2, added);
        Assert.Equal(1, removed);
        Assert.Contains(diff, d => d.Kind == DiffKind.Added && d.Text == "4 行目");
        Assert.Contains(diff, d => d.Kind == DiffKind.Removed && d.Text == "2 行目");
    }

    [Fact]
    public void 変化がなければ差分は空()
    {
        Assert.Empty(TextDiff.Compare("同じ\n内容", "同じ\n内容", context: 0));
    }

    [Fact]
    public void 前後の文脈を付けられる()
    {
        var diff = TextDiff.Compare("a\nb\nc\nd\ne", "a\nb\nC\nd\ne", context: 1);

        Assert.Contains(diff, d => d.Kind == DiffKind.Same && d.Text == "b");
        Assert.Contains(diff, d => d.Kind == DiffKind.Same && d.Text == "d");
        Assert.DoesNotContain(diff, d => d.Kind == DiffKind.Same && d.Text == "a");
    }

    [Fact]
    public void 長い本文でも比較できる()
    {
        var before = string.Join("\n", Enumerable.Range(0, TextDiff.MaxLinesForLcs + 50).Select(i => $"行 {i}"));
        var after = before + "\n最後に追記";

        var diff = TextDiff.Compare(before, after, context: 0);

        Assert.Contains(diff, d => d.Kind == DiffKind.Added && d.Text == "最後に追記");
    }

    // ---------- 書き出し ----------

    [Fact]
    public void 更新があればチェックリストに影響範囲が並ぶ()
    {
        var store = new UpdateStore(NewTempDir());
        var service = new UpdateService(Library, store);
        var targets = service.BuildTargets();
        var s03 = targets.First(t => t.SourceId == "S-03");
        service.Apply(s03, Doc("2026-12-01", "hX"));

        var md = ChecklistExport.BuildMarkdown(service, targets);

        Assert.Contains("S-03", md);
        Assert.Contains("更新あり", md);
        Assert.Contains("根拠にしているパラメータ", md);
        Assert.Contains("- [ ]", md);
    }

    [Fact]
    public void 更新がなければその旨だけ書く()
    {
        var service = new UpdateService(Library, new UpdateStore(NewTempDir()));
        var md = ChecklistExport.BuildMarkdown(service, service.BuildTargets());

        Assert.Contains("更新のあった出典・記録の無い出典はありません", md);
    }

    [Fact]
    public void CSVは全件を1行ずつ書く()
    {
        var service = new UpdateService(Library, new UpdateStore(NewTempDir()));
        var targets = service.BuildTargets();

        var csv = ChecklistExport.BuildCsv(service, targets);
        var lines = csv.TrimEnd().Split("\r\n");

        Assert.Equal(targets.Count + 1, lines.Length);
        Assert.StartsWith("出典ID,", lines[0]);
    }

    [Fact]
    public void 取得結果を保存すると本文も残る()
    {
        var dir = NewTempDir();
        var store = new UpdateStore(dir);
        var service = new UpdateService(Library, store);
        var target = service.BuildTargets().First(t => t.SourceId == "S-01");

        var first = LearnHtml.Parse(target.Url!, SampleHtml, DateTimeOffset.Now);
        service.Apply(target, first);
        var changed = LearnHtml.Parse(target.Url!, SampleHtml.Replace("annual feature update cadence",
            "annual feature update cadence（追記）"), DateTimeOffset.Now.AddMinutes(1));
        service.Apply(target, changed);

        var state = store.State("S-01");
        Assert.NotNull(state!.SnapshotFile);
        Assert.NotNull(state.PreviousSnapshotFile);

        var diff = service.Diff("S-01", context: 0);
        Assert.Contains(diff, d => d.Kind == DiffKind.Added && d.Text.Contains("追記"));
    }

    [Fact]
    public void 反映済みの記録と取り消しができる()
    {
        var store = new UpdateStore(NewTempDir());
        var service = new UpdateService(Library, store);
        var target = service.BuildTargets().First(t => t.SourceId == "S-01");
        service.Apply(target, Doc("2026-12-01", "hZ"));
        Assert.Equal(CheckStatus.DocumentUpdated, store.State("S-01")!.Status);

        service.MarkApplied("S-01", "第I編 第3章を更新");
        var applied = store.State("S-01")!;
        Assert.Equal(CheckStatus.Applied, applied.Status);
        Assert.Equal("第I編 第3章を更新", applied.AppliedNote);
        Assert.Equal(CheckStatus.Applied, UpdateService.Evaluate(applied, Doc("2026-12-01", "hZ")));

        service.ClearApplied("S-01");
        Assert.Equal(CheckStatus.DocumentUpdated, store.State("S-01")!.Status);
    }
}
