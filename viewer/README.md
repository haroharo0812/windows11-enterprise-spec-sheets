# 調査結果ビューアー（SpecViewer）

Windows 11 Enterprise ／ Windows レジストリの調査結果（HTML・Word・Excel と同じ内容）を、
1 つの Windows フォーム アプリケーションから確認するためのツールです。

- 技術仕様書 2 編（各 26 章）の本文・表・注記をそのまま表示
- パラメータシート 2 編（442 行／396 行）を区分・確度・キーワードで絞り込み
- 出典一覧表 2 編（26 件／21 件）を一覧表示し、原文 URL を既定のブラウザーで開く
- 本文・パラメータ・出典を横断する全文検索（空白区切りの AND 条件）
- 「推測」「未確認」の行だけを 1 クリックで抜き出す
- **MS Learn から出典の最新版を取得し、記録した更新日・前回の本文と突き合わせる**
- **タスク スケジューラで定期取得**（本機は毎日 09:00 に設定済み。更新があれば起動時に知らせる）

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
| 最新情報の取得 | 出典の URL を MS Learn から取得し、記録した更新日・前回取得した本文と突き合わせる（下記） |

画面の実物は [docs/screens](docs/screens) にあります。

## 最新情報の取得（MS Learn）

「最新情報の取得」画面の **［MS Learn から取得］** で、出典一覧表の全 47 件（URL を持つ 45 件）を
4 並列で取得します。実測で 45 件が約 30 秒です。取得するのは次の 3 つだけで、成果物そのものは書き換えません。

1. `meta name="ms.date"`（Learn が「記事」として出している日付）と `meta name="updated_at"`
2. ページ本文（`<main>` の見出し以降の平文）
3. `<title>`

判定は次のとおりです。

| 状態 | 意味 |
| --- | --- |
| 更新あり | MS Learn の記事日付が、出典一覧表に記録した更新日より新しい |
| 本文変更 | 日付は同じだが、前回取得した本文と中身が変わっている |
| 変化なし | 日付も本文も動いていない |
| 反映済み | その版を確認し、成果物へ反映したと記録した |
| 取得失敗 / URL なし | 取得できなかった／出典に URL がない（実機実測など） |

**`updated_at` は判定に使いません。** 表記の修正などでも動くため、実測では 45 件中 41 件が
「更新あり」になってしまいました（記事日付なら 3 件）。参考値として詳細欄には併記します。

更新が見つかったら、その出典を根拠にしているパラメータ行（［根拠にしている行を見る］でその場で絞り込み）と、
引用している章が分かります。**［チェックリスト(Markdown)］** で「どの章・どの行を見直すか」の一覧を書き出せます。
成果物へ反映したら ［反映済みとして記録］ でメモを残すと、その版までは「反映済み」として扱われ、
次に MS Learn 側が動いたときだけ再び「更新あり」に戻ります。

取得した内容は SQL Server ではなく JSON とテキストで残します（フォルダーごと持ち運べる形）。

### 定期取得（タスク スケジューラ）

画面を出さずに取得だけ行うモードがあります。

```
app\SpecViewer.exe --check
```

これを Windows のタスク スケジューラに登録するスクリプトを同梱しています（管理者権限は不要）。

```
powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Register -Daily -At 09:00      # 毎日 09:00（本機の設定）
powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Register -Weekday Friday -At 17:00
powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Register                       # 毎週 月曜 09:00
powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Status                         # 次回実行・直近の記録
powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -RunNow                         # 今すぐ 1 回
powershell -ExecutionPolicy Bypass -File schedule-check.ps1 -Unregister                     # 解除
```

タスク名は「SpecViewer 最新情報の取得」です。スリープなどで実行できなかった回は、
次にサインインした後に自動で実行されます（StartWhenAvailable）。ネットワークが無いときは実行しません。

実行結果は 1 回 1 行で `updates\check-log.txt` に残り、`app\check-diagnostic.txt` にも
保存先つきで記録されます。**更新が見つかった場合は、次にビューアーを起動したときに
ステータス バーと目次（「最新情報の取得（MS Learn）★n」）で知らせます。**

> 保存先は `%LOCALAPPDATA%` 配下です。パッケージ アプリ（ストア版アプリ）の中から起動したときだけ
> `…\Packages\<パッケージ名>\LocalCache\Local\SpecViewer\updates` へリダイレクトされ、
> タスク スケジューラで取得した結果とは別の場所になります。通常の起動（デスクトップのショートカット）では同じ場所です。

```
%LOCALAPPDATA%\SpecViewer\updates\
  sources.json              出典ごとの最新状態（記録の更新日・Learn の日付・ハッシュ・反映記録）
  history.json              取得の実行履歴
  snapshots\<出典ID>_<日時>.txt   取得した本文（出典ごとに 3 世代まで）
```

［保存先を開く］か、メニューの「ファイル > 取得した最新情報の保存先を開く」で開けます。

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
  schedule-check.ps1      定期取得の登録・解除・確認（タスク スケジューラ）
  app/                    発行済み（Release）。デスクトップのショートカットはここを指す
  src/SpecViewer.Core/    データ読み込み・検索・CSV 出力（UI 非依存）
    Updates/              MS Learn の取得・照合・差分・チェックリスト
  src/SpecViewer.App/     WinForms 本体（Views/ が 6 画面、Controls/ が描画部品、app.ico）
  tests/SpecViewer.Tests/ xUnit（112 件）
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
MS Learn まわりは通信せず、実物と同じ形の HTML とスタブの応答で
メタ情報の読み取り・日付の表記ゆれ・本文の抽出・差分・保管庫の読み書きを確認します。
