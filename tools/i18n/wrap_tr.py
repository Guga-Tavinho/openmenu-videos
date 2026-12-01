"""Wraps the English literals of runtime-formatted strings (snprintf, strcpy...)
in tr() so openMenu translates them before formatting. Running it twice is
harmless: literals already inside tr() are left alone."""
import re
import sys

CALL = re.compile(r'\b(snprintf|sprintf|strcpy|strncpy)\s*\(')
LIT = re.compile(r'(?<![\w)(])"((?:[^"\\]|\\.)*)"')
WRAPPED = re.compile(r'tr\(\s*$')
SKIP = re.compile(r'DBG|GDEMU|CUSTOM #|BG_[LR]|/%s|%s/|"%s-%d"|HTTP|Host:|RX |TX |Functions=|Transport=|Fields:|'
                  r'Raw CPU|%03X|%02X|%04d-|%02d:%02d|--:--|SERIAL_VMU_SAVES_DIR|DCNOW_PATH|DCNOW_HOST|'
                  r'"%d\.%d|ip_addr|"%\.\*s|"%\.17s|"%s - %|"%s%s"|"\.\.\."')


def wrap_line(line):
    out, last = [], 0
    for m in LIT.finditer(line):
        body = m.group(1)
        before = line[:m.start()]
        out.append(line[last:m.start()])
        if re.search(r"[A-Za-z]{2}", body) and not before.rstrip().endswith("tr("):
            out.append('tr("%s")' % body)
        else:
            out.append(m.group(0))
        last = m.end()
    out.append(line[last:])
    return "".join(out)


for f in sys.argv[1:]:
    lines = open(f, encoding="utf-8").read().split("\n")
    in_call, n = False, 0
    for i, l in enumerate(lines):
        if CALL.search(l):
            in_call = True
        if in_call:
            if not SKIP.search(l):
                new = wrap_line(l)
                if new != l:
                    lines[i] = new
                    n += 1
            if ";" in l:
                in_call = False
    open(f, "w", encoding="utf-8", newline="").write("\n".join(lines))
    print(f, n)
