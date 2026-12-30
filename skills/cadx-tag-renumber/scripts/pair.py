#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""pair.py — 编号↔设备贪心一对一最近邻配对 + 同点叠放检出 + 配对体检。

用法:
  python pair.py --tags 编号全表.json --survey _普查.json --out _配对.json

编号全表 = query_entities(编号图层) 的 raw 回执(自动剥壳), 或已剥壳 entities 数组。
配对算法: 全部 (编号中心, 设备) 候选按距离升序贪心, 设备被认领即出局 → 一设备多号结构性为零。
叠放检出: 已认领设备坐标几乎重合(≤STACK_EPS) → 涉及编号标 stack=true, 转人批裁决(歧义即停)。
体检: 距离分布形状 / 计数自洽 / 一设备多号。任一不过 exit 1。
"""
import json
import math
import argparse
from collections import Counter

STACK_EPS = 1.0  # 同点叠放判定阈值(图面单位): 两设备 insert 距离 ≤ 此值视为叠放


def load_entities(path):
    with open(path, encoding="utf-8") as f:
        obj = json.load(f)
    while isinstance(obj, dict):
        if "raw" in obj and isinstance(obj["raw"], str):
            obj = json.loads(obj["raw"])
        elif "result" in obj:
            obj = obj["result"]
        elif "data" in obj and isinstance(obj["data"], dict):
            obj = obj["data"]
        elif "entities" in obj:
            return obj["entities"]
        else:
            break
    if isinstance(obj, list):
        return obj
    raise SystemExit("无法定位 entities 数组: %s" % path)


def text_center(t):
    return ((t["bounds_min"]["x"] + t["bounds_max"]["x"]) / 2.0,
            (t["bounds_min"]["y"] + t["bounds_max"]["y"]) / 2.0)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--tags", required=True, help="编号全表 raw 回执")
    ap.add_argument("--survey", required=True, help="_普查.json")
    ap.add_argument("--out", required=True, help="输出 _配对.json")
    args = ap.parse_args()

    tags = load_entities(args.tags)
    with open(args.survey, encoding="utf-8") as f:
        survey = json.load(f)
    devices = survey["devices"]

    th = [t["handle"] for t in tags]
    if len(set(th)) != len(th):
        raise SystemExit("编号全表存在重复 handle, 先查数据源")

    # 贪心一对一
    cand = []
    for t in tags:
        cx, cy = text_center(t)
        for li, d in enumerate(devices):
            cand.append((math.hypot(d["x"] - cx, d["y"] - cy), t["handle"], li))
    cand.sort(key=lambda c: c[0])

    tag2dev, taken = {}, {}
    for dist, thandle, li in cand:
        if thandle in tag2dev or li in taken:
            continue
        tag2dev[thandle] = li
        taken[li] = thandle
    assert len(tag2dev) == len(tags)

    # 同点叠放检出: 已认领设备与其他设备坐标重合 → 双方涉及编号都标 stack
    # 注意 taken 的键是设备索引 li(非 handle), 此处必须按索引查
    stack_dev = set()
    for i, d in enumerate(devices):
        if i not in taken:
            continue
        for j, e in enumerate(devices):
            if j != i and math.hypot(d["x"] - e["x"], d["y"] - e["y"]) <= STACK_EPS:
                stack_dev.add(d["handle"])
                stack_dev.add(e["handle"])

    pairs = []
    for t in tags:
        d = devices[tag2dev[t["handle"]]]
        cx, cy = text_center(t)
        pairs.append({
            "tag_handle": t["handle"], "old": t["text"],
            "tx": round(cx, 1), "ty": round(cy, 1),
            "dev_handle": d["handle"],
            "dist": round(math.hypot(d["x"] - cx, d["y"] - cy), 1),
            "name": d["name"], "dev_x": d["x"], "dev_y": d["y"],
            "stack": d["handle"] in stack_dev,
        })

    dists = sorted(p["dist"] for p in pairs)
    p50 = dists[len(dists) // 2]
    p95 = dists[int(len(dists) * 0.95)]
    claimed = {p["dev_handle"] for p in pairs}
    unclaimed = [d for d in devices if d["handle"] not in claimed]
    stacked = [p for p in pairs if p["stack"]]

    print("== pair ==")
    print("配对: %d 编号 <-> %d 设备唯一认领 (设备池 %d)" % (len(pairs), len(claimed), len(devices)))
    print("距离: min=%.0f p50=%.0f p95=%.0f max=%.0f" % (dists[0], p50, p95, dists[-1]))
    ok = True
    if p95 > p50 * 5:
        print("[体检-距离] FAIL: p95/p50 量级跳变, 存在错配嫌疑"); ok = False
    else:
        print("[体检-距离] PASS")
    if len(claimed) != len(pairs):
        print("[体检-一对一] FAIL: %d 设备被多号认领" % (len(pairs) - len(claimed))); ok = False
    else:
        print("[体检-一对一] PASS (贪心保证)")
    print("漏编设备: %d (认领 %d + 漏编 %d = 池 %d %s)" % (
        len(unclaimed), len(claimed), len(unclaimed),
        len(devices), "自洽" if len(claimed) + len(unclaimed) == len(devices) else "不自洽!"))
    for nm, c in Counter(d["name"] for d in unclaimed).most_common():
        print("   漏编 %2d  %s" % (c, nm))
    if stacked:
        print("[叠放检出] %d 条编号涉及同点叠放(≤%.1f) -> 待确认转人批:" % (len(stacked), STACK_EPS))
        for p in stacked:
            print("   旧%s(%s) -> %s %s (%.0f,%.0f) dist=%.0f" % (
                p["old"], p["tag_handle"], p["dev_handle"], p["name"], p["dev_x"], p["dev_y"], p["dist"]))
        print("   处理: 人工裁决各叠放对的编号↔设备配对 → 修正 _配对.json 对应行 dev_handle 并置 stack=false → 重跑 parse_rules 定稿")

    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(pairs, f, ensure_ascii=False, indent=1)
    print("已写 %s" % args.out)
    if not ok:
        raise SystemExit(1)


if __name__ == "__main__":
    main()
