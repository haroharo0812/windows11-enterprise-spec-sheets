using System.Text;

namespace SpecViewer.Core;

/// <summary>Run 列を平文に落とすための補助。</summary>
public static class RunText
{
    /// <summary>Run 列を 1 本の文字列にする。改行 Run は空白に置き換える。</summary>
    public static string Flatten(IEnumerable<Run>? runs, string breakText = " ")
    {
        if (runs is null) return string.Empty;
        var sb = new StringBuilder();
        foreach (var r in runs)
        {
            if (r.IsBreak) sb.Append(breakText);
            else sb.Append(r.Text);
        }
        return Normalize(sb.ToString());
    }

    /// <summary>連続する空白を 1 つに詰め、前後を落とす。</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder(s.Length);
        var space = false;
        foreach (var ch in s)
        {
            if (ch is ' ' or '\t' or '\r' or '\n')
            {
                space = true;
                continue;
            }
            if (space && sb.Length > 0) sb.Append(' ');
            space = false;
            sb.Append(ch);
        }
        return sb.ToString();
    }
}

/// <summary>Block 列を平文に落とすための補助。</summary>
public static class BlockText
{
    /// <summary>ブロック列を検索用の平文にする。</summary>
    public static string Flatten(IEnumerable<Block> blocks)
    {
        var sb = new StringBuilder();
        Walk(blocks, sb);
        return sb.ToString();
    }

    private static void Walk(IEnumerable<Block> blocks, StringBuilder sb)
    {
        foreach (var b in blocks)
        {
            switch (b)
            {
                case HeadingBlock h:
                    Append(sb, h.Number.Length > 0 ? $"{h.Number} {h.Text}" : h.Text);
                    break;
                case ParagraphBlock p:
                    Append(sb, RunText.Flatten(p.Runs));
                    break;
                case ListBlock l:
                    foreach (var item in l.Items) Append(sb, RunText.Flatten(item));
                    break;
                case CalloutBlock c:
                    Walk(c.Blocks, sb);
                    break;
                case PreBlock pre:
                    Append(sb, pre.Text);
                    break;
                case TableBlock t:
                    foreach (var hr in t.Header)
                        Append(sb, string.Join(" ", hr.Select(x => x.Text)));
                    foreach (var row in t.Body)
                        Append(sb, string.Join(" ", row.Cells.Select(x => x.Text)));
                    break;
                case FooterBlock f:
                    Append(sb, RunText.Flatten(f.Runs));
                    break;
                case TocBlock:
                    break;
            }
        }
    }

    private static void Append(StringBuilder sb, string s)
    {
        if (s.Length == 0) return;
        if (sb.Length > 0) sb.Append('\n');
        sb.Append(s);
    }
}
