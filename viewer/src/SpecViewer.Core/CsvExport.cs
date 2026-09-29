using System.Text;

namespace SpecViewer.Core;

/// <summary>絞り込んだ結果を CSV に書き出す。</summary>
public static class CsvExport
{
    /// <summary>Excel が既定で開けるよう UTF-8（BOM 付き）で書く。</summary>
    public static Encoding DefaultEncoding { get; } = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    /// <summary>パラメータ行を CSV 文字列にする。</summary>
    public static string BuildParameterCsv(ParamSheet sheet, IEnumerable<ParamRow> rows)
    {
        var sb = new StringBuilder();
        AppendLine(sb, ["区分", "区分名", .. sheet.Columns]);
        foreach (var r in rows)
        {
            AppendLine(sb, [r.GroupCode, r.GroupName, .. r.Values]);
        }
        return sb.ToString();
    }

    /// <summary>出典を CSV 文字列にする。</summary>
    public static string BuildSourceCsv(IEnumerable<SourceEntry> sources)
    {
        var sb = new StringBuilder();
        AppendLine(sb, ["出典ID", "原題", "文書更新日", "取得方法", "URL", "主な参照箇所"]);
        foreach (var s in sources)
        {
            AppendLine(sb, [s.Id, s.Title, s.Updated, s.Method, s.Url ?? string.Empty, s.Notes]);
        }
        return sb.ToString();
    }

    /// <summary>検索結果を CSV 文字列にする。</summary>
    public static string BuildSearchCsv(IEnumerable<SearchHit> hits)
    {
        var sb = new StringBuilder();
        AppendLine(sb, ["種別", "文書", "位置", "見出し", "該当箇所"]);
        foreach (var h in hits)
        {
            AppendLine(sb, [h.KindLabel, h.DocTitle, h.Location, h.Title, h.Snippet]);
        }
        return sb.ToString();
    }

    private static void AppendLine(StringBuilder sb, IReadOnlyList<string> fields)
    {
        for (var i = 0; i < fields.Count; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(Escape(fields[i]));
        }
        sb.Append("\r\n");
    }

    /// <summary>カンマ・引用符・改行を含む値を CSV の規則で囲む。</summary>
    public static string Escape(string? value)
    {
        var v = (value ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
        var needsQuote = v.Contains(',') || v.Contains('"') || v.Contains('\n');
        if (!needsQuote) return v;
        return '"' + v.Replace("\"", "\"\"") + '"';
    }
}
