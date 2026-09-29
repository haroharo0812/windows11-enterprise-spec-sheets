using System.Runtime.InteropServices;
using System.Windows.Forms;
using SpecViewer.Core;
using SpecViewer.Core.Updates;

namespace SpecViewer.App;

internal static class Program
{
    /// <summary>タスク スケジューラなどから画面を出さずに取得だけ行うときの引数。</summary>
    private const string CheckSwitch = "--check";

    /// <summary>起動時に調査結果（build\*.json）を読み込み、見つからなければ場所を尋ねる。
    /// <c>--check</c> を付けた場合は画面を出さず、MS Learn の取得だけを行って終了する。</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        var headless = args.Any(a => string.Equals(a, CheckSwitch, StringComparison.OrdinalIgnoreCase));
        var dataArg = args.FirstOrDefault(a => !a.StartsWith('-') && Directory.Exists(a));

        if (headless) return RunCheck(dataArg);

        ApplicationConfiguration.Initialize();

        var dir = dataArg ?? SpecLoader.FindDataDirectory(AppContext.BaseDirectory) ?? AskForDirectory();
        if (dir is null) return 1;

        SpecLibrary library;
        try
        {
            library = SpecLoader.Load(dir);
        }
        catch (Exception ex) when (ex is FileNotFoundException or System.Text.Json.JsonException)
        {
            MessageBox.Show(
                $"調査結果を読み込めませんでした。{Environment.NewLine}{Environment.NewLine}{ex.Message}",
                "読み込みエラー", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        Application.Run(new MainForm(library));
        return 0;
    }

    // ---------- 定期取得（画面なし） ----------

    /// <summary>MS Learn を取得して保管庫と記録に残す。戻り値はプロセスの終了コード。</summary>
    private static int RunCheck(string? dataDirectory)
    {
        AttachConsole(-1);   // タスク スケジューラ以外（コンソール）から実行したときは結果を見せる

        var dir = dataDirectory ?? SpecLoader.FindDataDirectory(AppContext.BaseDirectory);
        if (dir is null)
        {
            Log(UpdateStore.Default(), "データ（build\\*.json）が見つからないため取得しませんでした。");
            return 1;
        }

        try
        {
            var library = SpecLoader.Load(dir);
            var store = UpdateStore.Default();
            store.Load();
            var service = new UpdateService(library, store);

            var run = service.RunAsync(service.BuildTargets()).GetAwaiter().GetResult();

            var flagged = run.UpdatedSourceIds.Count > 0
                ? "　対象: " + string.Join("、", run.UpdatedSourceIds)
                : string.Empty;
            var line = $"取得 {run.Targets} 件／更新あり {run.Updated}／本文変更 {run.BodyChanged}／"
                       + $"失敗 {run.Failed}／所要 {(run.FinishedAt - run.StartedAt).TotalSeconds:0} 秒{flagged}";
            Log(store, line);
            Diagnostic($"done store={store.RootDirectory} : {line}");
            return 0;
        }
        catch (Exception ex)
        {
            Log(UpdateStore.Default(), $"取得に失敗しました：{ex.GetType().Name} {ex.Message}");
            Diagnostic($"error {ex.GetType().Name} {ex.Message}");
            return 1;
        }
    }

    /// <summary>保管庫と別に、exe の隣にも 1 行だけ残す。
    /// 保管庫への書き込み先が環境によって変わる（パッケージ アプリから起動すると
    /// %LOCALAPPDATA% が LocalCache へリダイレクトされる）ため、実際の保存先を確認できるようにする。</summary>
    private static void Diagnostic(string message)
    {
        try
        {
            File.AppendAllLines(Path.Combine(AppContext.BaseDirectory, "check-diagnostic.txt"),
                [$"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}　{message}"]);
        }
        catch (IOException)
        {
        }
    }

    /// <summary>保管庫の中に実行記録を残す（タスク スケジューラからでも後で読める）。</summary>
    private static void Log(UpdateStore store, string message)
    {
        var line = $"{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}　{message}";
        Console.WriteLine(line);
        try
        {
            Directory.CreateDirectory(store.RootDirectory);
            File.AppendAllLines(Path.Combine(store.RootDirectory, "check-log.txt"), [line]);
        }
        catch (IOException)
        {
            // 記録できなくても取得そのものは終わっているので黙って続ける
        }
    }

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int processId);

    // ---------- データの場所 ----------

    /// <summary>データの場所をユーザーに選ばせる。</summary>
    private static string? AskForDirectory()
    {
        MessageBox.Show(
            "調査結果のデータ（" + string.Join("、", SpecLoader.RequiredFiles) + "）が見つかりませんでした。"
            + Environment.NewLine + "次の画面で、これらのファイルがあるフォルダー（成果物フォルダーの build）を選んでください。",
            "データの場所", MessageBoxButtons.OK, MessageBoxIcon.Information);

        while (true)
        {
            using var dlg = new FolderBrowserDialog
            {
                Description = "spec_w11.json などがあるフォルダーを選択",
                UseDescriptionForTitle = true,
                ShowNewFolderButton = false,
            };
            if (dlg.ShowDialog() != DialogResult.OK) return null;

            var missing = SpecLoader.MissingFiles(dlg.SelectedPath);
            if (missing.Count == 0) return dlg.SelectedPath;

            var retry = MessageBox.Show(
                "選んだフォルダーには次のファイルがありません。" + Environment.NewLine
                + string.Join(Environment.NewLine, missing) + Environment.NewLine + Environment.NewLine
                + "選び直しますか？",
                "データの場所", MessageBoxButtons.RetryCancel, MessageBoxIcon.Warning);
            if (retry != DialogResult.Retry) return null;
        }
    }
}
