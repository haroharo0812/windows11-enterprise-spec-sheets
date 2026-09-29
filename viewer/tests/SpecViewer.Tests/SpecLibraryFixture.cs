using SpecViewer.Core;

namespace SpecViewer.Tests;

/// <summary>実データ（build フォルダーの JSON）を 1 回だけ読み込んで共有する。</summary>
public sealed class SpecLibraryFixture
{
    public SpecLibrary Library { get; }
    public string DataDirectory { get; }

    public SpecLibraryFixture()
    {
        var dir = SpecLoader.FindDataDirectory(AppContext.BaseDirectory)
            ?? throw new InvalidOperationException(
                $"データフォルダーが見つかりません（探索起点: {AppContext.BaseDirectory}）。");
        DataDirectory = dir;
        Library = SpecLoader.Load(dir);
    }
}

[CollectionDefinition(Name)]
public sealed class SpecLibraryCollection : ICollectionFixture<SpecLibraryFixture>
{
    public const string Name = "spec-library";
}
