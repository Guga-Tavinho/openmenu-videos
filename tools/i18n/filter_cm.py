"""Drops code fragments and debug-only text from extract_cardmanager.py output."""
import json, re, sys
d = json.load(open(sys.argv[1], encoding="utf-8"))
keep = {}
for k in d:
    t = k.strip()
    if re.search(r";|=>|\bnew\b\s|nameof|\t|0x\{|\{\d:X|\bStringComparison\b|\(\)|\bvar\b|==|\|\||&&|Guid\.|\[\{|\]\s*=", k):
        continue
    if re.match(r"^[\s,.)\]+|&:;=-]", k) or re.search(r"[(\[+]\s*$", k):
        continue
    if re.match(r"^(header|session|Partition|TRACK|INDEX|FILE|REM|CATALOG|Cyclic|Reading sector|Unknown read mode|DEBUG|Debug)", t):
        continue
    if not re.search(r"[A-Za-z]{3}", t):
        continue
    keep[k] = d[k]
json.dump(keep, open(sys.argv[2], "w", encoding="utf-8"), ensure_ascii=False, indent=1)
print(len(d), "->", len(keep), "chars", sum(len(k) for k in keep))
