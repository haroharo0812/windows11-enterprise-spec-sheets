using SpecViewer.Core;

namespace SpecViewer.Tests;

/// <summary>ビューアーの画面遷移が依存している前提を固定する。</summary>
[Collection(SpecLibraryCollection.Name)]
public sealed class ViewNavigationTests(SpecLibraryFixture fixture)
{
    private SpecLibrary Library => fixture.Library;

    [Fact]
    public void 表紙の要点が読み込める()
    {
        // ホーム画面は index.json を任意で読む（無い配布形態でも動く）
        Assert.NotNull(Library.Overview);
        if (File.Exists(Path.Combine(Library.DataDirectory, "index.json")))
        {
            Assert.NotEmpty(Library.Overview);
            Assert.Contains(Library.Overview.OfType<TableBlock>(), t => t.Body.Count > 0);
        }
    }

    [Fact]
    public void すべてのパラメータ行の区分が区分定義に含まれる()
    {
        foreach (var sheet in Library.Sheets)
        {
            var codes = sheet.Groups.Select(g => g.Code).ToHashSet(StringComparer.Ordinal);
            foreach (var row in sheet.Rows)
            {
                Assert.True(codes.Contains(row.GroupCode),
                    $"{sheet.Code} の {row.Id} の区分 {row.GroupCode} が区分定義にない");
            }
        }
    }

    [Fact]
    public void 検索結果の位置から章を引き当てられる()
    {
        var hits = SearchEngine.Search(Library, "BitLocker")
            .Where(h => h.Kind == HitKind.Chapter)
            .ToList();
        Assert.NotEmpty(hits);

        foreach (var hit in hits)
        {
            var doc = Library.Document(hit.DocCode);
            Assert.NotNull(doc);
            Assert.Contains(doc!.Chapters, c => c.Display == hit.Location);
        }
    }

    [Fact]
    public void 検索結果の位置からパラメータ行を引き当てられる()
    {
        var hits = SearchEngine.Search(Library, "BitLocker")
            .Where(h => h.Kind == HitKind.Parameter)
            .ToList();
        Assert.NotEmpty(hits);

        foreach (var hit in hits)
        {
            var sheet = Library.Sheet(hit.DocCode);
            Assert.NotNull(sheet);
            Assert.Contains(sheet!.Rows, r => r.Id == hit.Location);
        }
    }

    [Fact]
    public void 検索結果の位置から出典を引き当てられる()
    {
        var hits = SearchEngine.Search(Library, "BitLocker")
            .Where(h => h.Kind == HitKind.Source)
            .ToList();
        Assert.NotEmpty(hits);

        foreach (var hit in hits)
        {
            var doc = Library.Document(hit.DocCode);
            Assert.NotNull(doc);
            Assert.Contains(doc!.Sources, s => s.Id == hit.Location);
        }
    }

    [Fact]
    public void パラメータの出典から対応する出典一覧へ辿れる()
    {
        // 画面では W11E-PARAM → W11E-SRC、REG-PARAM → REG-SRC へ飛ばしている
        var pairs = new[]
        {
            ("W11E-PARAM-2026-01", "W11E-SRC-2026-01"),
            ("REG-PARAM-2026-01", "REG-SRC-2026-01"),
        };

        foreach (var (sheetCode, srcCode) in pairs)
        {
            var sheet = Library.Sheet(sheetCode);
            var src = Library.Document(srcCode);
            Assert.NotNull(sheet);
            Assert.NotNull(src);

            var ids = src!.Sources.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            var withSource = sheet!.Rows.Where(r => r.SourceIds.Count > 0).ToList();
            Assert.NotEmpty(withSource);
            foreach (var row in withSource)
            {
                Assert.True(ids.Contains(row.SourceIds[0]),
                    $"{row.Id} の出典 {row.SourceIds[0]} が {srcCode} にない");
            }
        }
    }

    [Fact]
    public void 出典の参照箇所はURL表記から始まる()
    {
        // 画面ではこの重複を落として表示するため、前提が崩れたら気付けるようにする
        var doc = Library.Document("W11E-SRC-2026-01");
        Assert.NotNull(doc);

        var withUrl = doc!.Sources.Where(s => s.Url is not null).ToList();
        Assert.NotEmpty(withUrl);

        var matched = withUrl.Count(s =>
            s.Notes.StartsWith(s.Url!.Replace("https://", string.Empty), StringComparison.OrdinalIgnoreCase));
        Assert.True(matched > withUrl.Count / 2, $"URL 表記で始まる参照箇所が {matched}/{withUrl.Count} 件しかない");
    }

    [Fact]
    public void 要検証の行だけを取り出せる()
    {
        var filter = new ParamFilter(OnlyNeedsVerification: true);
        var total = 0;
        foreach (var sheet in Library.Sheets)
        {
            var rows = filter.Apply(sheet.Rows);
            Assert.All(rows, r => Assert.True(r.NeedsVerification));
            total += rows.Count;
        }
        // 第II編 2+27、第IV編 66+5
        Assert.Equal(100, total);
    }
}
