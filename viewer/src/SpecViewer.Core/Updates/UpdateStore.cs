using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpecViewer.Core.Updates;

/// <summary>取得結果を JSON ファイルで残す保管庫。SQL Server は使わず、フォルダーごと持ち運べる形にする。</summary>
public sealed class UpdateStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        // 日本語をそのまま書くためエスケープを緩める
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>1 つの出典について残す本文の世代数。</summary>
    public const int KeepSnapshots = 3;

    public string RootDirectory { get; }
    public string StatePath => Path.Combine(RootDirectory, "sources.json");
    public string HistoryPath => Path.Combine(RootDirectory, "history.json");
    public string SnapshotDirectory => Path.Combine(RootDirectory, "snapshots");

    private readonly Dictionary<string, SourceState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<CheckRun> _history = [];

    public UpdateStore(string rootDirectory)
    {
        RootDirectory = rootDirectory;
    }

    /// <summary>既定の保存先（%LOCALAPPDATA%\SpecViewer\updates）。</summary>
    public static UpdateStore Default() => new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SpecViewer", "updates"));

    public IReadOnlyCollection<SourceState> States => _states.Values;
    public IReadOnlyList<CheckRun> History => _history;

    /// <summary>直近の取得。1 度も取得していなければ null。</summary>
    public CheckRun? LastRun => _history.Count > 0 ? _history[^1] : null;

    public SourceState? State(string sourceId) =>
        _states.TryGetValue(sourceId, out var s) ? s : null;

    public void Put(SourceState state) => _states[state.SourceId] = state;

    /// <summary>保存済みの内容を読む。無ければ空のまま。</summary>
    public void Load()
    {
        _states.Clear();
        _history.Clear();

        if (File.Exists(StatePath))
        {
            try
            {
                var list = JsonSerializer.Deserialize<List<SourceState>>(File.ReadAllText(StatePath), Json);
                foreach (var s in list ?? []) _states[s.SourceId] = s;
            }
            catch (JsonException)
            {
                // 壊れていたら取り直せばよいので、読めないものは捨てる
            }
        }

        if (File.Exists(HistoryPath))
        {
            try
            {
                var runs = JsonSerializer.Deserialize<List<CheckRun>>(File.ReadAllText(HistoryPath), Json);
                if (runs is not null) _history.AddRange(runs);
            }
            catch (JsonException)
            {
            }
        }
    }

    /// <summary>現在の内容を書き出す。</summary>
    public void Save()
    {
        Directory.CreateDirectory(RootDirectory);
        var ordered = _states.Values.OrderBy(s => s.DocCode, StringComparer.Ordinal)
                                    .ThenBy(s => s.SourceId, StringComparer.Ordinal)
                                    .ToList();
        File.WriteAllText(StatePath, JsonSerializer.Serialize(ordered, Json), new UTF8Encoding(false));
        File.WriteAllText(HistoryPath, JsonSerializer.Serialize(_history, Json), new UTF8Encoding(false));
    }

    public void AddRun(CheckRun run)
    {
        _history.Add(run);
        // 記録が際限なく増えないよう直近 200 回に留める
        if (_history.Count > 200) _history.RemoveRange(0, _history.Count - 200);
    }

    /// <summary>取得した本文をファイルに残し、ファイル名を返す。</summary>
    public string WriteSnapshot(string sourceId, DateTimeOffset at, string text)
    {
        Directory.CreateDirectory(SnapshotDirectory);
        var name = $"{Sanitize(sourceId)}_{at:yyyyMMdd_HHmmss}.txt";
        File.WriteAllText(Path.Combine(SnapshotDirectory, name), text, new UTF8Encoding(true));
        return name;
    }

    /// <summary>保存済みの本文を読む。</summary>
    public string? ReadSnapshot(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName)) return null;
        var path = Path.Combine(SnapshotDirectory, fileName);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>古い世代を消す（出典ごとに <see cref="KeepSnapshots"/> 件だけ残す）。</summary>
    public void TrimSnapshots(string sourceId)
    {
        if (!Directory.Exists(SnapshotDirectory)) return;
        var files = Directory.GetFiles(SnapshotDirectory, Sanitize(sourceId) + "_*.txt")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .Skip(KeepSnapshots)
            .ToList();
        foreach (var f in files)
        {
            try { File.Delete(f); } catch (IOException) { }
        }
    }

    private static string Sanitize(string name)
    {
        var chars = name.ToCharArray();
        var invalid = Path.GetInvalidFileNameChars();
        for (var i = 0; i < chars.Length; i++)
        {
            if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
        }
        return new string(chars);
    }
}
