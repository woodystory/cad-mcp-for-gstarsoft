#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""survey_merge.py — 步 2 普查收口：多份 raw 回执合并 + handle 去重 + 按规则 0 筛设备。

用法:
  python survey_merge.py --raw 回执1.json 回执2.json ... --rules rules.json --out _普查.json

回执形态自适应: 工具回执整体落盘为 {"raw": "<json串>"} 或直接 JSON 对象均可;
自动剥壳 raw -> result -> data -> entities。开关/蓄光标志等映射外对象单列 non_mapped,
不并入设备池(进步 C 列"待确认")。
"""
import json
import argparse
from collections import Counter


def load_any(path):
    """读取 raw 回执文件，自动剥壳到 entities 数组。"""
    with open(path, encoding="utf-8") as f:
        obj = json.load(f)
    while isinstance(obj, dict):
        if "raw" in obj and isinstance(obj["raw"], str):
            obj = json.loads(obj["raw"])          # 外层 {"raw": "..."} 包装
        elif "result" in obj:
            obj = obj["result"]                    # 工具回执壳
        elif "data" in obj and isinstance(obj["data"], dict):
            obj = obj["data"]
        elif "entities" in obj:
            return obj["entities"]
        else:
            break
    if isinstance(obj, list):
        return obj
    raise SystemExit("无法定位 entities 数组: %s" % path)


def get_attr(entity):
    return (entity.get("attributes") or {}).get("A", "")


def get_pos(entity):
    p = entity.get("position") or {}
    return float(p.get("x", 0)), float(p.get("y", 0))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", nargs="+", required=True, help="一份或多份 raw 回执文件")
    ap.add_argument("--rules", required=True, help="rules.json 路径")
    ap.add_argument("--out", required=True, help="输出 _普查.json 路径")
    args = ap.parse_args()

    with open(args.rules, encoding="utf-8") as f:
        rules = json.load(f)
    name_map = rules["rule0_name_map"]

    seen, devices, non_mapped, dup = set(), [], [], []
    per_file = []
    for path in args.raw:
        ents = load_any(path)
        kept = 0
        for e in ents:
            h = e.get("handle")
            if not h:
                continue
            if h in seen:
                dup.append(h)
                continue
            seen.add(h)
            x, y = get_pos(e)
            rec = {"handle": h, "block_name": e.get("block_name", ""),
                   "name": get_attr(e), "layer": e.get("layer", ""),
                   "x": x, "y": y}
            if rec["name"] in name_map:
                devices.append(rec)
            else:
                non_mapped.append(rec)
            kept += 1
        per_file.append((path, len(ents), kept))

    print("== survey_merge ==")
    for p, n, k in per_file:
        print("  %s: 回执 %d 条, 入库 %d 条" % (p, n, k))
    print("去重剔除: %d 条 %s" % (len(dup), dup if dup else ""))
    print("设备池(规则0映射内): %d" % len(devices))
    print("映射外单列: %d" % len(non_mapped))
    by_layer = Counter(d["layer"] for d in devices)
    print("设备池按图层: %s" % dict(by_layer))
    by_name = Counter(d["name"] for d in devices)
    for nm, c in by_name.most_common():
        print("   %3d  %s -> %s" % (c, nm, name_map[nm]))

    with open(args.out, "w", encoding="utf-8") as f:
        json.dump({"devices": devices, "non_mapped": non_mapped},
                  f, ensure_ascii=False, indent=1)
    print("已写 %s" % args.out)


if __name__ == "__main__":
    main()
