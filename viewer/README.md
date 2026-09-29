# 調査結果ビューアー（SpecViewer）

Windows 11 Enterprise ／ Windows レジストリの調査結果（HTML・Word・Excel と同じ内容）を、
1 つの Windows フォーム アプリケーションから確認するためのツールです。

- 技術仕様書 2 編（各 26 章）の本文・表・注記をそのまま表示
- パラメータシート 2 編（442 行／396 行）を区分・確度・キーワードで絞り込み
- 出典一覧表 2 編（26 件／21 件）を一覧表示し、原文 URL を既定のブラウザーで開く
- 本文・パラメータ・出典を横断する全文検索（空白区切りの AND 条件）
- 「推測」「未確認」の行だけを 1 クリックで抜き出す

## 起動

- デスクトップのショートカット **「Windows11 調査結果ビューアー」**（`viewer\app\SpecViewer.exe` を指す）
- または `viewer\app\SpecViewer.exe` を直接実行
- 開発時は `start-viewer.cmd`（Debug ビルドを作って起動。初回は .NET 10 SDK が必要）

`app\` は `dotnet publish -c Release -o app` の出力です。ソースを直したときは同じコマンドで作り直します。

```
dotnet publish src\SpecViewer.App\SpecViewer.App.csproj -c Release -o app
```

データ（`..\build\*.json`）は実行ファイルの `data` フォルダーへ複製されます。
見つからない場合はフォルダー選択のダイアログが出ます。第 1 引数でフォルダーを直接渡すこともできます。

```
SpecViewer.exe "C:\...\windows11-enterprise-spec-sheets\build"
```

## 画面

| 画面 | 内容 |
| --- | --- |
| ホーム | 収録文書の一覧、章数・行数・出典数、確度の内訳（クリックでその確度だけを一覧表示）、表紙の「特に注意すべき確定事実」 |
| 技術仕様書 | 章単位の本文表示。前後の章への移動、章内の節へのジャンプ |
| パラメータシート | 区分・確度・キーワードでの絞り込み、選択行の詳細、表示中の CSV 出力 |
| 出典一覧表 | 出典の一覧と詳細、原文 URL を開く／コピー、原文未取得（検索結果・要約）だけの抽出 |
| 横断検索 | 本文・パラメータ・出典をまとめて検索し、ダブルクリックで該当箇所へ移動 |

画面の実物は [docs/screens](docs/screens) にあります。

## 確度の扱い

本アプリは調査時の確度区分をそのまま持ち回ります。

| 区分 | 意味 |
| --- | --- |
| 公式 | 出典一覧表の原文で確認した記述 |
| 実機 | 調査に使った端末（Windows 11 Pro 26300）で実測した値 |
| 推測 | 公開情報では確認できず、挙動や周辺情報から推定した内容 |
| 未確認 | 原文を取得できていない項目 |

「推測」「未確認」は設計・実装の根拠には使えません。一覧では確度セルに色を付け、
詳細欄にも注意書きを出します。ツールバーの「推測・未確認のみ」で該当行だけを抜き出せます
（第II編 29 行／第IV編 75 行、合計 104 行）。

## 構成

```
viewer/
  SpecViewer.slnx
  start-viewer.cmd
  app/                    発行済み（Release）。デスクトップのショートカットはここを指す
  src/SpecViewer.Core/    データ読み込み・検索・CSV 出力（UI 非依存）
  src/SpecViewer.App/     WinForms 本体（Views/ が 5 画面、Controls/ が描画部品、app.ico）
  tests/SpecViewer.Tests/ xUnit（72 件）
  build/make_icon.py      app.ico の生成（外部ライブラリなし。16〜256px の 8 サイズ）
  docs/screens/           実機の画面キャプチャ
```

アイコンを描き直すときは次で再生成し、ビルドし直します。

```
python build\make_icon.py src\SpecViewer.App\app.ico
```

データは HTML から抽出した中間 JSON（`..\build\*.json`）を読みます。
HTML を更新したときは `..\build\parse_html.py` を流し直せば、本アプリの表示も追従します。

## テスト

```
dotnet test tests\SpecViewer.Tests\SpecViewer.Tests.csproj
```

実データを読み込んで、章数・行数・区分ごとの件数・確度の内訳・出典 ID の整合
（パラメータが参照する出典 ID が出典一覧に実在すること）などを検証します。
