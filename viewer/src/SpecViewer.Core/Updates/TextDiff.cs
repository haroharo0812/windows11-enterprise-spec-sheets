namespace SpecViewer.Core.Updates;

/// <summary>差分の行種別。</summary>
public enum DiffKind
{
    /// <summary>変化なし。</summary>
    Same,

    /// <summary>追加された行。</summary>
    Added,

    /// <summary>消えた行。</summary>
    Removed,
}

/// <summary>差分 1 行。</summary>
public sealed record DiffLine(DiffKind Kind, string Text);

/// <summary>取得した本文どうしの行単位の差分。</summary>
public static class TextDiff
{
    /// <summary>これを超える行数は総当たりが重いので、行の集合だけで比べる。</summary>
    public const int MaxLinesForLcs = 1500;

    /// <summary>変化した行だけを前後の文脈つきで返す。</summary>
    public static IReadOnlyList<DiffLine> Compare(string? before, string? after, int context = 1)
    {
        var a = Split(before);
        var b = Split(after);

        var all = a.Length > MaxLinesForLcs || b.Length > MaxLinesForLcs
            ? CompareBySet(a, b)
            : CompareByLcs(a, b);

        return Condense(all, context);
    }

    /// <summary>追加・削除の行数を数える。</summary>
    public static (int Added, int Removed) Count(IEnumerable<DiffLine> lines)
    {
        var added = 0;
        var removed = 0;
        foreach (var l in lines)
        {
            if (l.Kind == DiffKind.Added) added++;
            else if (l.Kind == DiffKind.Removed) removed++;
        }
        return (added, removed);
    }

    private static string[] Split(string? text) =>
        string.IsNullOrEmpty(text)
            ? []
            : text.Replace("\r\n", "\n").Split('\n');

    private static List<DiffLine> CompareByLcs(string[] a, string[] b)
    {
        var n = a.Length;
        var m = b.Length;
        var lcs = new int[n + 1, m + 1];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lcs[i, j] = a[i] == b[j]
                    ? lcs[i + 1, j + 1] + 1
                    : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            }
        }

        var result = new List<DiffLine>();
        int x = 0, y = 0;
        while (x < n && y < m)
        {
            if (a[x] == b[y])
            {
                result.Add(new DiffLine(DiffKind.Same, a[x]));
                x++;
                y++;
            }
            else if (lcs[x + 1, y] >= lcs[x, y + 1])
            {
                result.Add(new DiffLine(DiffKind.Removed, a[x++]));
            }
            else
            {
                result.Add(new DiffLine(DiffKind.Added, b[y++]));
            }
        }
        while (x < n) result.Add(new DiffLine(DiffKind.Removed, a[x++]));
        while (y < m) result.Add(new DiffLine(DiffKind.Added, b[y++]));
        return result;
    }

    private static List<DiffLine> CompareBySet(string[] a, string[] b)
    {
        var before = new HashSet<string>(a, StringComparer.Ordinal);
        var after = new HashSet<string>(b, StringComparer.Ordinal);
        var result = new List<DiffLine>();
        foreach (var line in a)
        {
            if (!after.Contains(line)) result.Add(new DiffLine(DiffKind.Removed, line));
        }
        foreach (var line in b)
        {
            if (!before.Contains(line)) result.Add(new DiffLine(DiffKind.Added, line));
        }
        return result;
    }

    /// <summary>変化のない行は前後 <paramref name="context"/> 行だけ残す。</summary>
    private static List<DiffLine> Condense(List<DiffLine> lines, int context)
    {
        if (context < 0) context = 0;
        var keep = new bool[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Kind == DiffKind.Same) continue;
            for (var j = Math.Max(0, i - context); j <= Math.Min(lines.Count - 1, i + context); j++)
            {
                keep[j] = true;
            }
        }

        var result = new List<DiffLine>();
        var skipping = false;
        for (var i = 0; i < lines.Count; i++)
        {
            if (keep[i])
            {
                if (skipping)
                {
                    result.Add(new DiffLine(DiffKind.Same, "…"));
                    skipping = false;
                }
                result.Add(lines[i]);
            }
            else
            {
                skipping = true;
            }
        }
        return result;
    }
}
