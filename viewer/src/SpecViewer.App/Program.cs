using System.Windows.Forms;
using SpecViewer.Core;

namespace SpecViewer.App;

internal static class Program
{
    /// <summary>起動時に調査結果（build\*.json）を読み込み、見つからなければ場所を尋ねる。</summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        var dir = args.Length > 0 && Directory.Exists(args[0])
            ? args[0]
            : SpecLoader.FindDataDirectory(AppContext.BaseDirectory) ?? AskForDirectory();

        if (dir is null) return;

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
            return;
        }

        Application.Run(new MainForm(library));
    }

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
