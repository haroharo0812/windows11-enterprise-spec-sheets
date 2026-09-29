using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace SpecViewer.Core.Updates;

/// <summary>MS Learn のページ HTML から、更新日と本文を取り出す。</summary>
public static class LearnHtml
{
    /// <summary>meta タグ・title・本文を読み取って 1 件にまとめる。</summary>
    public static LearnDocument Parse(string url, string html, DateTimeOffset fetchedAt, int httpStatus = 200)
    {
        var text = ExtractArticleText(html);
        return new LearnDocument
        {
            Url = url,
            FetchedAt = fetchedAt,
            HttpStatus = httpStatus,
            Title = ExtractTitle(html),
            ArticleDate = ParseDate(Meta(html, "ms.date")),
            UpdatedAt = ParseDate(Meta(html, "updated_at")),
            GitUrl = Meta(html, "original_content_git_url"),
            Text = text,
            TextHash = Hash(text),
        };
    }

    /// <summary>meta 要素の content を取り出す（属性の順序は問わない）。</summary>
    public static string? Meta(string html, string name)
    {
        var pattern = $"<meta[^>]*name\\s*=\\s*[\"']{Regex.Escape(name)}[\"'][^>]*>";
        var tag = Regex.Match(html, pattern, RegexOptions.IgnoreCase);
        if (!tag.Success)
        {
            // content が先に書かれている書き方にも備える
            pattern = $"<meta[^>]*content\\s*=\\s*[\"'][^\"']*[\"'][^>]*name\\s*=\\s*[\"']{Regex.Escape(name)}[\"'][^>]*>";
            tag = Regex.Match(html, pattern, RegexOptions.IgnoreCase);
            if (!tag.Success) return null;
        }

        var content = Regex.Match(tag.Value, "content\\s*=\\s*[\"']([^\"']*)[\"']", RegexOptions.IgnoreCase);
        return content.Success ? WebUtility.HtmlDecode(content.Groups[1].Value).Trim() : null;
    }

    /// <summary>title から「 | Microsoft Learn」を落とした見出しを返す。</summary>
    public static string ExtractTitle(string html)
    {
        var m = Regex.Match(html, "<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var raw = m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : Meta(html, "title") ?? string.Empty;
        raw = Regex.Replace(raw, @"\s+", " ").Trim();
        foreach (var suffix in new[] { " | Microsoft Learn", " - Microsoft Learn", " | Microsoft Docs" })
        {
            if (raw.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) raw = raw[..^suffix.Length];
        }
        return raw.Trim();
    }

    /// <summary>ISO 8601 も「09/22/2026」形式も受ける。</summary>
    public static DateTimeOffset? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var t = value.Trim();

        if (DateTimeOffset.TryParse(t, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var iso))
        {
            return iso;
        }

        string[] formats = ["MM/dd/yyyy", "M/d/yyyy", "yyyy/MM/dd", "yyyy-MM-dd"];
        if (DateTimeOffset.TryParseExact(t, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exact))
        {
            return exact;
        }
        return null;
    }

    /// <summary>出典一覧表の「2026-09-14（更新 2026-09-18）」から記事日付（先頭の日付）を取る。
    /// 括弧内は Learn の updated_at にあたるので、ms.date と突き合わせる相手は先頭の方。
    /// 最新の日付を採ると、記事日付が古いまま updated_at だけ動くページ（Win32 系）を
    /// いつまでも「変化なし」と判定してしまう。</summary>
    public static DateTimeOffset? ParseRecordedDate(string? recorded) =>
        RecordedDates(recorded) is { Count: > 0 } dates ? dates[0] : null;

    /// <summary>出典一覧表の括弧内（更新 …）の日付。無ければ null。</summary>
    public static DateTimeOffset? ParseRecordedUpdated(string? recorded)
    {
        var all = RecordedDates(recorded);
        return all.Count >= 2 ? all[^1] : null;
    }

    private static List<DateTimeOffset> RecordedDates(string? recorded)
    {
        var list = new List<DateTimeOffset>();
        if (string.IsNullOrWhiteSpace(recorded)) return list;
        foreach (Match m in Regex.Matches(recorded, @"(\d{4})[-/](\d{1,2})[-/](\d{1,2})"))
        {
            var d = ParseDate($"{m.Groups[1].Value}-{int.Parse(m.Groups[2].Value):00}-{int.Parse(m.Groups[3].Value):00}");
            if (d is not null) list.Add(d.Value);
        }
        return list;
    }

    /// <summary>&lt;main&gt;（無ければ全体）から本文の平文を取り出す。</summary>
    public static string ExtractArticleText(string html)
    {
        if (string.IsNullOrEmpty(html)) return string.Empty;

        var body = Slice(html, "<main", "</main>") ?? Slice(html, "<body", "</body>") ?? html;

        // 見出し（h1）より前は「英語で読む」「編集」などの定型なので落とす
        var h1 = Regex.Match(body, "<h1[ >]", RegexOptions.IgnoreCase);
        if (h1.Success) body = body[h1.Index..];

        var t = Regex.Replace(body, @"(?is)<(script|style|svg|nav|form|button|select|template)[^>]*>.*?</\1>", " ");
        t = Regex.Replace(t, @"(?is)<!--.*?-->", " ");
        t = Regex.Replace(t, @"(?i)<(br|/p|/li|/h[1-6]|/tr|/div|/section|/table)[^>]*>", "\n");
        t = Regex.Replace(t, @"(?i)<(td|th)[^>]*>", "\t");
        t = Regex.Replace(t, "(?s)<[^>]+>", " ");
        t = WebUtility.HtmlDecode(t);

        var lines = new List<string>();
        foreach (var raw in t.Replace("\r\n", "\n").Split('\n'))
        {
            var line = Regex.Replace(raw, @"[ \u00A0\t]+", " ").Trim();
            if (line.Length > 0) lines.Add(line);
        }
        return string.Join("\n", lines);
    }

    /// <summary>本文のハッシュ（SHA-256 の先頭 16 バイトを 16 進で）。</summary>
    public static string Hash(string text)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(text ?? string.Empty));
        return Convert.ToHexString(bytes.AsSpan(0, 16)).ToLowerInvariant();
    }

    private static string? Slice(string html, string startTag, string endTag)
    {
        var i = html.IndexOf(startTag, StringComparison.OrdinalIgnoreCase);
        if (i < 0) return null;
        var j = html.IndexOf(endTag, i, StringComparison.OrdinalIgnoreCase);
        return j < 0 ? html[i..] : html[i..j];
    }
}
