using System.Text.Json;

namespace SpecViewer.Core;

/// <summary>build フォルダーの JSON（HTML から抽出した中間データ）を読み込む。</summary>
public static class SpecLoader
{
    private sealed record DocSpec(string File, string Code, string Title, DocKind Kind, string Part);

    private static readonly DocSpec[] DocumentFiles =
    [
        new("spec_w11.json", "W11E-SPEC-2026-01", "第I編 Windows 11 Enterprise 技術仕様書", DocKind.TechSpec, Parts.Windows),
        new("src_w11.json", "W11E-SRC-2026-01", "別冊A Windows 11 Enterprise 出典一覧表", DocKind.SourceList, Parts.Windows),
        new("spec_reg.json", "REG-SPEC-2026-01", "第III編 Windows レジストリ 技術仕様書", DocKind.TechSpec, Parts.Registry),
        new("src_reg.json", "REG-SRC-2026-01", "別冊B Windows レジストリ 出典一覧表", DocKind.SourceList, Parts.Registry),
    ];

    private sealed record SheetSpec(string File, string Code, string Title, string Part);

    private static readonly SheetSpec[] SheetFiles =
    [
        new("param_w11.json", "W11E-PARAM-2026-01", "第II編 Windows 11 Enterprise パラメータシート", Parts.Windows),
        new("param_reg.json", "REG-PARAM-2026-01", "第IV編 Windows レジストリ パラメータシート", Parts.Registry),
    ];

    /// <summary>部の名称。</summary>
    public static class Parts
    {
        public const string Windows = "第I部　Windows 11 Enterprise";
        public const string Registry = "第II部　Windows レジストリ";
    }

    /// <summary>読み込みに必要なファイル名の一覧。</summary>
    public static IReadOnlyList<string> RequiredFiles =>
        [.. DocumentFiles.Select(d => d.File), .. SheetFiles.Select(s => s.File)];

    /// <summary>不足しているファイル名を返す。空なら読み込める。</summary>
    public static IReadOnlyList<string> MissingFiles(string dir) =>
        [.. RequiredFiles.Where(f => !File.Exists(Path.Combine(dir, f)))];

    /// <summary>既定のデータ位置を探す。exe と同じ場所の data、その上の build の順。</summary>
    public static string? FindDataDirectory(string startDirectory)
    {
        var candidates = new List<string>();
        var dir = new DirectoryInfo(startDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            candidates.Add(Path.Combine(dir.FullName, "data"));
            candidates.Add(Path.Combine(dir.FullName, "build"));
        }
        return candidates.FirstOrDefault(c => Directory.Exists(c) && MissingFiles(c).Count == 0);
    }

    /// <summary>指定フォルダーから調査結果を読み込む。</summary>
    public static SpecLibrary Load(string dir)
    {
        var missing = MissingFiles(dir);
        if (missing.Count > 0)
        {
            throw new FileNotFoundException(
                $"データファイルが見つかりません: {string.Join(", ", missing)}（フォルダー: {dir}）");
        }

        var docs = new List<SpecDocument>();
        foreach (var spec in DocumentFiles)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, spec.File)));
            var root = doc.RootElement;
            var blocks = ReadBlocks(root.GetProperty("blocks"));
            docs.Add(new SpecDocument
            {
                Code = spec.Code,
                Title = spec.Title,
                Kind = spec.Kind,
                Part = spec.Part,
                Meta = ReadMeta(root),
                Blocks = blocks,
                Chapters = SplitChapters(blocks),
                Sources = spec.Kind == DocKind.SourceList ? ExtractSources(blocks) : [],
            });
        }

        var sheets = new List<ParamSheet>();
        foreach (var spec in SheetFiles)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir, spec.File)));
            sheets.Add(ReadSheet(doc.RootElement, spec));
        }

        var overviewPath = Path.Combine(dir, "index.json");
        IReadOnlyList<Block> overview = [];
        if (File.Exists(overviewPath))
        {
            try
            {
                using var ov = JsonDocument.Parse(File.ReadAllText(overviewPath));
                overview = ReadBlocks(ov.RootElement.GetProperty("blocks"));
            }
            catch (JsonException)
            {
                overview = [];
            }
        }

        return new SpecLibrary
        {
            Documents = docs,
            Sheets = sheets,
            DataDirectory = dir,
            Overview = overview,
        };
    }

    // ---------- 共通 ----------

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? string.Empty) : string.Empty;

    private static bool Flag(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static IReadOnlyList<KeyValuePair<string, string>> ReadMeta(JsonElement root)
    {
        var list = new List<KeyValuePair<string, string>>();
        if (!root.TryGetProperty("meta", out var meta) || meta.ValueKind != JsonValueKind.Object) return list;
        if (meta.TryGetProperty("rows", out var rows) && rows.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in rows.EnumerateArray())
            {
                list.Add(new KeyValuePair<string, string>(Str(r, "k"), RunText.Flatten(ReadRuns(r, "runs"))));
            }
        }
        return list;
    }

    private static List<Run> ReadRuns(JsonElement parent, string name)
    {
        var runs = new List<Run>();
        if (!parent.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array) return runs;
        foreach (var r in arr.EnumerateArray())
        {
            if (Flag(r, "brk")) { runs.Add(Run.LineBreak); continue; }
            var text = Str(r, "t");
            if (text.Length == 0) continue;
            var badge = r.TryGetProperty("badge", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            var href = r.TryGetProperty("href", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
            runs.Add(new Run(text, Flag(r, "b"), Flag(r, "i"), Flag(r, "code"), badge, href));
        }
        return runs;
    }

    private static IReadOnlyList<Block> ReadBlocks(JsonElement arr)
    {
        var blocks = new List<Block>();
        foreach (var b in arr.EnumerateArray())
        {
            switch (Str(b, "type"))
            {
                case "h2": blocks.Add(new HeadingBlock(2, Str(b, "num"), Str(b, "text"), Str(b, "id"))); break;
                case "h3": blocks.Add(new HeadingBlock(3, Str(b, "num"), Str(b, "text"), Str(b, "id"))); break;
                case "h4": blocks.Add(new HeadingBlock(4, Str(b, "num"), Str(b, "text"), Str(b, "id"))); break;
                case "p": blocks.Add(new ParagraphBlock(ReadRuns(b, "runs"))); break;
                case "list":
                    {
                        var items = new List<IReadOnlyList<Run>>();
                        if (b.TryGetProperty("items", out var its) && its.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var it in its.EnumerateArray()) items.Add(ReadRunArray(it));
                        }
                        blocks.Add(new ListBlock(Flag(b, "ordered"), items));
                        break;
                    }
                case "callout":
                    blocks.Add(new CalloutBlock(Str(b, "kind"),
                        b.TryGetProperty("blocks", out var inner) ? ReadBlocks(inner) : []));
                    break;
                case "pre": blocks.Add(new PreBlock(Str(b, "text"))); break;
                case "table": blocks.Add(ReadTable(b)); break;
                case "toc":
                    {
                        var items = new List<string>();
                        if (b.TryGetProperty("items", out var its) && its.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var it in its.EnumerateArray()) items.Add(it.GetString() ?? string.Empty);
                        }
                        blocks.Add(new TocBlock(items));
                        break;
                    }
                case "footer": blocks.Add(new FooterBlock(ReadRuns(b, "runs"))); break;
            }
        }
        return blocks;
    }

    private static List<Run> ReadRunArray(JsonElement arr)
    {
        var runs = new List<Run>();
        if (arr.ValueKind != JsonValueKind.Array) return runs;
        foreach (var r in arr.EnumerateArray())
        {
            if (Flag(r, "brk")) { runs.Add(Run.LineBreak); continue; }
            var text = Str(r, "t");
            if (text.Length == 0) continue;
            var badge = r.TryGetProperty("badge", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            var href = r.TryGetProperty("href", out var h) && h.ValueKind == JsonValueKind.String ? h.GetString() : null;
            runs.Add(new Run(text, Flag(r, "b"), Flag(r, "i"), Flag(r, "code"), badge, href));
        }
        return runs;
    }

    private static TableBlock ReadTable(JsonElement b)
    {
        var cols = new List<int?>();
        if (b.TryGetProperty("cols", out var cs) && cs.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in cs.EnumerateArray())
                cols.Add(c.ValueKind == JsonValueKind.Number ? c.GetInt32() : null);
        }

        var header = new List<IReadOnlyList<TableCell>>();
        if (b.TryGetProperty("header", out var hs) && hs.ValueKind == JsonValueKind.Array)
        {
            foreach (var hr in hs.EnumerateArray())
            {
                var cells = new List<TableCell>();
                foreach (var hc in hr.EnumerateArray())
                {
                    cells.Add(new TableCell(ReadRuns(hc, "runs"),
                        hc.TryGetProperty("span", out var sp) && sp.ValueKind == JsonValueKind.Number ? sp.GetInt32() : 1));
                }
                header.Add(cells);
            }
        }

        var body = new List<TableRow>();
        if (b.TryGetProperty("body", out var bs) && bs.ValueKind == JsonValueKind.Array)
        {
            foreach (var row in bs.EnumerateArray())
            {
                var cells = new List<TableCell>();
                if (row.TryGetProperty("cells", out var cls) && cls.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in cls.EnumerateArray())
                    {
                        cells.Add(new TableCell(
                            ReadRuns(c, "runs"),
                            c.TryGetProperty("span", out var sp) && sp.ValueKind == JsonValueKind.Number ? sp.GetInt32() : 1,
                            Flag(c, "mono"),
                            Flag(c, "num")));
                    }
                }
                body.Add(new TableRow(Flag(row, "grp"), cells));
            }
        }

        return new TableBlock(cols, header, body);
    }

    private static IReadOnlyList<Chapter> SplitChapters(IReadOnlyList<Block> blocks)
    {
        var chapters = new List<Chapter>();
        HeadingBlock? current = null;
        var buffer = new List<Block>();

        void Flush()
        {
            if (current is null) return;
            chapters.Add(new Chapter
            {
                Number = current.Number,
                Title = current.Text,
                Anchor = current.Id,
                Blocks = buffer.ToArray(),
            });
        }

        foreach (var b in blocks)
        {
            if (b is HeadingBlock { Level: 2 } h)
            {
                Flush();
                current = h;
                buffer = [];
                continue;
            }
            if (current is not null) buffer.Add(b);
        }
        Flush();

        // 章番号が空（別冊など、見出し文字列に番号が入っている）なら通し番号を振る
        for (var i = 0; i < chapters.Count; i++)
        {
            if (chapters[i].Number.Length != 0) continue;
            var title = chapters[i].Title;
            var num = (i + 1).ToString();
            var stripped = StripLeadingNumber(title, out var found);
            chapters[i] = new Chapter
            {
                Number = found.Length > 0 ? found : num,
                Title = stripped,
                Anchor = chapters[i].Anchor,
                Blocks = chapters[i].Blocks,
            };
        }
        return chapters;
    }

    /// <summary>「1. 出典の採用方針」のように先頭に番号がある見出しから番号を切り出す。</summary>
    public static string StripLeadingNumber(string title, out string number)
    {
        number = string.Empty;
        var i = 0;
        while (i < title.Length && char.IsDigit(title[i])) i++;
        if (i == 0) return title;
        number = title[..i];
        if (i < title.Length && (title[i] == '.' || title[i] == '．')) i++;
        while (i < title.Length && (title[i] == ' ' || title[i] == '　')) i++;
        return title[i..];
    }

    private static IReadOnlyList<SourceEntry> ExtractSources(IReadOnlyList<Block> blocks)
    {
        var list = new List<SourceEntry>();
        foreach (var t in blocks.OfType<TableBlock>())
        {
            var head = t.HeaderTexts;
            if (head.Count < 5 || !head[0].StartsWith("ID", StringComparison.Ordinal)) continue;
            foreach (var row in t.Body)
            {
                if (row.IsGroup || row.Cells.Count < 5) continue;
                var url = row.Cells[4].Runs.FirstOrDefault(r => !string.IsNullOrEmpty(r.Href))?.Href;
                list.Add(new SourceEntry(
                    row.Cells[0].Text,
                    row.Cells[1].Text,
                    row.Cells[2].Text,
                    row.Cells[3].Text,
                    RunText.Flatten(row.Cells[4].Runs, "\n"),
                    url));
            }
        }
        return list;
    }

    private static ParamSheet ReadSheet(JsonElement root, SheetSpec spec)
    {
        var groups = new List<ParamGroup>();
        if (root.TryGetProperty("groups", out var gs) && gs.ValueKind == JsonValueKind.Array)
        {
            foreach (var g in gs.EnumerateArray())
            {
                groups.Add(new ParamGroup(Str(g, "code"), Str(g, "name"),
                    g.TryGetProperty("count", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0));
            }
        }

        var columns = new List<string>();
        if (root.TryGetProperty("head", out var hd) && hd.ValueKind == JsonValueKind.Array)
        {
            foreach (var h in hd.EnumerateArray()) columns.Add(h.GetString() ?? string.Empty);
        }

        var nameByCode = groups.ToDictionary(g => g.Code, g => g.Name, StringComparer.Ordinal);
        var confIdx = columns.IndexOf("確度");
        var srcIdx = columns.IndexOf("出典");

        var rows = new List<ParamRow>();
        if (root.TryGetProperty("rows", out var rs) && rs.ValueKind == JsonValueKind.Array)
        {
            foreach (var r in rs.EnumerateArray())
            {
                var values = new List<string>();
                if (r.TryGetProperty("cells", out var cells) && cells.ValueKind == JsonValueKind.Array)
                {
                    foreach (var c in cells.EnumerateArray())
                    {
                        var text = Str(c, "text");
                        if (text.Length == 0) text = RunText.Flatten(ReadRuns(c, "runs"));
                        values.Add(text);
                    }
                }
                while (values.Count < columns.Count) values.Add(string.Empty);

                var code = Str(r, "grp");
                rows.Add(new ParamRow
                {
                    GroupCode = code,
                    GroupName = nameByCode.TryGetValue(code, out var n) ? n : string.Empty,
                    Id = values.Count > 0 ? values[0] : string.Empty,
                    Values = values,
                    ConfidenceRaw = confIdx >= 0 && confIdx < values.Count ? values[confIdx] : string.Empty,
                    SourceRefs = srcIdx >= 0 && srcIdx < values.Count ? values[srcIdx] : string.Empty,
                });
            }
        }

        return new ParamSheet
        {
            Code = spec.Code,
            Title = spec.Title,
            Part = spec.Part,
            Meta = ReadMeta(root),
            Groups = groups,
            Columns = columns,
            Rows = rows,
        };
    }
}
