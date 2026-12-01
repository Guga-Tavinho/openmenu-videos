"""Ferramenta de temas do openMenu.

Comandos:
  png2pvr  <imagem.png> <saida.pvr> [--lado esquerdo|direito]
      Converte o fundo de um tema (BG_L 512x512 / BG_R 128x512) para o
      formato PVR do Dreamcast (RGB565). O lado sai do tamanho da imagem.
  pvr2png  <fundo.pvr> <saida.png>
      O caminho inverso, para editar um tema que só tem os .PVR.
  legenda  <pasta_tema_origem> <pasta_tema_destino> --nome NOME [--fonte GDMNUFNT.pvr]
      Copia um tema Folders e troca a legenda dos botões (Launch Disc,
      Previous Folder...) pelo texto em português, desenhado com a fonte do
      próprio menu (a mesma que tem as letras acentuadas).

Exemplo:
  python tools\\tema\\tema.py legenda menu_data\\theme\\FOLDERS menu_data\\theme\\FOLDERS_16 --nome FoldersDefaultPTBR
"""
import argparse
import os
import shutil
import struct
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "i18n"))
import pvrfont  # noqa: E402

# Formato dos fundos que vêm no openMenu: RGB565; o esquerdo é quadrado e
# "twiddled", o direito é retangular e linear.
PIX_RGB565 = 1
DAT_TWIDDLED = 1
DAT_RECT = 9

# A legenda em português, na ordem em que os botões aparecem
LEGENDA_PT = ["Iniciar disco", "Pasta anterior", "Usar cheats", "Sair para a BIOS", "Configurações"]

# Letras acentuadas -> códigos de glifo do openMenu (igual a ui/i18n.c)
ACENTOS = {"á": 0x80, "à": 0x81, "â": 0x82, "ã": 0x83, "é": 0x84, "ê": 0x85, "í": 0x86, "ó": 0x87,
           "ô": 0x88, "õ": 0x89, "ú": 0x8A, "ç": 0x8B, "ü": 0x8C, "Á": 0x8D, "À": 0x8E, "Â": 0x8F,
           "Ã": 0x90, "É": 0x91, "Ê": 0x92, "Í": 0x93, "Ó": 0x94, "Ô": 0x95, "Õ": 0x96, "Ú": 0x97, "Ç": 0x98}


# ---------------------------------------------------------------------------
# PNG <-> PVR
# ---------------------------------------------------------------------------
def pvr_header(w, h, datafmt):
    data = w * h * 2
    # Same layout as the bundled themes: an 8-byte GBIX block, then PVRT
    return (b"GBIX" + struct.pack("<I", 8) + bytes(8)
            + b"PVRT" + struct.pack("<IBBHHH", data + 8, PIX_RGB565, datafmt, 0, w, h))


def rgb_to_565(rgb):
    rgb = rgb.astype(np.uint32)
    return (((rgb[..., 0] >> 3) << 11) | ((rgb[..., 1] >> 2) << 5) | (rgb[..., 2] >> 3)).astype(np.uint16)


def png_to_pvr(png, out):
    img = Image.open(png).convert("RGB")
    w, h = img.size
    if (w, h) == (512, 512):
        datafmt = DAT_TWIDDLED
    elif (w, h) == (128, 512):
        datafmt = DAT_RECT
    else:
        raise SystemExit(f"{png}: {w}x{h}. O fundo esquerdo precisa ter 512x512 e o direito 128x512.")
    t = dict(header=pvr_header(w, h, datafmt), pixfmt=PIX_RGB565, datafmt=datafmt, w=w, h=h,
             px=rgb_to_565(np.asarray(img)))
    pvrfont.write(out, t)


def pvr_to_rgb(path):
    t = pvrfont.read(path)
    if t["pixfmt"] != PIX_RGB565:
        raise SystemExit(f"{path}: formato de cor {t['pixfmt']} não suportado (esperado RGB565)")
    p = t["px"].astype(np.uint32)
    r = ((p >> 11) & 31) * 255 // 31
    g = ((p >> 5) & 63) * 255 // 63
    b = (p & 31) * 255 // 31
    return np.stack([r, g, b], -1).astype(np.uint8)


def pvr_to_png(path, out):
    Image.fromarray(pvr_to_rgb(path), "RGB").save(out)


# ---------------------------------------------------------------------------
# Legenda
# ---------------------------------------------------------------------------
def load_font(path):
    t = pvrfont.read(path)
    on = (t["px"] & 0x8000) != 0  # ARGB1555: bit de alpha
    per_row = t["w"] // 8

    def glyph(code):
        i = code - 32
        y, x = (i // per_row) * 16, (i % per_row) * 8
        return on[y:y + 16, x:x + 8]
    return glyph


def encode(text):
    return [ACENTOS.get(c, ord(c)) for c in text]


def find_legend_lines(full):
    """Linhas de texto branco à direita dos ícones dos botões: (topo, base, x_inicial, x_final)."""
    region = full[60:260, 470:625]
    white = (region > 200).all(-1)
    rows = np.nonzero(white.any(1))[0]
    lines, start = [], None
    for y in range(white.shape[0] + 1):
        on = y < white.shape[0] and white[y].any()
        if on and start is None:
            start = y
        elif not on and start is not None:
            cols = np.nonzero(white[start:y].any(0))[0]
            lines.append((start + 60, y + 60, cols.min() + 470, cols.max() + 470))
            start = None
    # Fica só o texto: as bordas do painel ocupam a largura toda e o círculo da capa é alto
    text = [l for l in lines if l[2] > 471 and 10 <= l[1] - l[0] <= 20]
    # e só o primeiro bloco seguido (a legenda), antes de qualquer outro elemento
    block = text[:1]
    for l in text[1:]:
        if l[0] - block[-1][1] > 12:
            break
        block.append(l)
    return block


def legenda(src, dst, nome, fonte):
    files = {f.upper(): f for f in os.listdir(src)}
    left_png, right_png = files.get("BG_L.PNG"), files.get("BG_R.PNG")
    if left_png and right_png:
        left = np.asarray(Image.open(os.path.join(src, left_png)).convert("RGB")).copy()
        right = np.asarray(Image.open(os.path.join(src, right_png)).convert("RGB")).copy()
    else:
        left = pvr_to_rgb(os.path.join(src, files["BG_L.PVR"]))
        right = pvr_to_rgb(os.path.join(src, files["BG_R.PVR"]))
    full = np.concatenate([left, right], axis=1)  # 640x512

    lines = find_legend_lines(full)
    if len(lines) != len(LEGENDA_PT):
        raise SystemExit(f"esperava {len(LEGENDA_PT)} linhas de legenda, achei {len(lines)}: {lines}")

    glyph = load_font(fonte)
    color = full[lines[0][0]:lines[0][1], lines[0][2]:lines[0][3] + 1]
    color = color[(color > 200).all(-1)].max(0)  # o branco usado na legenda
    for (top, bottom, x0, x1), text in zip(lines, LEGENDA_PT):
        # O texto da fonte começa 2 linhas abaixo do topo da célula em letras como "L"; a célula
        # inteira vai alinhada ao topo da maiúscula original.
        cell_top = top
        full[top - 1:bottom + 1, x0:625] = full[top - 1, x0 - 1]  # apaga com a cor do fundo
        x = x0 - 1  # coluna vazia à esquerda de cada glifo
        for code in encode(text):
            g = glyph(code)
            if x + 8 > 625:
                raise SystemExit(f"'{text}' não cabe na legenda")
            full[cell_top:cell_top + 16, x:x + 8][g] = color
            x += 8

    os.makedirs(dst, exist_ok=True)
    Image.fromarray(full[:, :512]).save(os.path.join(dst, "BG_L.PNG"))
    Image.fromarray(full[:, 512:]).save(os.path.join(dst, "BG_R.PNG"))
    png_to_pvr(os.path.join(dst, "BG_L.PNG"), os.path.join(dst, "BG_L.PVR"))
    png_to_pvr(os.path.join(dst, "BG_R.PNG"), os.path.join(dst, "BG_R.PVR"))

    ini_name = files.get("THEME.INI")
    lines_out = []
    for line in open(os.path.join(src, ini_name), encoding="utf-8").read().splitlines():
        lines_out.append(f"name={nome}" if line.lower().startswith("name=") else line)
    with open(os.path.join(dst, "THEME.INI"), "w", encoding="utf-8", newline="\r\n") as f:
        f.write("\n".join(lines_out) + "\n")
    print(f"tema '{nome}' criado em {dst}")


def main():
    ap = argparse.ArgumentParser(description="Ferramenta de temas do openMenu")
    sub = ap.add_subparsers(dest="cmd", required=True)
    a = sub.add_parser("png2pvr"); a.add_argument("png"); a.add_argument("out")
    a = sub.add_parser("pvr2png"); a.add_argument("pvr"); a.add_argument("out")
    a = sub.add_parser("legenda"); a.add_argument("origem"); a.add_argument("destino")
    a.add_argument("--nome", required=True)
    a.add_argument("--fonte", default=os.path.join(HERE, "..", "..", "CardManager", "src", "GDMENUCardManager.Core",
                                                   "tools", "openMenu", "menu_data", "font", "GDMNUFNT.pvr"))
    args = ap.parse_args()
    if args.cmd == "png2pvr":
        png_to_pvr(args.png, args.out)
    elif args.cmd == "pvr2png":
        pvr_to_png(args.pvr, args.out)
    else:
        if len(args.nome) > 19:
            raise SystemExit("o nome do tema pode ter no máximo 19 letras")
        legenda(args.origem, args.destino, args.nome, args.fonte)


if __name__ == "__main__":
    main()
