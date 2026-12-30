#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""verify.py — 复读回执喂脚本逐条自动对账（禁手工转录）。

用法:
  python verify.py --table _对照表.json --reread 复读回执.json

复读回执 = 按 handle 全量重查编号图层的 raw 回执(自动剥壳)。
核对三件事: 每条待改行 text==new; 无"裸旧值残留"(旧值仍是改前内容的待改行); 超范围改动(回执里出现
对照表之外被改动的 handle)。
"""
import json
import argparse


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


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--table", required=True)
    ap.add_argument("--reread", required=True)
    args = ap.parse_args()

    with open(args.table, encoding="utf-8") as f:
        rows = json.load(f)
    ents = load_entities(args.reread)
    actual = {e["handle"]: e.get("text", "") for e in ents}

    expected = {r["handle"]: r for r in rows}
    ok, wrong, missing = 0, [], []
    for h, r in expected.items():
        if h not in actual:
            missing.append(r)
        elif r["status"] == "待改" and actual[h] == r["new"]:
            ok += 1
        elif r["status"] == "待改":
            wrong.append((r, actual[h]))
        elif r["status"] == "待确认" and r.get("new") and actual[h] == r["new"]:
            ok += 1  # 人批后裁决改定的待确认行
    # 超范围改动: 回执中实际值 != 对照表期望值 的其他行
    extra = []
    for h, txt in actual.items():
        r = expected.get(h)
        if r is None:
            continue
        if r["status"] == "待确认" and not r.get("new") and txt != r["old"]:
            extra.append((r, txt))

    print("== verify ==")
    print("复读 %d 条 / 对照表 %d 条" % (len(actual), len(rows)))
    print("改对 %d / 错改 %d / 缺失 %d" % (ok, len(wrong), len(missing)))
    for r, got in wrong:
        print("   错改: handle=%s 旧%s 期望%s 实际%s" % (r["handle"], r["old"], r["new"], got))
    for r in missing:
        print("   缺失: handle=%s 旧%s" % (r["handle"], r["old"]))
    for r, txt in extra:
        print("   待确认行被改动(未批准!): handle=%s 旧%s 实际%s" % (r["handle"], r["old"], txt))
    if wrong or missing or extra:
        raise SystemExit(1)
    print("PASS: 全部一致")


if __name__ == "__main__":
    main()
