namespace SpecViewer.Core.Updates;

/// <summary>出典 1 件の照合結果。</summary>
public enum CheckStatus
{
    /// <summary>まだ取得していない。</summary>
    NotChecked,

    /// <summary>URL が無く照合できない（実機実測など）。</summary>
    NoUrl,

    /// <summary>取得に失敗した。</summary>
    Failed,

    /// <summary>記録時点の日付と同じで、本文にも変化がない。</summary>
    UpToDate,

    /// <summary>出典一覧表に日付の記録が無い（原文未取得のまま載せた出典）。
    /// 取得できた以上、記載を原文と突き合わせる必要がある。</summary>
    NoRecord,

    /// <summary>本文の更新日が記録より新しい。</summary>
    DocumentUpdated,

    /// <summary>更新日は同じだが本文が前回取得時と変わっている。</summary>
    BodyChanged,

    /// <summary>更新を確認し、成果物へ反映済みと記録した。</summary>
    Applied,
}

/// <summary>MS Learn から取得した 1 ページ分の内容。</summary>
public sealed record LearnDocument
{
    public required string Url { get; init; }
    public required DateTimeOffset FetchedAt { get; init; }

    /// <summary>HTTP の状態コード。取得できなければ 0。</summary>
    public int HttpStatus { get; init; }

    /// <summary>取得に失敗した理由。成功時は null。</summary>
    public string? Error { get; init; }

    public string Title { get; init; } = string.Empty;

    /// <summary>ページの「記事の日付」（meta ms.date）。</summary>
    public DateTimeOffset? ArticleDate { get; init; }

    /// <summary>最終更新日時（meta updated_at）。</summary>
    public DateTimeOffset? UpdatedAt { get; init; }

    /// <summary>原文（Markdown）の GitHub URL。私有リポジトリだと取得はできない。</summary>
    public string? GitUrl { get; init; }

    /// <summary>本文の平文。</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>本文のハッシュ（変化の検出に使う）。</summary>
    public string TextHash { get; init; } = string.Empty;

    public bool Ok => Error is null && HttpStatus is >= 200 and < 300;

    /// <summary>照合に使う日付は ms.date（Learn が「記事」として出している日付）。
    /// updated_at は表記ゆれの修正などでも動いてしまい、実測では 45 件中 41 件が
    /// 「更新あり」になってしまったため判定には使わない（参考として保持だけする）。</summary>
    public DateTimeOffset? EffectiveDate => ArticleDate ?? UpdatedAt;
}

/// <summary>保存しておく出典ごとの最新状態。</summary>
public sealed class SourceState
{
    public required string SourceId { get; set; }
    public string DocCode { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;

    /// <summary>成果物に記録されている文書更新日（出典一覧表の値）。</summary>
    public DateTimeOffset? RecordedDate { get; set; }

    /// <summary>MS Learn 側の更新日（ms.date と updated_at の新しい方）。</summary>
    public DateTimeOffset? LearnDate { get; set; }

    /// <summary>ページの記事日付（meta ms.date）。</summary>
    public DateTimeOffset? LearnArticleDate { get; set; }

    /// <summary>ページの最終更新日時（meta updated_at）。</summary>
    public DateTimeOffset? LearnUpdatedAt { get; set; }

    public DateTimeOffset? CheckedAt { get; set; }
    public int HttpStatus { get; set; }
    public string? Error { get; set; }
    public string TextHash { get; set; } = string.Empty;

    /// <summary>直前の取得時のハッシュ（本文変化の判定に使う）。</summary>
    public string PreviousTextHash { get; set; } = string.Empty;

    /// <summary>本文を保存したファイル名（updates\snapshots 配下）。</summary>
    public string? SnapshotFile { get; set; }

    public string? PreviousSnapshotFile { get; set; }

    public CheckStatus Status { get; set; } = CheckStatus.NotChecked;

    /// <summary>反映済みとして記録した日時と担当メモ。</summary>
    public DateTimeOffset? AppliedAt { get; set; }

    public string AppliedNote { get; set; } = string.Empty;

    /// <summary>反映済みと記録したときの MS Learn 側の更新日。</summary>
    public DateTimeOffset? AppliedForDate { get; set; }

    /// <summary>反映済みと記録したときの本文ハッシュ。</summary>
    public string AppliedHash { get; set; } = string.Empty;
}

/// <summary>取得 1 回分の記録。</summary>
public sealed class CheckRun
{
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }
    public int Targets { get; set; }
    public int Updated { get; set; }
    public int BodyChanged { get; set; }
    public int Failed { get; set; }
    public List<string> UpdatedSourceIds { get; set; } = [];
}
