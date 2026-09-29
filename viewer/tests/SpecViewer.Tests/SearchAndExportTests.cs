using SpecViewer.Core;

namespace SpecViewer.Tests;

[Collection(SpecLibraryCollection.Name)]
public sealed class SearchAndExportTests(SpecLibraryFixture fixture)
{
    private readonly SpecLibrary _lib = fixture.Library;

    // ---------- 確度の正規化 ----------

    [Theory]
    [InlineData("公式", Confidence.Official)]
    [InlineData("【公式】", Confidence.Official)]
    [InlineData("実機", Confidence.Measured)]
    [InlineData("実機確認", Confidence.Measured)]
    [InlineData("推測", Confidence.Estimated)]
    [InlineData("未確認", Confidence.Unconfirmed)]
    [InlineData("照合", Confidence.Other)]
    [InlineData("集計", Confidence.Other)]
    [InlineData("", "")]
    public void 確度の表記ゆれを正規化する(string raw, string expected)
    {
        Assert.Equal(expected, Confidence.Normalize(raw));
    }

    [Theory]
    [InlineData("推測", true)]
    [InlineData("未確認", true)]
    [InlineData("公式", false)]
    [InlineData("実機", false)]
    public void 検証が必要な確度を判定できる(string raw, bool expected)
    {
        Assert.Equal(expected, Confidence.NeedsVerification(raw));
    }

    // ---------- 絞り込み ----------

    [Fact]
    public void 区分で絞り込める()
    {
        var sheet = _lib.Sheet("W11E-PARAM-2026-01")!;
        var rows = new ParamFilter(GroupCode: "HOT").Apply(sheet.Rows);
        Assert.Equal(27, rows.Count);
        Assert.All(rows, r => Assert.Equal("HOT", r.GroupCode));
    }

    [Fact]
    public void 確度で絞り込める()
    {
        var sheet = _lib.Sheet("REG-PARAM-2026-01")!;
        var rows = new ParamFilter(Confidence: Confidence.Estimated).Apply(sheet.Rows);
        Assert.Equal(66, rows.Count);
        Assert.All(rows, r => Assert.Equal(Confidence.Estimated, r.Confidence));
    }

    [Fact]
    public void 要検証だけに絞り込める()
    {
        var sheet = _lib.Sheet("REG-PARAM-2026-01")!;
        var rows = new ParamFilter(OnlyNeedsVerification: true).Apply(sheet.Rows);
        Assert.Equal(66 + 9, rows.Count);
    }

    [Fact]
    public void キーワードで絞り込める()
    {
        var sheet = _lib.Sheet("W11E-PARAM-2026-01")!;
        var rows = new ParamFilter(Keyword: "Hotpatch").Apply(sheet.Rows);
        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Contains("Hotpatch", r.PlainText, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void キーワードは空白区切りのAND条件になる()
    {
        var sheet = _lib.Sheet("REG-PARAM-2026-01")!;
        var both = new ParamFilter(Keyword: "Wow6432Node 共有").Apply(sheet.Rows);
        var one = new ParamFilter(Keyword: "Wow6432Node").Apply(sheet.Rows);
        Assert.True(both.Count > 0);
        Assert.True(both.Count <= one.Count);
        Assert.All(both, r =>
        {
            Assert.Contains("Wow6432Node", r.PlainText, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("共有", r.PlainText, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void 条件を組み合わせられる()
    {
        var sheet = _lib.Sheet("REG-PARAM-2026-01")!;
        var rows = new ParamFilter(GroupCode: "CTL", Confidence: Confidence.Measured).Apply(sheet.Rows);
        Assert.NotEmpty(rows);
        Assert.All(rows, r =>
        {
            Assert.Equal("CTL", r.GroupCode);
            Assert.Equal(Confidence.Measured, r.Confidence);
        });
    }

    [Fact]
    public void 条件なしなら全件返る()
    {
        var sheet = _lib.Sheet("W11E-PARAM-2026-01")!;
        Assert.Equal(sheet.Rows.Count, new ParamFilter().Apply(sheet.Rows).Count);
    }

    // ---------- 出典 ID ----------

    [Fact]
    public void 出典IDを分解できる()
    {
        var sheet = _lib.Sheet("W11E-PARAM-2026-01")!;
        var multi = sheet.Rows.First(r => r.SourceRefs.Contains('／'));
        Assert.True(multi.SourceIds.Count >= 2);
        Assert.All(multi.SourceIds, id => Assert.StartsWith("S-", id));
    }

    [Fact]
    public void 実機行は出典を持たない()
    {
        var sheet = _lib.Sheet("REG-PARAM-2026-01")!;
        var measured = sheet.Rows.Where(r => r.Confidence == Confidence.Measured).ToArray();
        Assert.NotEmpty(measured);
        Assert.All(measured, r => Assert.Empty(r.SourceIds));
    }

    [Fact]
    public void パラメータの出典IDは出典一覧に存在する()
    {
        var pairs = new[]
        {
            ("W11E-PARAM-2026-01", "W11E-SRC-2026-01"),
            ("REG-PARAM-2026-01", "REG-SRC-2026-01"),
        };
        foreach (var (sheetCode, srcCode) in pairs)
        {
            var known = _lib.Document(srcCode)!.Sources.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var row in _lib.Sheet(sheetCode)!.Rows)
            {
                foreach (var id in row.SourceIds)
                {
                    Assert.True(known.Contains(id), $"{sheetCode} の {row.Id} が未知の出典 {id} を参照している");
                }
            }
        }
    }

    // ---------- 全文検索 ----------

    [Fact]
    public void 空の検索語では何も返さない()
    {
        Assert.Empty(SearchEngine.Search(_lib, null));
        Assert.Empty(SearchEngine.Search(_lib, "   "));
    }

    [Fact]
    public void 本文とパラメータと出典を横断して検索する()
    {
        var hits = SearchEngine.Search(_lib, "Hotpatch");
        Assert.Contains(hits, h => h.Kind == HitKind.Chapter);
        Assert.Contains(hits, h => h.Kind == HitKind.Parameter);
        Assert.All(hits, h => Assert.False(string.IsNullOrWhiteSpace(h.Snippet)));
    }

    [Fact]
    public void 出典も検索対象になる()
    {
        var hits = SearchEngine.Search(_lib, "Registry Hives");
        Assert.Contains(hits, h => h.Kind == HitKind.Source && h.Location == "R-01");
    }

    [Fact]
    public void 検索結果には文書と位置が入る()
    {
        var hit = SearchEngine.Search(_lib, "PreventDeviceEncryption")
            .First(h => h.Kind == HitKind.Chapter);
        Assert.False(string.IsNullOrWhiteSpace(hit.DocTitle));
        Assert.StartsWith("第", hit.Location);
    }

    [Fact]
    public void 検索結果の上限を超えない()
    {
        var hits = SearchEngine.Search(_lib, "の");
        Assert.True(hits.Count <= SearchEngine.MaxHits);
    }

    [Theory]
    [InlineData("26H2")]
    [InlineData("ProductName")]
    [InlineData("LTSC")]
    public void 主要な語で必ずヒットする(string keyword)
    {
        Assert.NotEmpty(SearchEngine.Search(_lib, keyword));
    }

    [Fact]
    public void 抜き出した該当箇所に検索語が含まれる()
    {
        var snippet = TextSearch.Snippet("前後の文章がここにあり、目的の語はこのあたりに出てくる。さらに後ろにも文章が続く。", "目的の語");
        Assert.Contains("目的の語", snippet, StringComparison.Ordinal);
    }

    // ---------- CSV ----------

    [Fact]
    public void CSVの見出しと行数が一致する()
    {
        var sheet = _lib.Sheet("W11E-PARAM-2026-01")!;
        var rows = new ParamFilter(GroupCode: "EDI").Apply(sheet.Rows);
        var csv = CsvExport.BuildParameterCsv(sheet, rows);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(rows.Count + 1, lines.Length);
        Assert.StartsWith("区分,区分名,ID,", lines[0]);
    }

    [Theory]
    [InlineData("ふつうの値", "ふつうの値")]
    [InlineData("カンマ,入り", "\"カンマ,入り\"")]
    [InlineData("引用\"符", "\"引用\"\"符\"")]
    [InlineData("改行\r\nあり", "\"改行\nあり\"")]
    [InlineData(null, "")]
    public void CSVのエスケープが正しい(string? input, string expected)
    {
        Assert.Equal(expected, CsvExport.Escape(input));
    }

    [Fact]
    public void CSVは値にカンマを含んでも列がずれない()
    {
        var sheet = _lib.Sheet("REG-PARAM-2026-01")!;
        var csv = CsvExport.BuildParameterCsv(sheet, sheet.Rows.Take(20));
        foreach (var line in csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
        {
            Assert.Equal(sheet.Columns.Count + 2, CountFields(line));
        }
    }

    [Fact]
    public void 出典CSVを作れる()
    {
        var doc = _lib.Document("REG-SRC-2026-01")!;
        var csv = CsvExport.BuildSourceCsv(doc.Sources);
        var lines = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(doc.Sources.Count + 1, lines.Length);
    }

    [Fact]
    public void 検索結果CSVを作れる()
    {
        var hits = SearchEngine.Search(_lib, "Recall");
        var csv = CsvExport.BuildSearchCsv(hits);
        Assert.StartsWith("種別,文書,位置,見出し,該当箇所", csv);
    }

    /// <summary>引用符を考慮してフィールド数を数える。</summary>
    private static int CountFields(string line)
    {
        var count = 1;
        var inQuote = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '"')
            {
                if (inQuote && i + 1 < line.Length && line[i + 1] == '"') { i++; continue; }
                inQuote = !inQuote;
            }
            else if (c == ',' && !inQuote) count++;
        }
        return count;
    }
}
