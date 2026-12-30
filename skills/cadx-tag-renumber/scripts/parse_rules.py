#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""parse_rules.py — 读 rules.json(规则 0/1/2/3) 生成新旧编号对照表, 含歧义检测。

用法:
  python parse_rules.py --pairs _配对.json --survey _普查.json --rules rules.json --out _对照表.json

规则 0: 名称→缩写(兜底再校)。规则 1: 每层归零 "缩写-楼层-NN"。规则 2: 跨层连排 "缩写-NN"。
规则 3: 链式行聚——组内按 Y 降序, 与上一盏相邻差 ≤ threshold 归同排(链式比较, 非行首值), 排内 X 升序。
歧义处理:
  - 同点叠放(stack=true)行: 不进序列编号(防槽位漂移), status=待确认, 人批裁决配对后重跑本脚本定稿
  - 名称不在规则 0 映射 / 缩写不在规则 1/2 清单 / 楼层越界: status=待确认, 永不猜
"""
import json
import argparse
from collections import defaultdict


def sort_key_rows(items, threshold):
    """规则 3 链式行聚。items=[(y,x,payload)] 按 Y 降序起步, 相邻差 > threshold 换行, 排内 X 升序。"""
    items = sorted(items, key=lambda r: (-r[0], r[1]))
    rows, cur, prev_y = [], [], None
    for y, x, p in items:
        if prev_y is None or (prev_y - y) <= threshold:
            cur.append((y, x, p))
        else:
            rows.append(cur)
            cur = [(y, x, p)]
        prev_y = y  # 链式: 永远与上一盏比较
    if cur:
        rows.append(cur)
    out = []
    for row in rows:
        out.extend(sorted(row, key=lambda r: r[1]))
    return [p for _, _, p in out]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--pairs", required=True)
    ap.add_argument("--survey", required=True)
    ap.add_argument("--rules", required=True)
    ap.add_argument("--out", required=True)
    args = ap.parse_args()

    with open(args.rules, encoding="utf-8") as f:
        rules = json.load(f)
    with open(args.pairs, encoding="utf-8") as f:
        pairs = json.load(f)

    name_map = rules["rule0_name_map"]
    r1, r2 = set(rules["rule1_per_floor"]), set(rules["rule2_continuous"])
    thr = rules["rule3_row_threshold"]
    fmt1, fmt2 = rules["tag_format"]["rule1"], rules["tag_format"]["rule2"]
    floors = rules.get("floors", [])

    def floor_of(y):
        for fl in floors:
            lo, hi = fl["y_min"], fl["y_max"]
            if (lo is None or y >= lo) and (hi is None or y < hi):
                return fl["name"]
        return "?"

    for p in pairs:
        p["abbr"] = name_map.get(p["name"])

    both = r1 & r2
    if both:
        print("[歧义-规则清单交叠] %s -> 涉及行全部待确认" % sorted(both))

    groups, cont = defaultdict(list), defaultdict(list)
    pending = []
    for p in pairs:
        p.setdefault("status", None)
        p.setdefault("new", None)
        p["reason"] = None
        if both and p["abbr"] in both:
            p["status"], p["reason"] = "待确认", "规则1/2清单交叠"
            pending.append(p)
        elif p.get("stack"):
            p["status"], p["reason"] = "待确认", "同点叠放-待人工配对"
            pending.append(p)
        elif not p["abbr"]:
            p["status"], p["reason"] = "待确认", "名称不在规则0映射"
            pending.append(p)
        elif p["abbr"] in r1:
            fl = floor_of(p["dev_y"])
            if fl == "?":
                p["status"], p["reason"] = "待确认", "楼层越界(检查rules.json floors)"
                pending.append(p)
            else:
                groups[(p["abbr"], fl)].append(p)
        elif p["abbr"] in r2:
            cont[p["abbr"]].append(p)
        else:
            p["status"], p["reason"] = "待确认", "缩写不在规则1/2清单"
            pending.append(p)

    for (abbr, fl), items in groups.items():
        seq = 0
        for p in sort_key_rows([(p["dev_y"], p["dev_x"], p) for p in items], thr):
            seq += 1
            p["new"] = fmt1.format(abbr=abbr, floor=fl, seq=seq)
            p["status"] = "待改"
    for abbr, items in cont.items():
        seq = 0
        for p in sort_key_rows([(p["dev_y"], p["dev_x"], p) for p in items], thr):
            seq += 1
            p["new"] = fmt2.format(abbr=abbr, seq=seq)
            p["status"] = "待改"

    news = [p["new"] for p in pairs if p["new"]]
    assert len(set(news)) == len(news), "新编号重复!"
    hs = [p["tag_handle"] for p in pairs]
    assert len(set(hs)) == len(hs), "handle 重复!"

    def f2n(fl):
        return fl
    rows = [{"old": p["old"], "new": p["new"], "handle": p["tag_handle"],
             "status": p["status"], "reason": p["reason"],
             "abbr": p.get("abbr"),
             "floor": floor_of(p["dev_y"]) if p.get("abbr") else None,
             "rule": 1 if p.get("abbr") in r1 else (2 if p.get("abbr") in r2 else None),
             "dev_handle": p["dev_handle"], "stack": p.get("stack", False)}
            for p in pairs]
    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(rows, f, ensure_ascii=False, indent=1)

    n_ok = sum(1 for r in rows if r["status"] == "待改")
    print("== parse_rules ==")
    print("待改 %d / 待确认 %d (共 %d)" % (n_ok, len(rows) - n_ok, len(rows)))
    for p in pending:
        print("   待确认: 旧%s handle=%s 原因=%s" % (p["old"], p["tag_handle"], p["reason"]))
    if any(p["reason"] == "同点叠放-待人工配对" for p in pending):
        print("   >> 有叠放槽位未定: 人工裁决 _配对.json 后重跑本脚本, 序号才定稿(防止槽位漂移)")
    print("已写 %s" % args.out)


if __name__ == "__main__":
    main()
