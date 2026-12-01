#!/usr/bin/env python3
"""
montar_gdi_teste.py - monta uma imagem GDI do openMenu para testar no emulador
(Flycast), sem precisar do Dreamcast nem do GDEMU.

Usa os arquivos do GD MENU Card Manager (pasta tools/openMenu: IP.BIN,
menu_data, menu_gdi), troca o 1ST_READ.BIN pelo compilado, acrescenta o
VIDEO.DAT e escreve um OPENMENU.INI com uma lista de jogos de mentira.
A trilha de dados e gerada com xorriso dentro da imagem Docker openmenu-build.

Exemplo:
  python montar_gdi_teste.py --openmenu-tools "C:/.../GDMENUCardManager.Core/tools/openMenu" \
      --bin ../../openMenu/cmake-build-dc-release/bin/1ST_READ.BIN \
      --video VIDEO.DAT -o gdi_teste

Jogos da lista: por padrao, um item por video do VIDEO.DAT e um jogo sem
video (T0000A) para comparar. Use --jogo SERIAL=Nome para escolher.
"""

import argparse
import os
import shutil
import struct
import subprocess
import sys


def video_ids(path):
    with open(path, "rb") as f:
        h = f.read(2048)
        if h[:4] != b"OMVP":
            raise SystemExit(f"{path} nao e um VIDEO.DAT")
        count, isec = struct.unpack("<II", h[8:16])
        raw = f.read(isec * 2048)
    return [raw[i * 32:i * 32 + 16].rstrip(b"\0").decode() for i in range(count)]


def item(n, name, product, folder=""):
    return (f"{n:02d}.name={name}\n{n:02d}.disc=1/1\n{n:02d}.vga=1\n{n:02d}.region=JUE\n"
            f"{n:02d}.version=V1.000\n{n:02d}.date=20261201\n{n:02d}.product={product}\n"
            f"{n:02d}.folder={folder}\n{n:02d}.type=game\n\n")


def main():
    ap = argparse.ArgumentParser(description="GDI de teste do openMenu para emulador")
    ap.add_argument("--openmenu-tools", required=True,
                    help="pasta tools/openMenu do GD MENU Card Manager (tem IP.BIN, menu_data, menu_gdi)")
    ap.add_argument("--bin", required=True, help="1ST_READ.BIN compilado")
    ap.add_argument("--video", help="VIDEO.DAT (opcional)")
    ap.add_argument("--jogo", action="append", default=[], help="SERIAL=Nome (pode repetir)")
    ap.add_argument("--sem-capas", action="store_true",
                    help="nao copia BOX.DAT/ICON.DAT grandes (imagem menor, sem capas)")
    ap.add_argument("--estilo", choices=["LINEDESC", "GRID3", "SCROLL", "FOLDERS"],
                    help="forca o estilo do menu ao ligar (DEFAULTS.INI)")
    ap.add_argument("--tema", default="DEFAULT",
                    help="tema forçado junto com --estilo, ex.: FOLDERS_16 (padrão: DEFAULT)")
    ap.add_argument("--idioma", choices=["EN", "PT_BR"],
                    help="forca o idioma do menu ao ligar (DEFAULTS.INI)")
    ap.add_argument("--protetor", choices=["OFF", "IMAGES", "VIDEOS"],
                    help="liga o protetor de tela ao ligar (DEFAULTS.INI)")
    ap.add_argument("--protetor-tempo", choices=["3", "5", "10"],
                    help="minutos parado antes do protetor de tela (DEFAULTS.INI)")
    ap.add_argument("--docker-image", default="openmenu-build")
    ap.add_argument("-o", "--output", default="gdi_teste")
    a = ap.parse_args()

    tools = os.path.abspath(a.openmenu_tools)
    out = os.path.abspath(a.output)
    stage = os.path.join(out, "_data")
    if os.path.exists(stage):
        shutil.rmtree(stage)
    os.makedirs(out, exist_ok=True)

    skip = {"BOX.DAT", "ICON.DAT"} if a.sem_capas else set()
    shutil.copytree(os.path.join(tools, "menu_data"), stage,
                    ignore=lambda d, names: [n for n in names if n.upper() in skip])
    shutil.copyfile(a.bin, os.path.join(stage, "1ST_READ.BIN"))

    games = []
    if a.jogo:
        for j in a.jogo:
            serial, _, name = j.partition("=")
            games.append((serial.strip(), (name or serial).strip()))
    if a.video:
        shutil.copyfile(a.video, os.path.join(stage, "VIDEO.DAT"))
        if not a.jogo:
            games = [(i, f"Jogo com video {i}") for i in video_ids(a.video)]
            games.append(("T0000A", "Jogo sem video"))
    if not games:
        games = [("T0000A", "Jogo de teste")]

    ini = "[OPENMENU]\n" f"num_items={len(games) + 1}\n\n[ITEMS]\n"
    ini += item(1, "openMenu", "NEODC_1")
    for n, (serial, name) in enumerate(games, start=2):
        ini += item(n, name[:39], serial)
    with open(os.path.join(stage, "OPENMENU.INI"), "w", newline="\r\n") as f:
        f.write(ini)
    if a.estilo or a.idioma or a.protetor or a.protetor_tempo:
        with open(os.path.join(stage, "DEFAULTS.INI"), "w", newline="\r\n") as f:
            f.write("[DEFAULTS]\n")
            if a.estilo:
                f.write(f"STYLE={a.estilo}\nTHEME={a.tema}\n")
            if a.idioma:
                f.write(f"LANGUAGE={a.idioma}\n")
            if a.protetor:
                f.write(f"SCREENSAVER={a.protetor}\n")
            if a.protetor_tempo:
                f.write(f"SCREENSAVER_IDLE={a.protetor_tempo}\n")

    shutil.copyfile(os.path.join(tools, "IP.BIN"), os.path.join(out, "IP.BIN"))
    # xorriso runs inside the toolchain image; the output folder is mounted at /w
    cmd = ["docker", "run", "--rm", "-v", f"{out}:/w", "-w", "/w", a.docker_image,
           "xorriso", "-as", "mkisofs", "-quiet", "-C", "0,45000", "-V", "OPENMENU", "-G", "IP.BIN",
           "-l", "-iso-level", "2", "-o", "track03.iso", "_data"]
    print("gerando track03.iso ...")
    r = subprocess.run(cmd)
    if r.returncode != 0:
        raise SystemExit("xorriso falhou (a imagem Docker openmenu-build existe?)")

    gdi_src = os.path.join(tools, "menu_gdi")
    for t in ("track01.iso", "track02.raw"):
        shutil.copyfile(os.path.join(gdi_src, t), os.path.join(out, t))
    with open(os.path.join(out, "disc.gdi"), "w", newline="\n") as f:
        f.write("3\n1 0 4 2048 track01.iso 0\n2 450 0 2352 track02.raw 0\n3 45000 4 2048 track03.iso 0\n")
    shutil.rmtree(stage)
    os.remove(os.path.join(out, "IP.BIN"))
    size = os.path.getsize(os.path.join(out, "track03.iso")) / 1048576
    print(f"pronto: {os.path.join(out, 'disc.gdi')} ({size:.0f} MB)")
    print("jogos na lista: " + ", ".join(s for s, _ in games))


if __name__ == "__main__":
    sys.exit(main())
