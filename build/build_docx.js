/* SIer 仕様の技術仕様書 Word を生成する */
const fs = require("fs");
const path = require("path");
const D = require("./node_modules/docx");
const {
  Document, Packer, Paragraph, TextRun, Table, TableRow, TableCell, WidthType,
  ShadingType, BorderStyle, AlignmentType, HeadingLevel, PageBreak, Header, Footer,
  PageNumber, TableOfContents, ExternalHyperlink, VerticalAlign, TabStopType,
  PositionalTab, PositionalTabAlignment, PositionalTabLeader, LevelFormat,
  convertMillimetersToTwip, NumberFormat,
} = D;

const HERE = __dirname;
const OUT = process.env.DOCX_OUT || String.raw`C:\Users\HideoA\Desktop\Calude\windows11-enterprise-spec-sheets`;

/* ---------- 体裁の定数 ---------- */
const JP = "Yu Gothic";
const MONO = "Consolas";
const FONT = { ascii: JP, eastAsia: JP, hAnsi: JP, cs: JP };
const FONT_MONO = { ascii: MONO, eastAsia: JP, hAnsi: MONO, cs: MONO };
const ACCENT = "1F4E79";
const ACCENT2 = "2B6CB0";
const LINE = "BFC9D4";
const CONTENT_W = 9600;         // DXA（A4 / 左右余白 22+18mm）
const SZ_BODY = 21;             // 10.5pt
const SZ_TBL = 17;              // 8.5pt
const SZ_SMALL = 16;

const BADGE_COLOR = {
  fact: "1F6B3B", meas: "1C4F7C", est: "5A3183", dt: "7A5A12",
  na: "8F2B2B", ok: "1F6B3B",
};

const tblBorders = (color = LINE) => ({
  top: { style: BorderStyle.SINGLE, size: 4, color },
  bottom: { style: BorderStyle.SINGLE, size: 4, color },
  left: { style: BorderStyle.SINGLE, size: 4, color },
  right: { style: BorderStyle.SINGLE, size: 4, color },
  insideHorizontal: { style: BorderStyle.SINGLE, size: 4, color },
  insideVertical: { style: BorderStyle.SINGLE, size: 4, color },
});

/* ---------- run 変換 ---------- */
function mkRuns(runs, opt = {}) {
  const size = opt.size || SZ_BODY;
  const out = [];
  for (const r of runs || []) {
    if (r.brk) { out.push(new TextRun({ break: 1 })); continue; }
    const txt = r.t == null ? "" : String(r.t);
    if (txt === "") continue;
    if (r.badge) {
      out.push(new TextRun({
        text: txt, font: FONT, size: size - 2, bold: true,
        color: opt.color || BADGE_COLOR[r.badge] || "44556A",
      }));
      continue;
    }
    const base = {
      text: txt,
      font: r.code ? FONT_MONO : FONT,
      size: r.code ? size - 1 : size,
      bold: !!r.b || !!opt.bold,
      italics: !!r.i,
    };
    if (r.code) base.color = "1F3864";
    if (opt.color) base.color = opt.color;
    if (r.href) {
      out.push(new ExternalHyperlink({
        link: r.href,
        children: [new TextRun({ ...base, color: ACCENT2, underline: {} })],
      }));
    } else {
      out.push(new TextRun(base));
    }
  }
  if (out.length === 0) out.push(new TextRun({ text: "", font: FONT, size }));
  return out;
}

const plain = (runs) => (runs || []).map((r) => (r.brk ? " " : r.t || "")).join("");

/* ---------- 段落・表 ---------- */
function para(runs, opt = {}) {
  return new Paragraph({
    children: mkRuns(runs, opt),
    spacing: { before: opt.before ?? 0, after: opt.after ?? 110, line: opt.line ?? 288 },
    indent: opt.indent,
    alignment: opt.alignment,
    shading: opt.shading,
    border: opt.border,
    keepNext: opt.keepNext,
  });
}

function textPara(text, opt = {}) {
  return para([{ t: text, b: opt.bold }], opt);
}

function listBlock(b, opt = {}) {
  const out = [];
  b.items.forEach((it, i) => {
    const mark = b.ordered ? `(${i + 1})` : "・";
    out.push(new Paragraph({
      children: [
        new TextRun({ text: mark + " ", font: FONT, size: opt.size || SZ_BODY }),
        ...mkRuns(it, { size: opt.size || SZ_BODY }),
      ],
      spacing: { after: 60, line: 276 },
      indent: { left: 360 + (opt.extra || 0), hanging: 360 },
    }));
  });
  return out;
}

function colWidths(cols, total = CONTENT_W) {
  const n = cols.length;
  if (!n) return [total];
  const known = cols.map((c) => (typeof c === "number" && c > 0 ? c : null));
  const sumKnown = known.reduce((a, b) => a + (b || 0), 0);
  const nUnknown = known.filter((k) => k === null).length;
  let widths;
  if (nUnknown === 0) {
    const f = total / sumKnown;
    widths = known.map((k) => Math.round(k * f));
  } else {
    // px の既知分を DXA へ概算（1px ≒ 11 DXA）し、残りを不明列で等分
    const est = known.map((k) => (k === null ? null : Math.round(k * 11)));
    let used = est.reduce((a, b) => a + (b || 0), 0);
    if (used > total * 0.82) {
      const f = (total * 0.82) / used;
      for (let i = 0; i < est.length; i++) if (est[i] !== null) est[i] = Math.round(est[i] * f);
      used = est.reduce((a, b) => a + (b || 0), 0);
    }
    const each = Math.floor((total - used) / nUnknown);
    widths = est.map((k) => (k === null ? each : k));
  }
  const diff = total - widths.reduce((a, b) => a + b, 0);
  widths[widths.length - 1] += diff;
  return widths.map((w) => Math.max(w, 420));
}

function cell(children, w, opt = {}) {
  return new TableCell({
    children,
    width: { size: w, type: WidthType.DXA },
    columnSpan: opt.span || 1,
    shading: opt.fill ? { type: ShadingType.CLEAR, fill: opt.fill, color: "auto" } : undefined,
    verticalAlign: VerticalAlign.TOP,
    margins: { top: 50, bottom: 50, left: 90, right: 90 },
  });
}

function buildTable(b, caption, opt = {}) {
  const widths = colWidths(b.cols && b.cols.length ? b.cols
    : new Array((b.header[0] || b.body[0].cells).length).fill(null));
  const rows = [];
  for (const hr of b.header || []) {
    let i = 0;
    rows.push(new TableRow({
      tableHeader: true,
      children: hr.map((h) => {
        const w = widths.slice(i, i + (h.span || 1)).reduce((a, c) => a + c, 0);
        i += h.span || 1;
        return cell([new Paragraph({
          children: mkRuns(h.runs, { size: SZ_TBL, bold: true, color: "FFFFFF" }),
          spacing: { after: 0, line: 240 },
          alignment: AlignmentType.CENTER,
        })], w, { span: h.span, fill: ACCENT });
      }),
    }));
  }
  for (const br of b.body || []) {
    let i = 0;
    rows.push(new TableRow({
      cantSplit: false,
      children: br.cells.map((c) => {
        const w = widths.slice(i, i + (c.span || 1)).reduce((a, x) => a + x, 0);
        i += c.span || 1;
        return cell([new Paragraph({
          children: mkRuns(c.runs, { size: SZ_TBL, bold: br.grp }),
          spacing: { after: 0, line: 240 },
          alignment: c.num ? AlignmentType.RIGHT : AlignmentType.LEFT,
        })], w, { span: c.span, fill: br.grp ? "DCE6F1" : undefined });
      }),
    }));
  }
  const out = [];
  if (caption) {
    out.push(new Paragraph({
      children: [new TextRun({ text: caption, font: FONT, size: SZ_SMALL, bold: true, color: "44556A" })],
      spacing: { before: 120, after: 60 }, keepNext: true,
    }));
  }
  out.push(new Table({
    rows, columnWidths: widths,
    width: { size: CONTENT_W, type: WidthType.DXA },
    borders: tblBorders(),
  }));
  out.push(new Paragraph({ children: [], spacing: { after: 140 } }));
  return out;
}

function calloutBlock(b) {
  const fill = b.kind === "warn" ? "FFF8E6" : "EEF4FB";
  const bar = b.kind === "warn" ? "E0B95C" : ACCENT2;
  const label = b.kind === "warn" ? "注意" : "補足";
  const kids = [new Paragraph({
    children: [new TextRun({ text: label, font: FONT, size: SZ_SMALL, bold: true, color: bar })],
    spacing: { after: 60 },
  })];
  for (const ib of b.blocks) {
    if (ib.type === "p") kids.push(para(ib.runs, { size: SZ_TBL + 1, after: 70 }));
    else if (ib.type === "list") kids.push(...listBlock(ib, { size: SZ_TBL + 1 }));
  }
  return [
    new Table({
      rows: [new TableRow({
        children: [new TableCell({
          children: kids,
          width: { size: CONTENT_W, type: WidthType.DXA },
          shading: { type: ShadingType.CLEAR, fill, color: "auto" },
          margins: { top: 110, bottom: 110, left: 160, right: 140 },
          borders: {
            top: { style: BorderStyle.SINGLE, size: 2, color: fill },
            left: { style: BorderStyle.SINGLE, size: 18, color: bar },
            bottom: { style: BorderStyle.SINGLE, size: 2, color: fill },
            right: { style: BorderStyle.SINGLE, size: 2, color: fill },
          },
        })],
      })],
      columnWidths: [CONTENT_W],
      width: { size: CONTENT_W, type: WidthType.DXA },
    }),
    new Paragraph({ children: [], spacing: { after: 140 } }),
  ];
}

/* ---------- 本文組み立て ---------- */
function bodyFromBlocks(blocks, cfg) {
  const out = [];
  let chapter = 0;
  let tblNo = 0;
  const maxCh = process.env.MAX_CH ? parseInt(process.env.MAX_CH, 10) : 0;
  for (const b of blocks) {
    if (maxCh && b.type === "h2") { if (chapter >= maxCh) break; }
    if (process.env.SKIP_PRE && b.type === "pre") continue;
    switch (b.type) {
      case "toc":
      case "cards":
      case "kpi":
        break;
      case "h2": {
        chapter += 1;
        const num = b.num || String(chapter);
        // 見出し文字列の先頭に番号が含まれる場合（別冊など）は「第N章」と重複するため落とす
        b.text = b.text.replace(/^\s*\d+(?:\.\d+)*[.．]?\s*/, "");
        out.push(new Paragraph({
          heading: HeadingLevel.HEADING_1,
          pageBreakBefore: cfg.breakBeforeChapter !== false,
          children: [new TextRun({
            text: /^\d+$/.test(num) ? `第${num}章　${b.text}` : `${num}　${b.text}`,
            font: FONT, size: 28, bold: true, color: ACCENT,
          })],
          spacing: { before: 0, after: 200 },
          border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: ACCENT, space: 6 } },
        }));
        break;
      }
      case "h3":
        out.push(new Paragraph({
          heading: HeadingLevel.HEADING_2,
          children: [new TextRun({ text: b.text, font: FONT, size: 23, bold: true, color: "16202C" })],
          spacing: { before: 260, after: 120 },
        }));
        break;
      case "h4":
        out.push(new Paragraph({
          heading: HeadingLevel.HEADING_3,
          children: [new TextRun({ text: b.text, font: FONT, size: 21, bold: true, color: ACCENT2 })],
          spacing: { before: 200, after: 100 },
        }));
        break;
      case "p":
        out.push(para(b.runs));
        break;
      case "list":
        out.push(...listBlock(b));
        break;
      case "pre": {
        // 注記ボックスと同じ構成（1 セル表＋行ごとの段落）にする。
        // 1 段落に break 実行を並べる書き方は Word が開けないファイルになった。
        const lines = b.text.replace(/\r/g, "").split("\n");
        while (lines.length && lines[lines.length - 1].trim() === "") lines.pop();
        const kids = lines.map((l) => new Paragraph({
          children: [new TextRun({ text: l === "" ? " " : l, font: FONT_MONO, size: SZ_TBL })],
          spacing: { after: 0, line: 240 },
        }));
        out.push(new Table({
          rows: [new TableRow({
            children: [new TableCell({
              children: kids.length ? kids : [new Paragraph({ children: [] })],
              width: { size: CONTENT_W, type: WidthType.DXA },
              shading: { type: ShadingType.CLEAR, fill: "F5F7FA", color: "auto" },
              margins: { top: 110, bottom: 110, left: 160, right: 140 },
              borders: {
                top: { style: BorderStyle.SINGLE, size: 4, color: LINE },
                left: { style: BorderStyle.SINGLE, size: 4, color: LINE },
                bottom: { style: BorderStyle.SINGLE, size: 4, color: LINE },
                right: { style: BorderStyle.SINGLE, size: 4, color: LINE },
              },
            })],
          })],
          columnWidths: [CONTENT_W],
          width: { size: CONTENT_W, type: WidthType.DXA },
        }));
        out.push(new Paragraph({ children: [], spacing: { after: 160 } }));
        break;
      }
      case "table":
        tblNo += 1;
        out.push(...buildTable(b, `表 ${chapter || 0}-${tblNo}`));
        break;
      case "callout":
        out.push(...calloutBlock(b));
        break;
      case "footer":
        break;
      default:
        break;
    }
    if (b.type === "h2") tblNo = 0;
  }
  return out;
}

/* ---------- 表紙・改訂履歴 ---------- */
function coverPage(cfg) {
  const kv = (k, v, bold) => new TableRow({
    children: [
      cell([new Paragraph({
        children: [new TextRun({ text: k, font: FONT, size: SZ_BODY, bold: true })],
        spacing: { after: 0 }, alignment: AlignmentType.LEFT,
      })], 2400, { fill: "F2F5F9" }),
      cell([new Paragraph({
        children: [new TextRun({ text: v, font: FONT, size: SZ_BODY, bold: !!bold })],
        spacing: { after: 0 },
      })], CONTENT_W - 2400),
    ],
  });
  const out = [];
  out.push(new Paragraph({
    children: [new TextRun({ text: cfg.classification, font: FONT, size: SZ_BODY, bold: true, color: "8F2B2B" })],
    alignment: AlignmentType.RIGHT, spacing: { after: 1200 },
  }));
  out.push(new Paragraph({
    children: [new TextRun({ text: cfg.series, font: FONT, size: SZ_BODY, color: "44556A" })],
    alignment: AlignmentType.CENTER, spacing: { after: 200 },
  }));
  for (const line of cfg.titleLines) {
    out.push(new Paragraph({
      children: [new TextRun({ text: line, font: FONT, size: 44, bold: true, color: ACCENT })],
      alignment: AlignmentType.CENTER, spacing: { after: 160 },
    }));
  }
  out.push(new Paragraph({
    children: [new TextRun({ text: cfg.subtitle, font: FONT, size: 24, color: "44556A" })],
    alignment: AlignmentType.CENTER,
    spacing: { after: 300 },
    border: { top: { style: BorderStyle.SINGLE, size: 8, color: ACCENT, space: 10 } },
  }));
  out.push(new Paragraph({
    children: [new TextRun({ text: `${cfg.docNo}　第 ${cfg.rev} 版`, font: FONT, size: 24, bold: true })],
    alignment: AlignmentType.CENTER, spacing: { after: 1400 },
  }));
  out.push(new Table({
    rows: cfg.coverRows.map(([k, v, b]) => kv(k, v, b)),
    columnWidths: [2400, CONTENT_W - 2400],
    width: { size: CONTENT_W, type: WidthType.DXA },
    borders: tblBorders(),
  }));
  out.push(new Paragraph({ children: [new PageBreak()] }));
  return out;
}

function revisionPage(cfg) {
  const w = [1200, 1700, CONTENT_W - 1200 - 1700 - 1600, 1600];
  const head = ["版数", "改訂日", "改訂内容", "改訂者"];
  const rows = [new TableRow({
    tableHeader: true,
    children: head.map((h, i) => cell([new Paragraph({
      children: [new TextRun({ text: h, font: FONT, size: SZ_TBL, bold: true, color: "FFFFFF" })],
      spacing: { after: 0 }, alignment: AlignmentType.CENTER,
    })], w[i], { fill: ACCENT })),
  })];
  for (const r of cfg.revisions) {
    rows.push(new TableRow({
      children: r.map((v, i) => cell([new Paragraph({
        children: [new TextRun({ text: v, font: FONT, size: SZ_TBL })],
        spacing: { after: 0 },
        alignment: i === 2 ? AlignmentType.LEFT : AlignmentType.CENTER,
      })], w[i])),
    }));
  }
  return [
    new Paragraph({
      heading: HeadingLevel.HEADING_1,
      children: [new TextRun({ text: "改訂履歴", font: FONT, size: 28, bold: true, color: ACCENT })],
      spacing: { after: 200 },
      border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: ACCENT, space: 6 } },
    }),
    new Table({ rows, columnWidths: w, width: { size: CONTENT_W, type: WidthType.DXA }, borders: tblBorders() }),
    new Paragraph({ children: [], spacing: { after: 300 } }),
    new Paragraph({
      children: [new TextRun({
        text: "※ 本書の数値・日付は出典の更新により変更されうる。実装前に別冊 出典一覧表の URL で最新の記載を確認すること。",
        font: FONT, size: SZ_TBL, color: "44556A",
      })],
      spacing: { after: 0 },
    }),
    new Paragraph({ children: [new PageBreak()] }),
  ];
}

function tocPage() {
  return [
    new Paragraph({
      children: [new TextRun({ text: "目　次", font: FONT, size: 30, bold: true, color: ACCENT })],
      alignment: AlignmentType.CENTER, spacing: { after: 120 },
      border: { bottom: { style: BorderStyle.SINGLE, size: 12, color: ACCENT, space: 6 } },
    }),
    new Paragraph({
      children: [new TextRun({
        text: "※ 本文を編集した後は、目次を右クリックして［フィールド更新］→［目次をすべて更新する］を実行すること。",
        font: FONT, size: SZ_SMALL, color: "44556A",
      })],
      spacing: { after: 200 },
    }),
    new TableOfContents("目次", { hyperlink: true, headingStyleRange: "1-3" }),
    new Paragraph({ children: [new PageBreak()] }),
  ];
}

/* ---------- ドキュメント生成 ---------- */
function makeDoc(cfg, blocks) {
  const children = [
    ...coverPage(cfg),
    ...revisionPage(cfg),
    ...tocPage(),
    ...bodyFromBlocks(blocks, cfg),
  ];
  const header = new Header({
    children: [new Paragraph({
      children: [
        new TextRun({ text: cfg.headerLeft, font: FONT, size: SZ_SMALL, color: "44556A" }),
        new TextRun({
          children: [new PositionalTab({
            alignment: PositionalTabAlignment.RIGHT,
            relativeTo: "margin", leader: PositionalTabLeader.NONE,
          })],
        }),
        new TextRun({ text: cfg.docNo, font: FONT, size: SZ_SMALL, color: "44556A" }),
      ],
      spacing: { after: 40 },
      border: { bottom: { style: BorderStyle.SINGLE, size: 4, color: LINE, space: 3 } },
    })],
  });
  const footer = new Footer({
    children: [new Paragraph({
      children: [
        new TextRun({ text: cfg.classification, font: FONT, size: SZ_SMALL, color: "44556A" }),
        new TextRun({
          children: [new PositionalTab({
            alignment: PositionalTabAlignment.CENTER,
            relativeTo: "margin", leader: PositionalTabLeader.NONE,
          })],
        }),
        new TextRun({ children: [PageNumber.CURRENT], font: FONT, size: SZ_SMALL }),
        new TextRun({ text: " / ", font: FONT, size: SZ_SMALL }),
        new TextRun({ children: [PageNumber.TOTAL_PAGES], font: FONT, size: SZ_SMALL }),
        new TextRun({
          children: [new PositionalTab({
            alignment: PositionalTabAlignment.RIGHT,
            relativeTo: "margin", leader: PositionalTabLeader.NONE,
          })],
        }),
        new TextRun({ text: cfg.org, font: FONT, size: SZ_SMALL, color: "44556A" }),
      ],
      spacing: { before: 40 },
      border: { top: { style: BorderStyle.SINGLE, size: 4, color: LINE, space: 3 } },
    })],
  });

  return new Document({
    creator: cfg.org,
    title: cfg.title,
    description: cfg.subtitle,
    features: { updateFields: true },
    styles: {
      default: {
        document: {
          run: { font: FONT, size: SZ_BODY, color: "16202C" },
          paragraph: { spacing: { line: 288, after: 110 } },
        },
        heading1: { run: { font: FONT, size: 28, bold: true, color: ACCENT } },
        heading2: { run: { font: FONT, size: 23, bold: true, color: "16202C" } },
        heading3: { run: { font: FONT, size: 21, bold: true, color: ACCENT2 } },
      },
    },
    sections: [{
      properties: {
        page: {
          size: { width: convertMillimetersToTwip(210), height: convertMillimetersToTwip(297) },
          margin: {
            top: convertMillimetersToTwip(24), bottom: convertMillimetersToTwip(20),
            left: convertMillimetersToTwip(22), right: convertMillimetersToTwip(18),
            header: convertMillimetersToTwip(12), footer: convertMillimetersToTwip(10),
          },
          pageNumbers: { formatType: NumberFormat.DECIMAL },
        },
        titlePage: process.env.NO_TITLEPAGE ? false : true,
      },
      headers: process.env.NO_TITLEPAGE ? { default: header }
        : { default: header, first: new Header({ children: [new Paragraph({ children: [] })] }) },
      footers: process.env.NO_TITLEPAGE ? { default: footer }
        : { default: footer, first: new Footer({ children: [new Paragraph({ children: [] })] }) },
      children,
    }],
  });
}

/* ---------- 各文書の定義 ---------- */
const ORG = "Windows 11 Enterprise 技術調査";
const CLS = "社内限";
const REV = [["1.0", "2026-09-19", "初版作成（調査基準日 2026-09-19）", "—"]];

const DOCS = [
  {
    json: "spec_w11.json",
    file: "W11E-SPEC-2026-01_Windows11Enterprise_技術仕様書.docx",
    docNo: "W11E-SPEC-2026-01", rev: "1.0",
    series: "DOCUMENT I / TECHNICAL SPECIFICATION",
    titleLines: ["Windows 11 Enterprise", "技術仕様書"],
    subtitle: "第I編　全 26 章",
    title: "Windows 11 Enterprise 技術仕様書",
    headerLeft: "Windows 11 Enterprise 技術仕様書",
    classification: CLS, org: ORG, revisions: REV,
    coverRows: [
      ["文書番号", "W11E-SPEC-2026-01", true],
      ["文書名", "Windows 11 Enterprise 技術仕様書（第I編）"],
      ["版数", "第 1.0 版"],
      ["作成日", "2026-09-19"],
      ["調査基準日", "2026-09-19"],
      ["対象製品", "Windows 11 Enterprise（21H2〜26H2、Enterprise LTSC 2024、Enterprise multi-session、IoT Enterprise を含む）"],
      ["構成", "全 26 章（本編）"],
      ["関連文書", "W11E-PARAM-2026-01 パラメータシート（Excel）／W11E-SRC-2026-01 出典一覧表（別冊A）"],
      ["出典", "Microsoft 公式文書 26 件（別冊A に収録。参照日 2026-09-19）"],
      ["実機検証環境", "Windows 11 Pro 26H2（OS ビルド 10.0.26300.9457）"],
      ["配布区分", CLS],
    ],
  },
  {
    json: "src_w11.json",
    file: "W11E-SRC-2026-01_Windows11Enterprise_出典一覧表.docx",
    docNo: "W11E-SRC-2026-01", rev: "1.0",
    series: "APPENDIX A / SOURCE LIST",
    titleLines: ["Windows 11 Enterprise", "出典一覧表"],
    subtitle: "別冊A　全 26 出典",
    title: "Windows 11 Enterprise 出典一覧表",
    headerLeft: "Windows 11 Enterprise 出典一覧表（別冊A）",
    classification: CLS, org: ORG, revisions: REV,
    breakBeforeChapter: false,
    coverRows: [
      ["文書番号", "W11E-SRC-2026-01", true],
      ["文書名", "Windows 11 Enterprise 出典一覧表（別冊A）"],
      ["版数", "第 1.0 版"],
      ["作成日・参照日", "2026-09-19（すべての出典の参照日）"],
      ["収録件数", "26 件（Microsoft Learn 23 件／Microsoft 公式ブログ 1 件／第三者報道 1 件／検索結果要約 1 件）"],
      ["用途", "第I編・第II編の各記述の一次情報への追跡、および定期的な値の再確認"],
      ["関連文書", "W11E-SPEC-2026-01 技術仕様書／W11E-PARAM-2026-01 パラメータシート"],
      ["配布区分", CLS],
    ],
  },
  {
    json: "spec_reg.json",
    file: "REG-SPEC-2026-01_Windowsレジストリ_技術仕様書.docx",
    docNo: "REG-SPEC-2026-01", rev: "1.0",
    series: "DOCUMENT III / REGISTRY TECHNICAL SPECIFICATION",
    titleLines: ["Windows レジストリ", "技術仕様書"],
    subtitle: "第III編　全 26 章",
    title: "Windows レジストリ 技術仕様書",
    headerLeft: "Windows レジストリ 技術仕様書",
    classification: CLS, org: ORG, revisions: REV,
    coverRows: [
      ["文書番号", "REG-SPEC-2026-01", true],
      ["文書名", "Windows レジストリ 技術仕様書（第III編）"],
      ["版数", "第 1.0 版"],
      ["作成日", "2026-09-19"],
      ["調査基準日", "2026-09-19"],
      ["対象", "regedit.exe で参照できるレジストリ階層の全体構造、キー・値・型・上限・アクセス権、リダイレクトと仮想化、主要キーの意味、編集・バックアップ手段"],
      ["構成", "全 26 章（本編）"],
      ["関連文書", "REG-PARAM-2026-01 パラメータシート（Excel）／REG-SRC-2026-01 出典一覧表（別冊B）"],
      ["出典", "Microsoft 公式文書 19 件＋検索結果要約 2 件（別冊B に収録。参照日 2026-09-19）"],
      ["実機検証環境", "Windows 11 Pro 26H2（OS ビルド 10.0.26300.9457）／非昇格の reg query・PowerShell による実測"],
      ["確度の区分", "【公式】公式文書に原文あり　【実機】本機での実測　【推測】公式記載なし・推論"],
      ["配布区分", CLS],
    ],
  },
  {
    json: "src_reg.json",
    file: "REG-SRC-2026-01_Windowsレジストリ_出典一覧表.docx",
    docNo: "REG-SRC-2026-01", rev: "1.0",
    series: "APPENDIX B / REGISTRY SOURCE LIST",
    titleLines: ["Windows レジストリ", "出典一覧表"],
    subtitle: "別冊B　全 21 出典",
    title: "Windows レジストリ 出典一覧表",
    headerLeft: "Windows レジストリ 出典一覧表（別冊B）",
    classification: CLS, org: ORG, revisions: REV,
    breakBeforeChapter: false,
    coverRows: [
      ["文書番号", "REG-SRC-2026-01", true],
      ["文書名", "Windows レジストリ 出典一覧表（別冊B）"],
      ["版数", "第 1.0 版"],
      ["作成日・参照日", "2026-09-19（すべての出典の参照日）"],
      ["収録件数", "21 件（Microsoft Learn 19 件／検索結果要約 2 件）"],
      ["用途", "第III編・第IV編の各記述の一次情報への追跡、および「公式に文書化されていない領域」の明示"],
      ["関連文書", "REG-SPEC-2026-01 技術仕様書／REG-PARAM-2026-01 パラメータシート"],
      ["配布区分", CLS],
    ],
  },
];

(async () => {
  fs.mkdirSync(OUT, { recursive: true });
  for (const cfg of DOCS) {
    const data = JSON.parse(fs.readFileSync(path.join(HERE, cfg.json), "utf8"));
    const doc = makeDoc(cfg, data.blocks);
    const buf = await Packer.toBuffer(doc);
    const p = path.join(OUT, cfg.file);
    fs.writeFileSync(p, buf);
    console.log("OK", cfg.file, (buf.length / 1024).toFixed(0) + " KB");
  }
})().catch((e) => { console.error(e); process.exit(1); });
