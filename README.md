# Windows 11 Enterprise / レジストリ 技術仕様書・パラメータシート

Windows 11 Enterprise 編とレジストリ編の 2 系統を、それぞれ技術仕様書・パラメータシート・出典一覧表の3 部構成でまとめた成果物です。Word 4 本と Excel 2 本も同梱しています。

## 収録ファイル

| ファイル | 形式 | 内容 |
| --- | --- | --- |
| `01_technical_spec.html` | HTML | 第I編 技術仕様書 — Windows 11 Enterprise |
| `02_parameter_sheet.html` | HTML | 第II編 パラメータシート — Windows 11 Enterprise |
| `03_source_list.html` | HTML | 別冊A 出典一覧表 — Windows 11 Enterprise |
| `04_registry_spec.html` | HTML | 第III編 レジストリ技術仕様書 — Windows レジストリ |
| `05_registry_parameter_sheet.html` | HTML | 第IV編 レジストリ パラメータシート — Windows レジストリ |
| `06_registry_source_list.html` | HTML | 別冊B レジストリ出典一覧表 — Windows レジストリ |
| `REG-PARAM-2026-01_Windowsレジストリ_パラメータシート.xlsx` | Excel | — |
| `REG-SPEC-2026-01_Windowsレジストリ_技術仕様書.docx` | Word | — |
| `REG-SRC-2026-01_Windowsレジストリ_出典一覧表.docx` | Word | — |
| `W11E-PARAM-2026-01_Windows11Enterprise_パラメータシート.xlsx` | Excel | — |
| `W11E-SPEC-2026-01_Windows11Enterprise_技術仕様書.docx` | Word | — |
| `W11E-SRC-2026-01_Windows11Enterprise_出典一覧表.docx` | Word | — |
| `index.html` | HTML | Windows 11 Enterprise 技術仕様書・パラメータシート／レジストリ技術仕様書・パラメータシート 一式 |
| `viewer/README.md` | Markdown | — |
| `viewer/docs/sample_出典更新チェックリスト.md` | Markdown | — |

## 同梱物

- **.csproj**（3 件）… `viewer/src/SpecViewer.App/SpecViewer.App.csproj`、`viewer/src/SpecViewer.Core/SpecViewer.Core.csproj`、`viewer/tests/SpecViewer.Tests/SpecViewer.Tests.csproj`
- **.dll**（2 件）… `viewer/app/SpecViewer.Core.dll`、`viewer/app/SpecViewer.dll`
- **.exe**（1 件）… `viewer/app/SpecViewer.exe`
- **.pdb**（2 件）… `viewer/app/SpecViewer.Core.pdb`、`viewer/app/SpecViewer.pdb`
- **.slnx**（1 件）… `viewer/SpecViewer.slnx`
- **.user**（1 件）… `viewer/src/SpecViewer.App/SpecViewer.App.csproj.user`
- **C#**（29 件）… `viewer/src/SpecViewer.App/Controls/DocumentPanel.cs`、`viewer/src/SpecViewer.App/Controls/RichText.cs`、`viewer/src/SpecViewer.App/Controls/TableGridFactory.cs`、`viewer/src/SpecViewer.App/MainForm.cs`、`viewer/src/SpecViewer.App/Program.cs` ほか 24 件
- **CSS**（1 件）… `assets/style.css`
- **JSON**（18 件）… `build/index.json`、`build/package-lock.json`、`build/package.json`、`build/param_reg.json`、`build/param_w11.json` ほか 13 件
- **JavaScript**（1 件）… `build/build_docx.js`
- **PowerShell**（3 件）… `build/pdf2png.ps1`、`build/word_finalize.ps1`、`viewer/schedule-check.ps1`
- **Python**（3 件）… `build/build_xlsx.py`、`build/parse_html.py`、`viewer/build/make_icon.py`
- **アイコン**（1 件）… `viewer/src/SpecViewer.App/app.ico`
- **テキスト**（1 件）… `viewer/app/check-diagnostic.txt`
- **バッチ**（1 件）… `viewer/start-viewer.cmd`
- **画像**（11 件）… `viewer/docs/screens/01_ホーム.png`、`viewer/docs/screens/02_技術仕様書.png`、`viewer/docs/screens/03_パラメータシート.png`、`viewer/docs/screens/04_推測未確認のみ.png`、`viewer/docs/screens/05_確度で絞り込み.png` ほか 6 件

## 補足

- Win11 編 26 章／パラメータ 442 行／出典 26 件、レジストリ編 26 章／パラメータ 396 行／出典 21 件。
- 生成・検証に使ったツール類（C#・Python）を同梱しています。

---

Microsoft の公式情報（Microsoft Learn など）を根拠にした資料です。記載は作成時点の内容のため、利用時は最新の公式ドキュメントで確認してください。
