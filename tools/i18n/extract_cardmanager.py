"""Lists the user-visible English text of GD MENU Card Manager (WPF + Avalonia).

XAML: Text/Content/Header/Title/ToolTip/Watermark attributes and inline text.
C#: string literals (plain, verbatim, interpolated) and "a" + x + "b"
concatenations, turned into templates where every non-literal piece becomes
{0}, {1}... - the same form Loc.T() matches at runtime.

usage: python extract_cardmanager.py <CardManager/src> > strings.json
"""
import html
import json
import os
import re
import sys

ATTR = re.compile(r'\b(Text|Content|Header|Title|ToolTip|ToolTip\.Tip|Watermark|PlaceholderText|Description)="([^"{][^"]*)"')
INLINE = re.compile(r'<(TextBlock|Run|Label|Button|CheckBox|RadioButton)\b[^>]*>([^<{]+)</')


def looks_like_text(s):
    s = s.strip()
    if len(s) < 2 or not re.search(r"[A-Za-z]{2}", s):
        return False
    if re.fullmatch(r"[\w.\-/\\:]+\.(png|jpg|pvr|dat|bin|ini|json|txt|xml|exe|dll|iso|gdi|cdi|cue|zip|7z|rar|ccd|mds|mdf|img|bmp|axaml|xaml|cs)", s, re.I):
        return False
    if re.fullmatch(r"[A-Z_][A-Z0-9_]+", s) and len(s) > 1 and "_" in s:
        return False  # constant names
    if re.fullmatch(r"[a-z][A-Za-z0-9]+", s) and not " " in s:
        return False  # identifiers / property names
    if re.fullmatch(r"[A-Z][a-z]+[A-Z][A-Za-z]+", s):
        return False  # PascalCase identifiers
    if s.startswith(("http", "pack:", "avares:", "/", "#")) or "\\\\" in s:
        return False
    return True


def unescape_cs(s, verbatim=False):
    if verbatim:
        return s.replace('""', '"')
    return bytes(s, "utf-8").decode("unicode_escape").encode("latin-1").decode("utf-8")


def strip_comments(src):
    out, i, n = [], 0, len(src)
    while i < n:
        if src.startswith("//", i):
            j = src.find("\n", i)
            i = n if j < 0 else j
        elif src.startswith("/*", i):
            j = src.find("*/", i + 2)
            i = n if j < 0 else j + 2
        elif src[i] == '"' or src.startswith(('@"', '$"', '$@"', '@$"'), i):
            m = re.match(r'(\$@|@\$|\$|@)?"', src[i:])
            pre = m.group(1) or ""
            j = i + len(pre) + 1
            verbatim = "@" in pre
            while j < n:
                if verbatim and src.startswith('""', j):
                    j += 2
                elif not verbatim and src[j] == "\\":
                    j += 2
                elif src[j] == '"':
                    break
                else:
                    j += 1
            out.append(src[i:j + 1])
            i = j + 1
        elif src[i] == "'":
            m = re.match(r"'(\\.|[^\\'])'", src[i:])
            if m:
                out.append(m.group(0)); i += len(m.group(0))
            else:
                out.append("'"); i += 1
        else:
            out.append(src[i]); i += 1
    return "".join(out)


LIT = r'(?:\$@|@\$|\$|@)?"(?:""|\\.|[^"\\])*"'
PIECE = r'(?:' + LIT + r'|[A-Za-z_][\w.]*(?:\([^()"]*\))?(?:\.[A-Za-z_]\w*(?:\([^()"]*\))?)*)'
CONCAT = re.compile(LIT + r'(?:\s*\+\s*' + PIECE + r')*')


def to_template(expr):
    parts = re.findall(LIT + r'|' + PIECE, expr)
    text, k = "", 0
    for p in parts:
        m = re.match(r'(\$@|@\$|\$|@)?"(.*)"$', p, re.S)
        if m:
            pre, body = m.group(1) or "", m.group(2)
            verbatim = "@" in pre
            if "$" in pre:
                def sub(mm):
                    nonlocal k
                    r = "{%d}" % k
                    k += 1
                    return r
                body = body.replace("{{", "\x01").replace("}}", "\x02")
                body = re.sub(r"\{[^{}]*\}", sub, body)
                body = body.replace("\x01", "{{").replace("\x02", "}}")
            try:
                text += unescape_cs(body, verbatim)
            except Exception:
                text += body
        else:
            text += "{%d}" % k
            k += 1
    return text


def main(root):
    found = {}
    for dirpath, _, files in os.walk(root):
        if any(x in dirpath for x in (os.sep + "bin", os.sep + "obj", "DiscUtils", "SevenZip")):
            continue
        for f in files:
            path = os.path.join(dirpath, f)
            rel = os.path.relpath(path, root)
            if f.endswith((".xaml", ".axaml")):
                src = open(path, encoding="utf-8-sig").read()
                for m in ATTR.finditer(src):
                    t = html.unescape(m.group(2))
                    if looks_like_text(t):
                        found.setdefault(t, rel)
                for m in INLINE.finditer(src):
                    t = html.unescape(m.group(2)).strip()
                    if looks_like_text(t):
                        found.setdefault(t, rel)
            elif f.endswith(".cs") and ("GDMENUCardManager" in rel):
                src = strip_comments(open(path, encoding="utf-8-sig").read())
                for m in CONCAT.finditer(src):
                    before = src[max(0, m.start() - 40):m.start()]
                    if re.search(r"(DllImport|Regex|nameof|AppSettings\[|GetEnvironmentVariable|Path\.Combine\(|\[\s*)$", before.strip()):
                        continue
                    t = to_template(m.group(0))
                    if looks_like_text(t) and " " in t.strip():
                        found.setdefault(t, rel)
    json.dump({k: "" for k in sorted(found)}, sys.stdout, ensure_ascii=False, indent=1)


if __name__ == "__main__":
    main(sys.argv[1])
