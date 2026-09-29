# -*- coding: utf-8 -*-
"""SIer 仕様のパラメータシート（Excel）を生成する。"""
import io, json, os, re
from openpyxl import Workbook
from openpyxl.styles import Font, PatternFill, Alignment, Border, Side
from openpyxl.utils import get_column_letter
from openpyxl.worksheet.table import Table, TableStyleInfo
from openpyxl.formatting.rule import FormulaRule
from openpyxl.comments import Comment

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = r"C:\Users\HideoA\Desktop\Calude\windows11-enterprise-spec-sheets"

JP = "Yu Gothic"
MONO = "Consolas"
ACCENT = "1F4E79"
ACCENT_LT = "DCE6F1"
GREY = "F2F5F9"
LINE = "BFC9D4"

THIN = Side(style="thin", color=LINE)
BORDER = Border(left=THIN, right=THIN, top=THIN, bottom=THIN)

CONF_COLOR = {
    "公式": "1F6B3B", "実機": "1C4F7C", "推測": "5A3183",
    "未確認": "7A5A12", "集計": "1C4F7C", "文書構造": "1C4F7C", "照合": "1C4F7C",
}
CONF_ORDER = ["公式", "実機", "推測", "未確認", "その他"]


def rtext(runs):
    """run 配列を Excel 用のプレーン文字列にする（バッジは【】で残す）。"""
    out = []
    for r in runs or []:
        if r.get("brk"):
            out.append(" / ")
            continue
        t = r.get("t") or ""
        if r.get("badge"):
            out.append(t)          # 既に【】付き
        else:
            out.append(t)
    s = "".join(out)
    s = re.sub(r"\s+", " ", s).strip()
    return s


def conf_of(text):
    t = (text or "").strip().strip("【】")
    return t if t in CONF_COLOR else ("その他" if t else "")


def style_header(ws, row, ncol, height=34):
    ws.row_dimensions[row].height = height
    for c in range(1, ncol + 1):
        cell = ws.cell(row=row, column=c)
        cell.font = Font(name=JP, size=9.5, bold=True, color="FFFFFF")
        cell.fill = PatternFill("solid", fgColor=ACCENT)
        cell.alignment = Alignment(horizontal="center", vertical="center", wrap_text=True)
        cell.border = BORDER


def title_block(ws, title, subtitle, docno):
    ws["A1"] = title
    ws["A1"].font = Font(name=JP, size=16, bold=True, color=ACCENT)
    ws["A2"] = subtitle
    ws["A2"].font = Font(name=JP, size=10, color="44556A")
    ws["A3"] = docno
    ws["A3"].font = Font(name=JP, size=10, bold=True)


def build_cover(wb, cfg, meta_rows, ngroups, nrows):
    ws = wb.create_sheet("表紙")
    ws.sheet_view.showGridLines = False
    ws.column_dimensions["A"].width = 3
    ws.column_dimensions["B"].width = 22
    ws.column_dimensions["C"].width = 96

    ws["B2"] = cfg["classification"]
    ws["B2"].font = Font(name=JP, size=10, bold=True, color="8F2B2B")

    ws["B4"] = cfg["series"]
    ws["B4"].font = Font(name=JP, size=10, color="44556A")
    ws["B5"] = cfg["title"]
    ws["B5"].font = Font(name=JP, size=22, bold=True, color=ACCENT)
    ws.row_dimensions[5].height = 32
    ws["B6"] = cfg["subtitle"]
    ws["B6"].font = Font(name=JP, size=11, color="44556A")
    ws["B7"] = "%s　第 %s 版" % (cfg["docNo"], cfg["rev"])
    ws["B7"].font = Font(name=JP, size=12, bold=True)

    rows = list(cfg["coverRows"])
    rows.append(("収録件数", "%d 区分・%d パラメータ" % (ngroups, nrows)))
    r = 9
    ws.cell(row=r, column=2, value="項目").font = Font(name=JP, size=10, bold=True, color="FFFFFF")
    ws.cell(row=r, column=3, value="内容").font = Font(name=JP, size=10, bold=True, color="FFFFFF")
    for c in (2, 3):
        ws.cell(row=r, column=c).fill = PatternFill("solid", fgColor=ACCENT)
        ws.cell(row=r, column=c).alignment = Alignment(horizontal="center", vertical="center")
        ws.cell(row=r, column=c).border = BORDER
    r += 1
    for k, v in rows:
        a = ws.cell(row=r, column=2, value=k)
        b = ws.cell(row=r, column=3, value=v)
        a.font = Font(name=JP, size=10, bold=True)
        a.fill = PatternFill("solid", fgColor=GREY)
        a.alignment = Alignment(vertical="top")
        b.font = Font(name=JP, size=10)
        b.alignment = Alignment(vertical="top", wrap_text=True)
        a.border = BORDER
        b.border = BORDER
        ws.row_dimensions[r].height = max(16, 14 * (1 + len(v) // 60))
        r += 1

    r += 1
    ws.cell(row=r, column=2, value="シート構成").font = Font(name=JP, size=11, bold=True, color=ACCENT)
    r += 1
    for name, desc in cfg["sheets"]:
        ws.cell(row=r, column=2, value=name).font = Font(name=JP, size=10, bold=True)
        c = ws.cell(row=r, column=3, value=desc)
        c.font = Font(name=JP, size=10)
        c.alignment = Alignment(vertical="top", wrap_text=True)
        r += 1
    return ws


def build_legend(wb, cfg, headers, headdesc):
    ws = wb.create_sheet("凡例・使い方")
    ws.sheet_view.showGridLines = False
    ws.column_dimensions["A"].width = 3
    ws.column_dimensions["B"].width = 20
    ws.column_dimensions["C"].width = 100

    r = 2
    ws.cell(row=r, column=2, value="1. 確度の三区分").font = Font(name=JP, size=12, bold=True, color=ACCENT)
    r += 2
    ws.cell(row=r, column=2, value="表記").font = Font(name=JP, size=10, bold=True, color="FFFFFF")
    ws.cell(row=r, column=3, value="意味と取り扱い").font = Font(name=JP, size=10, bold=True, color="FFFFFF")
    for c in (2, 3):
        ws.cell(row=r, column=c).fill = PatternFill("solid", fgColor=ACCENT)
        ws.cell(row=r, column=c).border = BORDER
        ws.cell(row=r, column=c).alignment = Alignment(horizontal="center")
    r += 1
    for label, desc in [
        ("公式", "Microsoft 公式文書に原文の記載があるもの。「出典」列の ID を別冊の出典一覧表で引くと一次情報に到達できる。"),
        ("実機", "本機（Windows 11 Pro 26H2 / 10.0.26300.9457）で実際に読み取った値。出典 ID は付かない（「—」）。本機 1 台の観測であり、エディション・バージョン・適用ポリシー・OEM 設定により異なりうる。"),
        ("推測", "公式文書に記載がなく、実測でも確定できないため、動作・命名規則・周辺文書からの推論で記述したもの。設計・実装の根拠には使用しないこと。"),
        ("未確認", "公式ページの原文を取得できていない（要約応答・検索結果のみ、または URL が 404）。設計・実装の前に必ず原文を確認すること。"),
    ]:
        a = ws.cell(row=r, column=2, value=label)
        a.font = Font(name=JP, size=10, bold=True, color=CONF_COLOR.get(label, "16202C"))
        a.alignment = Alignment(horizontal="center", vertical="center")
        a.border = BORDER
        b = ws.cell(row=r, column=3, value=desc)
        b.font = Font(name=JP, size=10)
        b.alignment = Alignment(vertical="top", wrap_text=True)
        b.border = BORDER
        ws.row_dimensions[r].height = max(16, 13 * (1 + len(desc) // 70))
        r += 1

    r += 2
    ws.cell(row=r, column=2, value="2. 列の意味").font = Font(name=JP, size=12, bold=True, color=ACCENT)
    r += 2
    ws.cell(row=r, column=2, value="列").font = Font(name=JP, size=10, bold=True, color="FFFFFF")
    ws.cell(row=r, column=3, value="内容").font = Font(name=JP, size=10, bold=True, color="FFFFFF")
    for c in (2, 3):
        ws.cell(row=r, column=c).fill = PatternFill("solid", fgColor=ACCENT)
        ws.cell(row=r, column=c).border = BORDER
        ws.cell(row=r, column=c).alignment = Alignment(horizontal="center")
    r += 1
    for h, d in zip(headers, headdesc):
        a = ws.cell(row=r, column=2, value=h)
        a.font = Font(name=JP, size=10, bold=True)
        a.fill = PatternFill("solid", fgColor=GREY)
        a.alignment = Alignment(vertical="top")
        a.border = BORDER
        b = ws.cell(row=r, column=3, value=d)
        b.font = Font(name=JP, size=10)
        b.alignment = Alignment(vertical="top", wrap_text=True)
        b.border = BORDER
        ws.row_dimensions[r].height = max(16, 13 * (1 + len(d) // 70))
        r += 1

    r += 2
    ws.cell(row=r, column=2, value="3. 使い方").font = Font(name=JP, size=12, bold=True, color=ACCENT)
    r += 2
    for i, t in enumerate(cfg["howto"], 1):
        ws.cell(row=r, column=2, value="(%d)" % i).font = Font(name=JP, size=10, bold=True)
        c = ws.cell(row=r, column=3, value=t)
        c.font = Font(name=JP, size=10)
        c.alignment = Alignment(vertical="top", wrap_text=True)
        ws.row_dimensions[r].height = max(16, 13 * (1 + len(t) // 70))
        r += 1

    r += 2
    ws.cell(row=r, column=2, value="4. 注意事項").font = Font(name=JP, size=12, bold=True, color="8F2B2B")
    r += 2
    for t in cfg["notes"]:
        c = ws.cell(row=r, column=3, value="・" + t)
        c.font = Font(name=JP, size=10)
        c.alignment = Alignment(vertical="top", wrap_text=True)
        ws.row_dimensions[r].height = max(16, 13 * (1 + len(t) // 70))
        r += 1
    return ws


def build_data(wb, cfg, groups, headers, rows, widths):
    ws = wb.create_sheet("パラメータ一覧")
    gname = {g["code"]: g["name"] for g in groups}
    ncol = len(headers)

    for i, h in enumerate(headers, 1):
        ws.cell(row=1, column=i, value=h)
    style_header(ws, 1, ncol)

    conf_idx = headers.index("確度") + 1
    r = 2
    for row in rows:
        vals = [row["grp"], gname.get(row["grp"], "")] + [rtext(c["runs"]) for c in row["cells"]]
        vals = vals[:ncol] + [""] * max(0, ncol - len(vals))
        # 確度列はフィルター・集計で扱えるよう【】を外した素の値にする
        vals[conf_idx - 1] = (vals[conf_idx - 1] or "").strip().strip("【】")
        for i, v in enumerate(vals, 1):
            cell = ws.cell(row=r, column=i, value=v)
            mono = headers[i - 1] in cfg["monoCols"]
            cell.font = Font(name=MONO if mono else JP, size=9)
            cell.alignment = Alignment(vertical="top", wrap_text=True)
            cell.border = BORDER
        c = ws.cell(row=r, column=conf_idx)
        cv = conf_of(c.value)
        c.font = Font(name=JP, size=9, bold=True, color=CONF_COLOR.get(cv, "16202C"))
        c.alignment = Alignment(horizontal="center", vertical="center")
        r += 1
    last = r - 1

    for i, w in enumerate(widths, 1):
        ws.column_dimensions[get_column_letter(i)].width = w
    ws.freeze_panes = "D2"
    ws.auto_filter.ref = "A1:%s%d" % (get_column_letter(ncol), last)

    # 区分ごとに淡い塗り分け（読み取り補助）
    shade = False
    prev = None
    fill = PatternFill("solid", fgColor="F7F9FC")
    for rr in range(2, last + 1):
        g = ws.cell(row=rr, column=1).value
        if g != prev:
            shade = not shade
            prev = g
        if shade:
            for cc in range(1, ncol + 1):
                ws.cell(row=rr, column=cc).fill = fill

    ws.print_title_rows = "1:1"
    ws.page_setup.orientation = "landscape"
    ws.page_setup.paperSize = ws.PAPERSIZE_A3
    ws.page_setup.fitToWidth = 1
    ws.page_setup.fitToHeight = 0
    ws.sheet_properties.pageSetUpPr.fitToPage = True
    ws.oddHeader.left.text = cfg["title"]
    ws.oddHeader.right.text = cfg["docNo"]
    ws.oddFooter.left.text = cfg["classification"]
    ws.oddFooter.center.text = "&P / &N"
    ws.oddFooter.right.text = "作成日 2026-09-19"
    return ws, last


def build_summary(wb, cfg, groups, last_row, conf_col_letter, grp_col_letter):
    ws = wb.create_sheet("区分別集計")
    ws.sheet_view.showGridLines = False
    ws.column_dimensions["A"].width = 3
    ws.column_dimensions["B"].width = 10
    ws.column_dimensions["C"].width = 34
    for col in "DEFGHI":
        ws.column_dimensions[col].width = 11

    ws["B2"] = "区分別・確度別 件数集計"
    ws["B2"].font = Font(name=JP, size=13, bold=True, color=ACCENT)
    ws["B3"] = "件数はすべて「パラメータ一覧」シートを参照する COUNTIF／COUNTIFS 数式で算出している（固定値は入れていない）。"
    ws["B3"].font = Font(name=JP, size=9, color="44556A")

    head = ["区分", "区分名", "件数", "公式", "実機", "推測", "未確認", "その他"]
    hr = 5
    for i, h in enumerate(head, 2):
        ws.cell(row=hr, column=i, value=h)
    for i in range(2, 2 + len(head)):
        c = ws.cell(row=hr, column=i)
        c.font = Font(name=JP, size=10, bold=True, color="FFFFFF")
        c.fill = PatternFill("solid", fgColor=ACCENT)
        c.alignment = Alignment(horizontal="center", vertical="center")
        c.border = BORDER
    ws.row_dimensions[hr].height = 20

    r = hr + 1
    first = r
    D = "パラメータ一覧"
    for g in groups:
        ws.cell(row=r, column=2, value=g["code"]).font = Font(name=MONO, size=10)
        ws.cell(row=r, column=3, value=g["name"]).font = Font(name=JP, size=10)
        ws.cell(row=r, column=4,
                value='=COUNTIF(%s!$%s$2:$%s$%d,$B%d)' % (D, grp_col_letter, grp_col_letter, last_row, r))
        for j, conf in enumerate(["公式", "実機", "推測", "未確認"]):
            ws.cell(row=r, column=5 + j,
                    value='=COUNTIFS(%s!$%s$2:$%s$%d,$B%d,%s!$%s$2:$%s$%d,%s$%d)'
                          % (D, grp_col_letter, grp_col_letter, last_row, r,
                             D, conf_col_letter, conf_col_letter, last_row,
                             get_column_letter(5 + j), hr))
        ws.cell(row=r, column=9, value="=$D%d-SUM($E%d:$H%d)" % (r, r, r))
        for i in range(2, 10):
            c = ws.cell(row=r, column=i)
            c.border = BORDER
            if i >= 4:
                c.font = Font(name=JP, size=10)
                c.alignment = Alignment(horizontal="center")
        r += 1
    tot = r
    ws.cell(row=tot, column=2, value="合計").font = Font(name=JP, size=10, bold=True)
    ws.cell(row=tot, column=3, value="—").font = Font(name=JP, size=10)
    for i in range(4, 10):
        L = get_column_letter(i)
        c = ws.cell(row=tot, column=i, value="=SUM(%s%d:%s%d)" % (L, first, L, tot - 1))
        c.font = Font(name=JP, size=10, bold=True)
        c.alignment = Alignment(horizontal="center")
    for i in range(2, 10):
        c = ws.cell(row=tot, column=i)
        c.fill = PatternFill("solid", fgColor=ACCENT_LT)
        c.border = BORDER

    for i, t in enumerate([
        "※ 確度の列見出し（E5:H5）の文字列が「パラメータ一覧」シートの確度列の値と一致することで集計される。確度の表記を変更する場合は両方を合わせること。",
        "※「その他」は件数から公式・実機・推測・未確認の合計を差し引いた残り（=$D-SUM($E:$H)）。「集計」「照合」「文書構造」など、実機観測に準じる表記の行が該当する。",
        "※ 合計行の件数は「パラメータ一覧」シートの総行数と一致する。",
    ]):
        ws.cell(row=tot + 2 + i, column=2, value=t).font = Font(name=JP, size=9, color="44556A")
    return ws


def build_sources(wb, cfg, src_json):
    ws = wb.create_sheet("出典一覧")
    ws.sheet_view.showGridLines = False
    data = json.load(io.open(os.path.join(HERE, src_json), encoding="utf-8"))
    head = ["出典ID", "原題", "文書更新日", "取得方法", "URL／主な参照箇所"]
    widths = [9, 42, 15, 16, 110]
    for i, h in enumerate(head, 1):
        ws.cell(row=1, column=i, value=h)
    style_header(ws, 1, len(head), height=22)
    r = 2
    for b in data["blocks"]:
        if b["type"] != "table":
            continue
        hdr = [rtext(h["runs"]) for h in (b["header"][0] if b["header"] else [])]
        if not hdr or not hdr[0].startswith("ID"):
            continue
        for row in b["body"]:
            vals = [rtext(c["runs"]) for c in row["cells"]]
            if len(vals) < 5:
                continue
            for i, v in enumerate(vals[:5], 1):
                c = ws.cell(row=r, column=i, value=v)
                c.font = Font(name=MONO if i == 1 else JP, size=9)
                c.alignment = Alignment(vertical="top", wrap_text=True)
                c.border = BORDER
            # URL をハイパーリンクにする
            m = re.search(r"(https?://[^\s　]+)", vals[4])
            if m:
                ws.cell(row=r, column=5).hyperlink = m.group(1)
                ws.cell(row=r, column=5).font = Font(name=JP, size=9, color="2B6CB0", underline="single")
            r += 1
    for i, w in enumerate(widths, 1):
        ws.column_dimensions[get_column_letter(i)].width = w
    ws.freeze_panes = "A2"
    ws.auto_filter.ref = "A1:E%d" % (r - 1)
    ws.print_title_rows = "1:1"
    ws.page_setup.orientation = "landscape"
    ws.page_setup.fitToWidth = 1
    ws.page_setup.fitToHeight = 0
    ws.sheet_properties.pageSetUpPr.fitToPage = True
    return ws, r - 1


# ---------------------------------------------------------------- 定義
CLS = "社内限"

JOBS = [
    dict(
        param="param_w11.json", src="src_w11.json",
        file="W11E-PARAM-2026-01_Windows11Enterprise_パラメータシート.xlsx",
        docNo="W11E-PARAM-2026-01", rev="1.0",
        series="DOCUMENT II / PARAMETER SHEET",
        title="Windows 11 Enterprise パラメータシート",
        subtitle="第II編",
        classification=CLS,
        headers=["区分", "区分名", "ID", "パラメータ", "既定値",
                 "設定可能範囲・上限／内容", "単位", "適用スコープ", "確度", "出典"],
        headdesc=[
            "パラメータの分類コード（3 文字）。オートフィルターで絞り込む。",
            "分類コードの日本語名。",
            "パラメータの一意な識別子。技術仕様書（Word）から参照される。",
            "パラメータの名称。",
            "既定値。「—」は該当なし・既定値なしを表す。",
            "設定可能な範囲・上限、またはその項目の内容。",
            "値の単位。",
            "設定が効く範囲（端末／OS／ポリシー／テナント／組織 など）。",
            "記述の確度。公式／実機／推測／未確認のいずれか。",
            "別冊A 出典一覧表の出典 ID。「—」は実機実測で出典を持たないもの。",
        ],
        monoCols=["ID", "出典", "区分"],
        widths=[7, 26, 11, 34, 18, 74, 8, 13, 9, 11],
        howto=[
            "1 行目のオートフィルターで「区分」「確度」「適用スコープ」を絞り込む。",
            "「区分別集計」シートで区分ごと・確度ごとの件数を確認できる（数式で算出）。",
            "「出典」列の ID を「出典一覧」シートで引くと、一次情報の URL に到達できる。URL はクリックで開く。",
            "印刷は A3 横・横幅 1 ページに収まる設定。1 行目はすべてのページで繰り返される。",
            "値の根拠を確認する場合は、技術仕様書（W11E-SPEC-2026-01）の該当章も併せて参照する。",
        ],
        notes=[
            "本表は仕様の説明であり、設定変更を推奨するものではない。",
            "確度が「推測」「未確認」の行は、設計・実装の根拠に用いないこと。",
            "確度が「実機」の行は本機 1 台の観測であり、一般的な既定値とは限らない。",
            "数値・日付は出典の更新により変更されうる。実装前に「出典一覧」シートの URL で最新の記載を確認すること。",
            "調査基準日は 2026-09-19。Windows 11 26H2 は調査基準日時点で一般提供前であり、関連する行は「未確認」としている。",
        ],
        coverRows=[
            ("文書番号", "W11E-PARAM-2026-01"),
            ("文書名", "Windows 11 Enterprise パラメータシート（第II編）"),
            ("版数", "第 1.0 版"),
            ("作成日", "2026-09-19"),
            ("調査基準日", "2026-09-19"),
            ("対象製品", "Windows 11 Enterprise（21H2〜26H2、Enterprise LTSC 2024、Enterprise multi-session、IoT Enterprise を含む）"),
            ("関連文書", "W11E-SPEC-2026-01 技術仕様書（Word）／W11E-SRC-2026-01 出典一覧表（別冊A）"),
            ("実機検証環境", "Windows 11 Pro 26H2（OS ビルド 10.0.26300.9457）"),
            ("配布区分", CLS),
        ],
        sheets=[
            ("表紙", "文書情報とシート構成。"),
            ("凡例・使い方", "確度の三区分、列の意味、使い方、注意事項。"),
            ("パラメータ一覧", "全パラメータ。オートフィルターと先頭 3 列の固定表示付き。"),
            ("区分別集計", "区分ごと・確度ごとの件数（COUNTIF／COUNTIFS 数式）。"),
            ("出典一覧", "別冊A の出典。URL はハイパーリンク。"),
        ],
    ),
    dict(
        param="param_reg.json", src="src_reg.json",
        file="REG-PARAM-2026-01_Windowsレジストリ_パラメータシート.xlsx",
        docNo="REG-PARAM-2026-01", rev="1.0",
        series="DOCUMENT IV / REGISTRY PARAMETER SHEET",
        title="Windows レジストリ パラメータシート",
        subtitle="第IV編",
        classification=CLS,
        headers=["区分", "区分名", "ID", "キー パス／対象", "値の名前・要素",
                 "型", "既定値・本機値", "意味・設定可能範囲", "確度", "出典"],
        headdesc=[
            "パラメータの分類コード（3 文字）。オートフィルターで絞り込む。",
            "分類コードの日本語名。",
            "パラメータの一意な識別子。レジストリ技術仕様書（Word）から参照される。",
            "レジストリ キーのパス、または対象（API・ツールなど）。",
            "値の名前、または対象となる要素・概念。",
            "値のデータ型（REG_SZ／REG_DWORD など）またはフラグの種別。",
            "既定値。実機実測値の場合は「（本機）」を付している。",
            "その値の意味、設定可能な範囲、注意点。",
            "記述の確度。公式／実機／推測／未確認のいずれか。",
            "別冊B 出典一覧表の出典 ID。「—」は実機実測で出典を持たないもの。",
        ],
        monoCols=["ID", "出典", "区分", "キー パス／対象", "値の名前・要素"],
        widths=[7, 26, 11, 38, 30, 13, 18, 66, 9, 9],
        howto=[
            "1 行目のオートフィルターで「区分」「確度」「型」を絞り込む。",
            "「区分別集計」シートで区分ごと・確度ごとの件数を確認できる（数式で算出）。",
            "「出典」列の ID を「出典一覧」シートで引くと、一次情報の URL に到達できる。URL はクリックで開く。",
            "キー パスの「…」は直前の行と同じ上位パスを表す。完全なパスはレジストリ技術仕様書の該当章を参照する。",
            "印刷は A3 横・横幅 1 ページに収まる設定。1 行目はすべてのページで繰り返される。",
        ],
        notes=[
            "本表はレジストリ仕様の説明であり、値の変更を推奨するものではない。レジストリを誤って変更すると OS の再インストールが必要になる場合がある。",
            "変更を行う場合は、事前に対象キーのエクスポートまたはシステム状態のバックアップを取得すること。",
            "確度が「推測」「未確認」の行は、設計・実装の根拠に用いないこと。レジストリは仕様の全量が公開されていないため、推測の割合が他の仕様書より高い。",
            "確度が「実機」の行は本機 1 台（Windows 11 Pro 26H2・Insider Release Preview・セキュア ブート無効）の観測であり、企業の標準構成を代表するものではない。",
            "推測として扱った箇所の一覧と検証方法は、レジストリ技術仕様書（REG-SPEC-2026-01）第 25 章 3 節に収録している。",
        ],
        coverRows=[
            ("文書番号", "REG-PARAM-2026-01"),
            ("文書名", "Windows レジストリ パラメータシート（第IV編）"),
            ("版数", "第 1.0 版"),
            ("作成日", "2026-09-19"),
            ("調査基準日", "2026-09-19"),
            ("対象", "regedit.exe で参照できるレジストリ階層の構造、キー・値・型・上限・アクセス権、リダイレクトと仮想化、主要キーの意味、編集・バックアップ手段"),
            ("関連文書", "REG-SPEC-2026-01 技術仕様書（Word）／REG-SRC-2026-01 出典一覧表（別冊B）"),
            ("実機検証環境", "Windows 11 Pro 26H2（OS ビルド 10.0.26300.9457）／非昇格の reg query・PowerShell による実測"),
            ("配布区分", CLS),
        ],
        sheets=[
            ("表紙", "文書情報とシート構成。"),
            ("凡例・使い方", "確度の三区分、列の意味、使い方、注意事項。"),
            ("パラメータ一覧", "全パラメータ。オートフィルターと先頭 3 列の固定表示付き。"),
            ("区分別集計", "区分ごと・確度ごとの件数（COUNTIF／COUNTIFS 数式）。"),
            ("出典一覧", "別冊B の出典。URL はハイパーリンク。"),
        ],
    ),
]


def main():
    os.makedirs(OUT, exist_ok=True)
    for cfg in JOBS:
        data = json.load(io.open(os.path.join(HERE, cfg["param"]), encoding="utf-8"))
        wb = Workbook()
        wb.remove(wb.active)
        build_cover(wb, cfg, data["meta"], len(data["groups"]), len(data["rows"]))
        build_legend(wb, cfg, cfg["headers"], cfg["headdesc"])
        ws, last = build_data(wb, cfg, data["groups"], cfg["headers"], data["rows"], cfg["widths"])
        conf_col = get_column_letter(cfg["headers"].index("確度") + 1)
        build_summary(wb, cfg, data["groups"], last, conf_col, "A")
        _, nsrc = build_sources(wb, cfg, cfg["src"])
        wb.properties.title = cfg["title"]
        wb.properties.creator = "Windows 11 Enterprise 技術調査"
        wb.properties.description = "%s %s" % (cfg["docNo"], cfg["subtitle"])
        p = os.path.join(OUT, cfg["file"])
        wb.save(p)
        print("OK", cfg["file"], "rows=%d groups=%d src=%d %.0f KB"
              % (last - 1, len(data["groups"]), nsrc, os.path.getsize(p) / 1024))


if __name__ == "__main__":
    main()
