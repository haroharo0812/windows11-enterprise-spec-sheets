namespace SpecViewer.Core;

/// <summary>文書の種別。</summary>
public enum DocKind
{
    /// <summary>技術仕様書。</summary>
    TechSpec,

    /// <summary>パラメータシート。</summary>
    ParamSheet,

    /// <summary>出典一覧表。</summary>
    SourceList,
}

/// <summary>確度の区分。第II編・第IV編の「確度」列および本文のバッジに対応する。</summary>
public static class Confidence
{
    public const string Official = "公式";
    public const string Measured = "実機";
    public const string Estimated = "推測";
    public const string Unconfirmed = "未確認";
    public const string Other = "その他";

    /// <summary>集計で使う 4 区分。これ以外は <see cref="Other"/> に寄せる。</summary>
    public static readonly string[] Primary = [Official, Measured, Estimated, Unconfirmed];

    /// <summary>【】付きの表記や「実機確認」などのゆれを 4 区分＋その他に正規化する。</summary>
    public static string Normalize(string? raw)
    {
        var t = (raw ?? string.Empty).Trim().Trim('【', '】').Trim();
        if (t.Length == 0) return string.Empty;
        if (t.StartsWith(Official, StringComparison.Ordinal)) return Official;
        if (t.StartsWith(Measured, StringComparison.Ordinal)) return Measured;   // 実機／実機確認
        if (t.StartsWith(Estimated, StringComparison.Ordinal)) return Estimated;
        if (t.StartsWith(Unconfirmed, StringComparison.Ordinal)) return Unconfirmed;
        return Other;
    }

    /// <summary>「推測」「未確認」は設計の根拠に使えない区分。</summary>
    public static bool NeedsVerification(string? raw)
    {
        var n = Normalize(raw);
        return n == Estimated || n == Unconfirmed;
    }
}

/// <summary>文字列の一続き。太字・等幅・バッジ・リンクの別を持つ。</summary>
public sealed record Run(
    string Text,
    bool Bold = false,
    bool Italic = false,
    bool Code = false,
    string? Badge = null,
    string? Href = null,
    bool IsBreak = false)
{
    public static readonly Run LineBreak = new(string.Empty, IsBreak: true);
}

/// <summary>本文を構成するブロックの基底。</summary>
public abstract record Block;

/// <summary>見出し。<paramref name="Level"/> は 2=章、3=節、4=項。</summary>
public sealed record HeadingBlock(int Level, string Number, string Text, string Id) : Block;

/// <summary>段落。</summary>
public sealed record ParagraphBlock(IReadOnlyList<Run> Runs) : Block;

/// <summary>箇条書き。</summary>
public sealed record ListBlock(bool Ordered, IReadOnlyList<IReadOnlyList<Run>> Items) : Block;

/// <summary>注記・注意のボックス。<paramref name="Kind"/> は "note" または "warn"。</summary>
public sealed record CalloutBlock(string Kind, IReadOnlyList<Block> Blocks) : Block;

/// <summary>コード例などの整形済みテキスト。</summary>
public sealed record PreBlock(string Text) : Block;

/// <summary>表のセル。</summary>
public sealed record TableCell(IReadOnlyList<Run> Runs, int Span = 1, bool Mono = false, bool Numeric = false)
{
    public string Text => RunText.Flatten(Runs);
}

/// <summary>表の行。<paramref name="IsGroup"/> は区分見出し行。</summary>
public sealed record TableRow(bool IsGroup, IReadOnlyList<TableCell> Cells);

/// <summary>表。</summary>
public sealed record TableBlock(
    IReadOnlyList<int?> ColumnWidths,
    IReadOnlyList<IReadOnlyList<TableCell>> Header,
    IReadOnlyList<TableRow> Body) : Block
{
    public int ColumnCount =>
        Header.Count > 0 ? Header[^1].Sum(c => c.Span)
        : Body.Count > 0 ? Body[0].Cells.Sum(c => c.Span)
        : 0;

    public IReadOnlyList<string> HeaderTexts =>
        Header.Count > 0 ? [.. Header[^1].Select(c => c.Text)] : [];
}

/// <summary>目次ブロック（章題の一覧）。</summary>
public sealed record TocBlock(IReadOnlyList<string> Items) : Block;

/// <summary>文書末尾の注記。</summary>
public sealed record FooterBlock(IReadOnlyList<Run> Runs) : Block;

/// <summary>章（h2 とその次の h2 までのブロック）。</summary>
public sealed class Chapter
{
    public required string Number { get; init; }
    public required string Title { get; init; }
    public required string Anchor { get; init; }
    public required IReadOnlyList<Block> Blocks { get; init; }

    /// <summary>章配下の節（h3）の見出し。</summary>
    public IReadOnlyList<HeadingBlock> Sections =>
        [.. Blocks.OfType<HeadingBlock>().Where(h => h.Level == 3)];

    /// <summary>章配下の表。</summary>
    public IReadOnlyList<TableBlock> Tables => [.. Blocks.OfType<TableBlock>()];

    public string Display => Number.Length > 0 ? $"第{Number}章　{Title}" : Title;

    /// <summary>検索用の平文。</summary>
    public string PlainText => BlockText.Flatten(Blocks);
}

/// <summary>技術仕様書・出典一覧表のような叙述形式の文書。</summary>
public sealed class SpecDocument
{
    public required string Code { get; init; }
    public required string Title { get; init; }
    public required DocKind Kind { get; init; }
    public required string Part { get; init; }
    public required IReadOnlyList<KeyValuePair<string, string>> Meta { get; init; }
    public required IReadOnlyList<Block> Blocks { get; init; }
    public required IReadOnlyList<Chapter> Chapters { get; init; }

    /// <summary>出典一覧表に含まれる出典（ID 列を持つ表から抽出）。</summary>
    public IReadOnlyList<SourceEntry> Sources { get; init; } = [];
}

/// <summary>出典 1 件。</summary>
public sealed record SourceEntry(
    string Id,
    string Title,
    string Updated,
    string Method,
    string Notes,
    string? Url)
{
    /// <summary>本文未取得・要約応答など、原文を確認していない出典か。</summary>
    public bool IsSecondHand =>
        Method.Contains("検索結果", StringComparison.Ordinal) ||
        Method.Contains("要約", StringComparison.Ordinal) ||
        Method.Contains("未取得", StringComparison.Ordinal);
}

/// <summary>パラメータの区分。</summary>
public sealed record ParamGroup(string Code, string Name, int Count)
{
    public string Display => $"{Code}｜{Name}（{Count}）";
}

/// <summary>パラメータ 1 行。</summary>
public sealed class ParamRow
{
    public required string GroupCode { get; init; }
    public required string GroupName { get; init; }
    public required string Id { get; init; }
    public required IReadOnlyList<string> Values { get; init; }
    public required string ConfidenceRaw { get; init; }
    public required string SourceRefs { get; init; }

    public string Confidence => Core.Confidence.Normalize(ConfidenceRaw);
    public bool NeedsVerification => Core.Confidence.NeedsVerification(ConfidenceRaw);

    /// <summary>出典 ID を「S-01／S-04」のような表記から分解する。</summary>
    public IReadOnlyList<string> SourceIds =>
        [.. SourceRefs.Split(['／', '/', '・', ',', ' '], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .Where(s => s.Length > 2 && (s[0] is 'S' or 'R') && s[1] == '-')];

    public string PlainText => string.Join(" ", Values);
}

/// <summary>パラメータシート。</summary>
public sealed class ParamSheet
{
    public required string Code { get; init; }
    public required string Title { get; init; }
    public required string Part { get; init; }
    public required IReadOnlyList<KeyValuePair<string, string>> Meta { get; init; }
    public required IReadOnlyList<ParamGroup> Groups { get; init; }
    public required IReadOnlyList<string> Columns { get; init; }
    public required IReadOnlyList<ParamRow> Rows { get; init; }

    /// <summary>確度ごとの件数。</summary>
    public IReadOnlyDictionary<string, int> ConfidenceCounts()
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var k in Core.Confidence.Primary) d[k] = 0;
        d[Core.Confidence.Other] = 0;
        foreach (var r in Rows)
        {
            var c = r.Confidence;
            if (c.Length == 0) continue;
            d[c] = d.TryGetValue(c, out var n) ? n + 1 : 1;
        }
        return d;
    }
}

/// <summary>読み込んだ調査結果ひとまとめ。</summary>
public sealed class SpecLibrary
{
    public required IReadOnlyList<SpecDocument> Documents { get; init; }
    public required IReadOnlyList<ParamSheet> Sheets { get; init; }
    public required string DataDirectory { get; init; }

    /// <summary>表紙（index.html）から拾った要点。無ければ空。</summary>
    public IReadOnlyList<Block> Overview { get; init; } = [];

    public SpecDocument? Document(string code) =>
        Documents.FirstOrDefault(d => d.Code == code);

    public ParamSheet? Sheet(string code) =>
        Sheets.FirstOrDefault(s => s.Code == code);

    public int TotalChapters => Documents.Where(d => d.Kind == DocKind.TechSpec).Sum(d => d.Chapters.Count);
    public int TotalParameters => Sheets.Sum(s => s.Rows.Count);
    public int TotalSources => Documents.Sum(d => d.Sources.Count);
}
