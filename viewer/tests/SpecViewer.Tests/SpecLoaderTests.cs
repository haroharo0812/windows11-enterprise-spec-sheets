using SpecViewer.Core;

namespace SpecViewer.Tests;

[Collection(SpecLibraryCollection.Name)]
public sealed class SpecLoaderTests(SpecLibraryFixture fixture)
{
    private readonly SpecLibrary _lib = fixture.Library;

    [Fact]
    public void 文書が6本読み込める()
    {
        Assert.Equal(4, _lib.Documents.Count);
        Assert.Equal(2, _lib.Sheets.Count);
    }

    [Theory]
    [InlineData("W11E-SPEC-2026-01", 26)]
    [InlineData("REG-SPEC-2026-01", 26)]
    public void 技術仕様書は26章ある(string code, int expected)
    {
        var doc = _lib.Document(code);
        Assert.NotNull(doc);
        Assert.Equal(expected, doc!.Chapters.Count);
    }

    [Fact]
    public void 章番号と章題が取れる()
    {
        var doc = _lib.Document("W11E-SPEC-2026-01")!;
        Assert.Equal("1", doc.Chapters[0].Number);
        Assert.Equal("本書の範囲と前提", doc.Chapters[0].Title);
        Assert.Equal("第1章　本書の範囲と前提", doc.Chapters[0].Display);
        Assert.Equal("26", doc.Chapters[^1].Number);
    }

    [Fact]
    public void 別冊の見出しは先頭の番号が章番号になる()
    {
        var doc = _lib.Document("W11E-SRC-2026-01")!;
        Assert.Equal("1", doc.Chapters[0].Number);
        Assert.Equal("出典の採用方針", doc.Chapters[0].Title);
    }

    [Theory]
    [InlineData("W11E-PARAM-2026-01", 446, 18)]
    [InlineData("REG-PARAM-2026-01", 399, 18)]
    public void パラメータシートの行数と区分数が一致する(string code, int rows, int groups)
    {
        var sheet = _lib.Sheet(code);
        Assert.NotNull(sheet);
        Assert.Equal(rows, sheet!.Rows.Count);
        Assert.Equal(groups, sheet.Groups.Count);
    }

    [Fact]
    public void 区分ごとの件数が区分定義と一致する()
    {
        foreach (var sheet in _lib.Sheets)
        {
            foreach (var g in sheet.Groups)
            {
                var actual = sheet.Rows.Count(r => r.GroupCode == g.Code);
                Assert.Equal(g.Count, actual);
            }
        }
    }

    [Fact]
    public void パラメータの列構成が想定どおり()
    {
        var w11 = _lib.Sheet("W11E-PARAM-2026-01")!;
        Assert.Equal(["ID", "パラメータ", "既定値", "設定可能範囲・上限／内容", "単位", "適用スコープ", "確度", "出典"], w11.Columns);

        var reg = _lib.Sheet("REG-PARAM-2026-01")!;
        Assert.Contains("キー パス／対象", reg.Columns);
        Assert.Contains("確度", reg.Columns);
    }

    [Fact]
    public void 確度の内訳が仕様書の記載と一致する()
    {
        var reg = _lib.Sheet("REG-PARAM-2026-01")!.ConfidenceCounts();
        Assert.Equal(230, reg[Confidence.Official]);
        Assert.Equal(97, reg[Confidence.Measured]);
        Assert.Equal(66, reg[Confidence.Estimated]);
        Assert.Equal(5, reg[Confidence.Unconfirmed]);

        var w11 = _lib.Sheet("W11E-PARAM-2026-01")!.ConfidenceCounts();
        Assert.Equal(410, w11[Confidence.Official]);
        Assert.Equal(26, w11[Confidence.Measured]);
        Assert.Equal(2, w11[Confidence.Estimated]);
        Assert.Equal(6, w11[Confidence.Unconfirmed]);
    }

    [Fact]
    public void 確度の合計は行数に一致する()
    {
        foreach (var sheet in _lib.Sheets)
        {
            var counts = sheet.ConfidenceCounts();
            Assert.Equal(sheet.Rows.Count, counts.Values.Sum());
        }
    }

    [Theory]
    [InlineData("W11E-SRC-2026-01", 26)]
    [InlineData("REG-SRC-2026-01", 21)]
    public void 出典の件数が一致する(string code, int expected)
    {
        var doc = _lib.Document(code);
        Assert.NotNull(doc);
        Assert.Equal(expected, doc!.Sources.Count);
    }

    [Fact]
    public void 出典IDが重複しない()
    {
        foreach (var doc in _lib.Documents.Where(d => d.Kind == DocKind.SourceList))
        {
            var ids = doc.Sources.Select(s => s.Id).ToArray();
            Assert.Equal(ids.Length, ids.Distinct().Count());
        }
    }

    [Fact]
    public void 本文未取得の出典が明示されている()
    {
        // 2026-09-29 に S-02・S-14・S-15 の本文を取得したため、
        // 第I部で本文未取得のまま残るのは第三者報道の S-26 だけになった
        var w11 = _lib.Document("W11E-SRC-2026-01")!;
        var secondHand = w11.Sources.Where(s => s.IsSecondHand).Select(s => s.Id).ToArray();
        Assert.Equal(["S-26"], secondHand);

        // 第II部も R-15 の本文を取得したので、残るのは第三者情報の R-21 だけ
        var reg = _lib.Document("REG-SRC-2026-01")!;
        Assert.Equal(["R-21"], reg.Sources.Where(s => s.IsSecondHand).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void 出典のURLが取れている()
    {
        var doc = _lib.Document("W11E-SRC-2026-01")!;
        var withUrl = doc.Sources.Count(s => !string.IsNullOrEmpty(s.Url));
        Assert.True(withUrl >= 24, $"URL を持つ出典が少なすぎる: {withUrl}");
        var s01 = doc.Sources.First(s => s.Id == "S-01");
        Assert.StartsWith("https://learn.microsoft.com/", s01.Url);
    }

    [Fact]
    public void 章の本文にブロックが入っている()
    {
        var doc = _lib.Document("REG-SPEC-2026-01")!;
        var ch = doc.Chapters.First(c => c.Number == "11");
        Assert.NotEmpty(ch.Blocks);
        Assert.NotEmpty(ch.Tables);
        Assert.Contains("VirtualStore", ch.PlainText, StringComparison.Ordinal);
    }

    [Fact]
    public void コード例のブロックが読み込める()
    {
        var doc = _lib.Document("REG-SPEC-2026-01")!;
        var pre = doc.Blocks.OfType<PreBlock>().ToArray();
        Assert.Single(pre);
        Assert.Contains("reg flags", pre[0].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void 注記ブロックが読み込める()
    {
        var doc = _lib.Document("W11E-SPEC-2026-01")!;
        var callouts = doc.Blocks.OfType<CalloutBlock>().ToArray();
        Assert.NotEmpty(callouts);
        Assert.Contains(callouts, c => c.Kind == "warn");
        Assert.Contains(callouts, c => c.Kind == "note");
    }

    [Fact]
    public void 表のヘッダーと列数が取れる()
    {
        var doc = _lib.Document("W11E-SPEC-2026-01")!;
        var table = doc.Chapters.First(c => c.Number == "2").Tables[0];
        Assert.Equal(2, table.ColumnCount);
        Assert.Equal(["流通チャネル", "提供エディション"], table.HeaderTexts);
        Assert.Equal(3, table.Body.Count);
    }

    [Fact]
    public void 文書メタ情報が読める()
    {
        var doc = _lib.Document("W11E-SPEC-2026-01")!;
        Assert.Contains(doc.Meta, m => m.Key == "文書番号" && m.Value.Contains("W11E-SPEC-2026-01"));
    }

    [Fact]
    public void データフォルダーの不足検出が働く()
    {
        var empty = Path.Combine(Path.GetTempPath(), "specviewer-missing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(empty);
        try
        {
            Assert.Equal(SpecLoader.RequiredFiles.Count, SpecLoader.MissingFiles(empty).Count);
            Assert.Throws<FileNotFoundException>(() => SpecLoader.Load(empty));
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }

    [Fact]
    public void 集計値が文書全体で一致する()
    {
        Assert.Equal(52, _lib.TotalChapters);
        Assert.Equal(845, _lib.TotalParameters);
        Assert.Equal(47, _lib.TotalSources);
    }
}
