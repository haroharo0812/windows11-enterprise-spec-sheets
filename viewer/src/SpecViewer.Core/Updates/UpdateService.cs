using System.Text.RegularExpressions;

namespace SpecViewer.Core.Updates;

/// <summary>取得の対象 1 件（出典＋保存済みの状態）。</summary>
public sealed record UpdateTarget(
    string SourceId,
    string DocCode,
    string DocTitle,
    string Part,
    string Title,
    string? Url,
    DateTimeOffset? RecordedDate,
    SourceState? State)
{
    public bool Fetchable => !string.IsNullOrWhiteSpace(Url);

    public CheckStatus Status => State?.Status ?? (Fetchable ? CheckStatus.NotChecked : CheckStatus.NoUrl);
}

/// <summary>取得の進み具合。</summary>
public sealed record UpdateProgress(int Done, int Total, string Current);

/// <summary>MS Learn の最新内容を取ってきて、記録と突き合わせる。</summary>
public sealed class UpdateService(SpecLibrary library, UpdateStore store)
{
    /// <summary>同時に投げる本数。相手方に負荷をかけない範囲にする。</summary>
    public const int DefaultParallelism = 4;

    public SpecLibrary Library { get; } = library;
    public UpdateStore Store { get; } = store;

    /// <summary>出典一覧表の全出典を対象として並べる。</summary>
    public IReadOnlyList<UpdateTarget> BuildTargets()
    {
        var list = new List<UpdateTarget>();
        foreach (var doc in Library.Documents.Where(d => d.Kind == DocKind.SourceList))
        {
            foreach (var s in doc.Sources)
            {
                list.Add(new UpdateTarget(
                    s.Id, doc.Code, doc.Title, doc.Part, s.Title, s.Url,
                    LearnHtml.ParseRecordedDate(s.Updated), Store.State(s.Id)));
            }
        }
        return list;
    }

    /// <summary>対象をまとめて取得し、状態を更新して保存する。</summary>
    public async Task<CheckRun> RunAsync(
        IEnumerable<UpdateTarget> targets,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken ct = default,
        int parallelism = DefaultParallelism,
        LearnFetcher? fetcher = null)
    {
        var list = targets.Where(t => t.Fetchable).ToList();
        var run = new CheckRun { StartedAt = DateTimeOffset.Now, Targets = list.Count };

        var owned = fetcher is null;
        fetcher ??= new LearnFetcher();
        var done = 0;

        try
        {
            await Parallel.ForEachAsync(
                list,
                new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, parallelism), CancellationToken = ct },
                async (target, token) =>
                {
                    var doc = await fetcher.FetchAsync(target.Url!, token).ConfigureAwait(false);
                    lock (run)
                    {
                        var state = Apply(target, doc);
                        switch (state.Status)
                        {
                            case CheckStatus.DocumentUpdated:
                                run.Updated++;
                                run.UpdatedSourceIds.Add(target.SourceId);
                                break;
                            case CheckStatus.BodyChanged:
                                run.BodyChanged++;
                                run.UpdatedSourceIds.Add(target.SourceId);
                                break;
                            case CheckStatus.Failed:
                                run.Failed++;
                                break;
                        }
                        progress?.Report(new UpdateProgress(++done, list.Count, target.SourceId));
                    }
                }).ConfigureAwait(false);
        }
        finally
        {
            if (owned) fetcher.Dispose();
        }

        run.FinishedAt = DateTimeOffset.Now;
        Store.AddRun(run);
        Store.Save();
        return run;
    }

    /// <summary>取得結果を状態に写して保存用の本文も残す。</summary>
    public SourceState Apply(UpdateTarget target, LearnDocument doc)
    {
        var state = Store.State(target.SourceId) ?? new SourceState { SourceId = target.SourceId };
        state.DocCode = target.DocCode;
        state.Url = target.Url ?? string.Empty;
        state.RecordedDate = target.RecordedDate;
        state.CheckedAt = doc.FetchedAt;
        state.HttpStatus = doc.HttpStatus;
        state.Error = doc.Error;

        if (!doc.Ok)
        {
            state.Status = CheckStatus.Failed;
            Store.Put(state);
            return state;
        }

        if (doc.Title.Length > 0) state.Title = doc.Title;
        state.LearnDate = doc.EffectiveDate;
        state.LearnArticleDate = doc.ArticleDate;
        state.LearnUpdatedAt = doc.UpdatedAt;

        if (state.TextHash != doc.TextHash)
        {
            state.PreviousTextHash = state.TextHash;
            state.PreviousSnapshotFile = state.SnapshotFile;
            state.SnapshotFile = Store.WriteSnapshot(target.SourceId, doc.FetchedAt, doc.Text);
            state.TextHash = doc.TextHash;
            Store.TrimSnapshots(target.SourceId);
        }
        else if (state.SnapshotFile is null)
        {
            state.SnapshotFile = Store.WriteSnapshot(target.SourceId, doc.FetchedAt, doc.Text);
        }

        state.Status = Evaluate(state, doc);
        Store.Put(state);
        return state;
    }

    /// <summary>記録・前回取得・反映記録を見比べて状態を決める。</summary>
    public static CheckStatus Evaluate(SourceState state, LearnDocument doc)
    {
        if (!doc.Ok) return CheckStatus.Failed;

        var learn = doc.EffectiveDate;
        var noRecord = state.RecordedDate is null;
        var newerThanRecord = learn is not null && state.RecordedDate is not null && learn > state.RecordedDate;
        var bodyMoved = state.PreviousTextHash.Length > 0 && state.PreviousTextHash != doc.TextHash;

        if (!newerThanRecord && !bodyMoved && !noRecord) return CheckStatus.UpToDate;

        // 日付の記録が無い出典は、取得できた本文と記載を突き合わせるまで「記録なし」
        if (noRecord && !bodyMoved)
        {
            return state.AppliedHash.Length > 0 && state.AppliedHash == doc.TextHash
                ? CheckStatus.Applied
                : CheckStatus.NoRecord;
        }

        // 反映済みとして記録した時点から進んでいなければ「反映済み」のまま
        var appliedCoversDate = state.AppliedForDate is not null && learn is not null && learn <= state.AppliedForDate;
        var appliedCoversBody = state.AppliedHash.Length > 0 && state.AppliedHash == doc.TextHash;
        if ((newerThanRecord && appliedCoversDate && (!bodyMoved || appliedCoversBody))
            || (!newerThanRecord && bodyMoved && appliedCoversBody))
        {
            return CheckStatus.Applied;
        }

        return newerThanRecord ? CheckStatus.DocumentUpdated : CheckStatus.BodyChanged;
    }

    /// <summary>「反映済み」として記録する。</summary>
    public void MarkApplied(string sourceId, string note)
    {
        var state = Store.State(sourceId);
        if (state is null) return;
        state.AppliedAt = DateTimeOffset.Now;
        state.AppliedForDate = state.LearnDate;
        state.AppliedHash = state.TextHash;
        state.AppliedNote = note ?? string.Empty;
        state.Status = CheckStatus.Applied;
        Store.Put(state);
        Store.Save();
    }

    /// <summary>「反映済み」の記録を取り消す。</summary>
    public void ClearApplied(string sourceId)
    {
        var state = Store.State(sourceId);
        if (state is null) return;
        state.AppliedAt = null;
        state.AppliedForDate = null;
        state.AppliedHash = string.Empty;
        state.AppliedNote = string.Empty;
        state.Status = state.LearnDate is not null && state.RecordedDate is not null && state.LearnDate > state.RecordedDate
            ? CheckStatus.DocumentUpdated
            : CheckStatus.UpToDate;
        Store.Put(state);
        Store.Save();
    }

    /// <summary>この出典を根拠にしているパラメータ行。</summary>
    public IReadOnlyList<ParamRow> AffectedRows(string sourceId)
    {
        var rows = new List<ParamRow>();
        foreach (var sheet in Library.Sheets)
        {
            foreach (var row in sheet.Rows)
            {
                if (row.SourceIds.Contains(sourceId, StringComparer.OrdinalIgnoreCase)) rows.Add(row);
            }
        }
        return rows;
    }

    /// <summary>この出典を引用している章。</summary>
    public IReadOnlyList<(SpecDocument Doc, Chapter Chapter)> AffectedChapters(string sourceId)
    {
        // 後ろに数字やハイフンが続くものは別物（S-11 や SID の S-1-5-18 を拾わない）
        var pattern = new Regex($@"(?<![A-Za-z0-9]){Regex.Escape(sourceId)}(?![0-9-])", RegexOptions.IgnoreCase);
        var hits = new List<(SpecDocument, Chapter)>();
        foreach (var doc in Library.Documents.Where(d => d.Kind == DocKind.TechSpec))
        {
            foreach (var ch in doc.Chapters)
            {
                if (pattern.IsMatch(ch.PlainText)) hits.Add((doc, ch));
            }
        }
        return hits;
    }

    /// <summary>前回取得分と今回分の差分。</summary>
    public IReadOnlyList<DiffLine> Diff(string sourceId, int context = 1)
    {
        var state = Store.State(sourceId);
        if (state is null) return [];
        var before = Store.ReadSnapshot(state.PreviousSnapshotFile);
        var after = Store.ReadSnapshot(state.SnapshotFile);
        if (before is null || after is null) return [];
        return TextDiff.Compare(before, after, context);
    }
}
