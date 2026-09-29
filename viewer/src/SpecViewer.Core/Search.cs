using System.Text;

namespace SpecViewer.Core;

/// <summary>検索でヒットした対象の種別。</summary>
public enum HitKind
{
    /// <summary>技術仕様書の章。</summary>
    Chapter,

    /// <summary>パラメータ 1 行。</summary>
    Parameter,

    /// <summary>出典 1 件。</summary>
    Source,
}

/// <summary>検索結果 1 件。</summary>
public sealed record SearchHit(
    HitKind Kind,
    string DocCode,
    string DocTitle,
    string Location,
    string Title,
    string Snippet)
{
    public string KindLabel => Kind switch
    {
        HitKind.Chapter => "本文",
        HitKind.Parameter => "パラメータ",
        HitKind.Source => "出典",
        _ => string.Empty,
    };
}

/// <summary>パラメータ一覧の絞り込み条件。</summary>
public sealed record ParamFilter(
    string? GroupCode = null,
    string? Confidence = null,
    string? Keyword = null,
    bool OnlyNeedsVerification = false,
    string? SourceId = null)
{
    /// <summary>条件を適用する。</summary>
    public IReadOnlyList<ParamRow> Apply(IEnumerable<ParamRow> rows)
    {
        var terms = TextSearch.Terms(Keyword);
        var list = new List<ParamRow>();
        foreach (var r in rows)
        {
            if (!string.IsNullOrEmpty(GroupCode) && r.GroupCode != GroupCode) continue;
            if (!string.IsNullOrEmpty(Confidence) && r.Confidence != Confidence) continue;
            if (OnlyNeedsVerification && !r.NeedsVerification) continue;
            if (!string.IsNullOrEmpty(SourceId)
                && !r.SourceIds.Contains(SourceId, StringComparer.OrdinalIgnoreCase)) continue;
            if (terms.Count > 0 && !TextSearch.ContainsAll(r.PlainText, terms)) continue;
            list.Add(r);
        }
        return list;
    }
}

/// <summary>調査結果の全文検索。</summary>
public static class SearchEngine
{
    /// <summary>1 回の検索で返す最大件数。</summary>
    public const int MaxHits = 500;

    /// <summary>本文・パラメータ・出典を横断して検索する。</summary>
    public static IReadOnlyList<SearchHit> Search(SpecLibrary library, string? keyword)
    {
        var terms = TextSearch.Terms(keyword);
        var hits = new List<SearchHit>();
        if (terms.Count == 0) return hits;

        foreach (var doc in library.Documents)
        {
            foreach (var ch in doc.Chapters)
            {
                var text = ch.PlainText;
                if (!TextSearch.ContainsAll(text, terms)) continue;
                hits.Add(new SearchHit(
                    HitKind.Chapter, doc.Code, doc.Title,
                    ch.Display, ch.Title,
                    TextSearch.Snippet(text, terms[0])));
                if (hits.Count >= MaxHits) return hits;
            }

            foreach (var s in doc.Sources)
            {
                var text = $"{s.Id} {s.Title} {s.Updated} {s.Method} {s.Notes}";
                if (!TextSearch.ContainsAll(text, terms)) continue;
                hits.Add(new SearchHit(
                    HitKind.Source, doc.Code, doc.Title,
                    s.Id, s.Title,
                    TextSearch.Snippet(text, terms[0])));
                if (hits.Count >= MaxHits) return hits;
            }
        }

        foreach (var sheet in library.Sheets)
        {
            foreach (var r in sheet.Rows)
            {
                var text = r.PlainText;
                if (!TextSearch.ContainsAll(text, terms)) continue;
                var title = r.Values.Count > 1 ? r.Values[1] : r.Id;
                hits.Add(new SearchHit(
                    HitKind.Parameter, sheet.Code, sheet.Title,
                    r.Id, title,
                    TextSearch.Snippet(text, terms[0])));
                if (hits.Count >= MaxHits) return hits;
            }
        }

        return hits;
    }
}

/// <summary>検索語の分解と一致判定。</summary>
public static class TextSearch
{
    /// <summary>空白（半角・全角）で区切って検索語にする。</summary>
    public static IReadOnlyList<string> Terms(string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword)) return [];
        return [.. keyword.Split([' ', '　', '\t'], StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>すべての検索語を含むか（大文字小文字を区別しない）。</summary>
    public static bool ContainsAll(string text, IReadOnlyList<string> terms)
    {
        foreach (var t in terms)
        {
            if (text.IndexOf(t, StringComparison.OrdinalIgnoreCase) < 0) return false;
        }
        return true;
    }

    /// <summary>検索語の周辺を抜き出す。</summary>
    public static string Snippet(string text, string term, int around = 40)
    {
        var flat = RunText.Normalize(text.Replace('\n', ' '));
        var i = flat.IndexOf(term, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return flat.Length <= around * 2 ? flat : flat[..(around * 2)] + "…";
        var start = Math.Max(0, i - around);
        var len = Math.Min(flat.Length - start, term.Length + around * 2);
        var sb = new StringBuilder();
        if (start > 0) sb.Append('…');
        sb.Append(flat.AsSpan(start, len));
        if (start + len < flat.Length) sb.Append('…');
        return sb.ToString();
    }
}
