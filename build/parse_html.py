# -*- coding: utf-8 -*-
"""windows11-enterprise-spec-sheets の HTML を構造化 JSON に変換する。"""
import io, json, os, re, sys
from lxml import html as LH

SRC = r"C:\Users\HideoA\Desktop\Calude\windows11-enterprise-spec-sheets"
OUT = os.path.dirname(os.path.abspath(__file__))

TAGCLASS = {
    "fact": "公式", "meas": "実機", "est": "推測",
    "dt": "注意", "na": "不可", "ok": "可",
}


def runs_from(el, base=None):
    """要素配下のインライン内容を run のリストにする。"""
    base = base or {}
    out = []

    def push(text, st):
        if text is None:
            return
        # 改行・連続空白を正規化（<br> は別途 break run で表現）
        text = text.replace("\n", " ")
        text = re.sub(r"[ \t]+", " ", text)
        if text == "":
            return
        out.append(dict(st, t=text))

    def walk(node, st):
        push(node.text, st)
        for child in node:
            tag = child.tag
            cst = dict(st)
            if tag in ("strong", "b"):
                cst["b"] = True
            elif tag in ("em", "i"):
                cst["i"] = True
            elif tag == "code":
                cst["code"] = True
            elif tag == "a":
                cst["href"] = child.get("href", "")
            elif tag == "br":
                out.append({"brk": True})
                push(child.tail, st)
                continue
            elif tag == "span":
                cls = (child.get("class") or "").split()
                if "tag" in cls:
                    kind = next((c for c in cls if c in TAGCLASS), None)
                    label = (child.text_content() or "").strip()
                    out.append({"t": "【%s】" % label, "badge": kind or "dt"})
                    push(child.tail, st)
                    continue
                if "num" in cls:
                    # 章番号 span は見出し側で処理するので本文では無視
                    push(child.tail, st)
                    continue
            walk(child, cst)
            push(child.tail, st)

    walk(el, base)
    # 前後の空白を整理
    while out and out[0].get("t", "").strip() == "" and not out[0].get("brk"):
        out.pop(0)
    while out and out[-1].get("t", "").strip() == "" and not out[-1].get("brk"):
        out.pop()
    return out


def parse_table(tbl):
    cols = []
    thead = tbl.find("thead")
    header = []
    if thead is not None:
        for tr in thead.iter("tr"):
            row = []
            for th in tr.iter("th"):
                w = th.get("style") or ""
                m = re.search(r"width:\s*(\d+)px", w)
                row.append({
                    "runs": runs_from(th),
                    "w": int(m.group(1)) if m else None,
                    "span": int(th.get("colspan", 1)),
                })
            header.append(row)
        if header:
            cols = [c.get("w") for c in header[-1]]
    body = []
    tb = tbl.find("tbody")
    src_rows = list(tb.iter("tr")) if tb is not None else [
        tr for tr in tbl.iter("tr") if tr.getparent().tag != "thead"]
    for tr in src_rows:
        cls = (tr.get("class") or "").split()
        row = {"grp": "grp" in cls, "cells": []}
        for td in tr:
            if td.tag not in ("td", "th"):
                continue
            tdcls = (td.get("class") or "").split()
            row["cells"].append({
                "runs": runs_from(td),
                "span": int(td.get("colspan", 1)),
                "mono": bool({"id", "src", "k", "num"} & set(tdcls)),
                "num": "num" in tdcls,
            })
        body.append(row)
    return {"cols": cols, "header": header, "body": body}


def parse_doc(path):
    doc = LH.parse(path).getroot()
    root = doc.cssselect("div.doc")[0]
    meta = {}
    dm = root.cssselect("div.docmeta")
    if dm:
        meta["kicker"] = (dm[0].cssselect("p.kicker")[0].text_content().strip()
                          if dm[0].cssselect("p.kicker") else "")
        h1 = dm[0].cssselect("h1")[0]
        meta["title"] = " ".join(h1.text_content().split())
        meta["title_lines"] = [s.strip() for s in
                               LH.tostring(h1, encoding="unicode").split("<br>")]
        rows = []
        for tr in dm[0].cssselect("table tr"):
            th = tr.find("th")
            td = tr.find("td")
            if th is None or td is None:
                continue
            rows.append({"k": th.text_content().strip(), "runs": runs_from(td)})
        meta["rows"] = rows

    blocks = []
    for el in root:
        tag = el.tag
        cls = (el.get("class") or "").split()
        if tag == "nav" or "docmeta" in cls or tag == "script":
            continue
        if "filter" in cls:
            continue
        if tag == "div" and "toc" in cls:
            items = [li.text_content().strip() for li in el.cssselect("ol > li")]
            blocks.append({"type": "toc", "items": items})
            continue
        if tag == "div" and ("note" in cls or "warn" in cls):
            inner = []
            for ch in el:
                if ch.tag == "p":
                    inner.append({"type": "p", "runs": runs_from(ch)})
                elif ch.tag in ("ul", "ol"):
                    inner.append({"type": "list", "ordered": ch.tag == "ol",
                                  "items": [runs_from(li) for li in ch if li.tag == "li"]})
            blocks.append({"type": "callout", "kind": "warn" if "warn" in cls else "note",
                           "blocks": inner})
            continue
        if tag == "div" and "tbl-wrap" in cls:
            for t in el.cssselect("table"):
                blocks.append({"type": "table", **parse_table(t)})
            continue
        if tag == "div" and "cards" in cls:
            cards = []
            for c in el.cssselect("div.card"):
                h = c.cssselect("h3")
                p = c.cssselect("p")
                cards.append({"h": h[0].text_content().strip() if h else "",
                              "runs": runs_from(p[0]) if p else []})
            blocks.append({"type": "cards", "cards": cards})
            continue
        if tag == "div" and "kpi" in cls:
            kpis = []
            for d in el:
                b = d.cssselect("b")
                s = d.cssselect("span")
                kpis.append({"v": b[0].text_content().strip() if b else "",
                             "l": s[0].text_content().strip() if s else ""})
            blocks.append({"type": "kpi", "items": kpis})
            continue
        if tag in ("h2", "h3", "h4"):
            numspan = el.cssselect("span.num")
            num = numspan[0].text_content().strip() if numspan else ""
            text = el.text_content()
            if num:
                text = text.replace(num, "", 1)
            blocks.append({"type": tag, "num": num.rstrip("."),
                           "text": " ".join(text.split()),
                           "id": el.get("id") or ""})
            continue
        if tag == "p":
            blocks.append({"type": "p", "runs": runs_from(el)})
            continue
        if tag in ("ul", "ol"):
            blocks.append({"type": "list", "ordered": tag == "ol",
                           "items": [runs_from(li) for li in el if li.tag == "li"]})
            continue
        if tag == "pre":
            blocks.append({"type": "pre", "text": el.text_content()})
            continue
        if tag == "table":
            blocks.append({"type": "table", **parse_table(el)})
            continue
        if tag == "footer":
            blocks.append({"type": "footer", "runs": runs_from(el)})
            continue
    return {"meta": meta, "blocks": blocks}


def parse_param(path):
    doc = LH.parse(path).getroot()
    root = doc.cssselect("div.doc")[0]
    base = parse_doc(path)
    groups = []
    for op in root.cssselect("select#grp option"):
        v = op.get("value")
        if not v:
            continue
        label = op.text_content().strip()
        m = re.match(r"^([A-Z0-9]{3})｜(.+?)（(\d+)）$", label)
        groups.append({"code": v,
                       "name": m.group(2) if m else label,
                       "count": int(m.group(3)) if m else 0})
    tbl = root.cssselect("table#ps")[0]
    head = [th.text_content().strip() for th in tbl.cssselect("thead th")]
    widths = []
    for th in tbl.cssselect("thead th"):
        m = re.search(r"width:\s*(\d+)px", th.get("style") or "")
        widths.append(int(m.group(1)) if m else None)
    rows = []
    cur = None
    for tr in tbl.cssselect("tbody tr"):
        if "grp" in (tr.get("class") or "").split():
            txt = tr.text_content().strip()
            m = re.match(r"^([A-Z0-9]{3})｜(.+?)（(\d+) 件）$", txt)
            cur = m.group(1) if m else txt[:3]
            continue
        cells = []
        for td in tr:
            if td.tag != "td":
                continue
            cells.append({"text": " ".join(td.text_content().split()),
                          "runs": runs_from(td)})
        rows.append({"grp": cur, "cells": cells})
    return {"meta": base["meta"], "groups": groups, "head": head,
            "widths": widths, "rows": rows}


if __name__ == "__main__":
    jobs = [
        ("01_technical_spec.html", "spec_w11.json", parse_doc),
        ("04_registry_spec.html", "spec_reg.json", parse_doc),
        ("03_source_list.html", "src_w11.json", parse_doc),
        ("06_registry_source_list.html", "src_reg.json", parse_doc),
        ("02_parameter_sheet.html", "param_w11.json", parse_param),
        ("05_registry_parameter_sheet.html", "param_reg.json", parse_param),
        ("index.html", "index.json", parse_doc),
    ]
    for fn, out, fx in jobs:
        data = fx(os.path.join(SRC, fn))
        with io.open(os.path.join(OUT, out), "w", encoding="utf-8") as f:
            json.dump(data, f, ensure_ascii=False, indent=1)
        if "blocks" in data:
            kinds = {}
            for b in data["blocks"]:
                kinds[b["type"]] = kinds.get(b["type"], 0) + 1
            print(fn, "->", out, kinds)
        else:
            print(fn, "->", out, "rows=%d groups=%d cols=%d"
                  % (len(data["rows"]), len(data["groups"]), len(data["head"])))
