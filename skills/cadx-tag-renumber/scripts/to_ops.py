#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""to_ops.py — 对照表脚本直出 gcad/acad batch_execute ops 数组（禁手抄转写）。

用法:
  python to_ops.py --table _对照表.json --out _ops.json [--include-pending]

默认只导出 status="待改" 行(待确认行永不进批次——安全铁律)。
输出: {"ops":[{"cmd":"modify_text","params":{"handle":"...","text":"..."}}, ...]}
"""
import json
import argparse


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--table", required=True, help="_对照表.json")
    ap.add_argument("--out", required=True, help="输出 ops JSON")
    ap.add_argument("--include-pending", action="store_true",
                    help="显式包含待确认行(仅在人批后裁决改定时使用)")
    args = ap.parse_args()

    with open(args.table, encoding="utf-8") as f:
        rows = json.load(f)

    picked = [r for r in rows if r["status"] == "待改"]
    if args.include_pending:
        picked += [r for r in rows if r["status"] == "待确认" and r.get("new")]

    ops = [{"cmd": "modify_text", "params": {"handle": r["handle"], "text": r["new"]}}
           for r in picked]
    with open(args.out, "w", encoding="utf-8") as f:
        json.dump({"ops": ops}, f, ensure_ascii=False, indent=1)

    skipped = len(rows) - len(picked)
    print("== to_ops ==")
    print("导出 %d 条 ops (跳过 %d 条未批准行)" % (len(ops), skipped))
    print("已写 %s" % args.out)


if __name__ == "__main__":
    main()
