"""Lists the user-visible string literals in openMenu's C sources (first pass for translation)."""
import re, sys, glob, collections

def literals(src):
    i, n, line = 0, len(src), 1
    out = []
    while i < n:
        c = src[i]
        if c == "\n":
            line += 1; i += 1
        elif src.startswith("//", i):
            j = src.find("\n", i); i = n if j < 0 else j
        elif src.startswith("/*", i):
            j = src.find("*/", i + 2); line += src[i:j].count("\n"); i = j + 2
        elif c == "'":
            i += 1
            while src[i] != "'":
                i += 2 if src[i] == "\\" else 1
            i += 1
        elif c == '"':
            j = i + 1; buf = []
            while src[j] != '"':
                if src[j] == "\\":
                    buf.append(src[j:j+2]); j += 2
                else:
                    buf.append(src[j]); j += 1
            ls = src.rfind("\n", 0, i) + 1; le = src.find("\n", j)
            out.append((line, "".join(buf), src[ls:le]))
            i = j + 1
        else:
            i += 1
    return out

root = sys.argv[1]
skip_ctx = re.compile(r"#include|DBG_PRINT|printf|fopen|strcmp|strncmp|strcasecmp|strstr|ini_|INI|\.(PVR|pvr|DAT|BIN|bin|TXT|txt|png|ADP|FNT|fnt)\b|/cd/|/sd/|/vmu/|BT_STEP|_Static_assert|memcmp")
seen = collections.OrderedDict()
for f in sorted(glob.glob(root + "/ui/*.c")) + [root + "/main.c"] + sorted(glob.glob(root + "/backend/*.c")):
    for line, s, ctx in literals(open(f, encoding="utf-8", errors="replace").read()):
        if not re.search(r"[A-Za-z]{2}", s) or skip_ctx.search(ctx):
            continue
        seen.setdefault(s, f"{f[len(root)+1:]}:{line}")
for s, where in seen.items():
    print(f"{where}\t{s}")
