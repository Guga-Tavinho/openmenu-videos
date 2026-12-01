#!/usr/bin/env python3
"""
omv_tool.py - conversor de videos para o openMenu (Dreamcast).

Gera clipes .OMV (frames VQ + audio AICA ADPCM intercalados) e o pacote
VIDEO.DAT que vai dentro da imagem do menu, ao lado de BOX.DAT.

Comandos:
  encode  <video> -o <saida.omv>        converte um video
  build   <pasta> -o VIDEO.DAT          converte todos os videos da pasta
                                        (nome do arquivo = serial, ex. T8119N.mp4)
                                        e ja monta o pacote
  pack    <pasta com .omv> -o VIDEO.DAT monta o pacote a partir de .omv prontos
  info    <arquivo .omv ou VIDEO.DAT>   mostra o conteudo
  preview <arquivo .omv> -o <pasta>     decodifica alguns frames em PNG

Requer: Python 3.9+, numpy, ffmpeg/ffprobe no PATH. Pillow so para 'preview'.
O formato esta descrito em docs/OMV_FORMAT.md.
"""

import argparse
import json
import math
import os
import struct
import subprocess
import sys
import time

import numpy as np

SECTOR = 2048
CLIP_MAGIC = b"OMV1"
PACK_MAGIC = b"OMVP"
PACK_VERSION = 1
INDEX_ENTRY = struct.Struct("<16sIIII")  # id, start_sector, sector_count, frame_count, reserved
CLIP_HEADER = struct.Struct("<4sHHHHIIHHIHHI")
# magic, width, height, fps_num, fps_den, frame_count, audio_rate, audio_channels,
# chunk_sectors, video_bytes, display_w, display_h, flags
FLAG_LOOP = 1
CODEBOOK_BYTES = 256 * 4 * 2
VIDEO_EXTS = (".mp4", ".mkv", ".avi", ".mov", ".webm", ".m4v", ".mpg", ".mpeg", ".wmv", ".flv")


# --------------------------------------------------------------------------
# PVR twiddle (Morton) order: bit 0 = y, bit 1 = x, bit 2 = y, ...
# --------------------------------------------------------------------------
def twiddle_table(n):
    """Returns an (n, n) array t where t[y, x] is the twiddled position."""
    def spread(v):
        r = np.zeros_like(v)
        for b in range(16):
            r |= ((v >> b) & 1) << (2 * b)
        return r
    ys, xs = np.mgrid[0:n, 0:n].astype(np.int64)
    return spread(ys) | (spread(xs) << 1)


def rgb_to_565(rgb):
    rgb = np.clip(np.rint(rgb), 0, 255).astype(np.uint16)
    return ((rgb[..., 0] >> 3) << 11) | ((rgb[..., 1] >> 2) << 5) | (rgb[..., 2] >> 3)


def rgb565_to_rgb(v):
    v = v.astype(np.uint32)
    r = (v >> 11) & 31
    g = (v >> 5) & 63
    b = v & 31
    return np.stack([(r << 3) | (r >> 2), (g << 2) | (g >> 4), (b << 3) | (b >> 2)], axis=-1).astype(np.uint8)


# --------------------------------------------------------------------------
# VQ encoder (k-means, 256 codewords of 2x2 RGB565 texels)
# --------------------------------------------------------------------------
class VQEncoder:
    def __init__(self, size, seed=1):
        self.size = size
        self.bn = size // 2
        self.tw = twiddle_table(self.bn).reshape(-1)
        self.codebook = None
        self.rng = np.random.default_rng(seed)

    def frame_to_vectors(self, frame):
        # frame (H, W, 3) -> (N, 12), texel order inside a block:
        # (x0,y0), (x0,y1), (x1,y0), (x1,y1)  == twiddled order of a 2x2 block
        bn = self.bn
        f = frame.reshape(bn, 2, bn, 2, 3)          # by, dy, bx, dx, c
        f = f.transpose(0, 2, 3, 1, 4)              # by, bx, dx, dy, c
        return f.reshape(bn * bn, 12).astype(np.float32)

    @staticmethod
    def _assign(x, x2, c):
        # |x|^2 is constant per row, so it does not change the argmin
        d = x @ (-2.0 * c.T).astype(np.float32)
        d += (c * c).sum(1).astype(np.float32)[None, :]
        lab = d.argmin(1)
        return lab, d[np.arange(len(x)), lab] + x2

    def encode(self, frame, iters):
        x = self.frame_to_vectors(frame)
        x2 = (x * x).sum(1)
        if self.codebook is None:
            pick = self.rng.choice(len(x), 256, replace=False)
            c = x[pick].copy()
            iters = max(iters, 16)
        else:
            c = self.codebook.copy()
        for _ in range(iters):
            lab, err = self._assign(x, x2, c)
            counts = np.bincount(lab, minlength=256).astype(np.float32)
            sums = np.stack([np.bincount(lab, weights=x[:, d], minlength=256) for d in range(12)],
                            axis=1).astype(np.float32)
            used = counts > 0
            c[used] = sums[used] / counts[used, None]
            empty = np.flatnonzero(~used)
            if len(empty):
                worst = np.argsort(err)[-len(empty):]
                c[empty] = x[worst]
        # final assignment against the RGB565-rounded codebook
        c565 = rgb_to_565(c.reshape(256, 4, 3))                 # (256, 4)
        cq = rgb565_to_rgb(c565).reshape(256, 12).astype(np.float32)
        lab, _ = self._assign(x, x2, cq)
        self.codebook = c
        idx = np.empty(len(lab), np.uint8)
        idx[self.tw] = lab
        return c565.astype("<u2").tobytes() + idx.tobytes()


def vq_decode(data, size):
    """Software decode of one VQ texture (used by preview/tests)."""
    bn = size // 2
    cb = np.frombuffer(data[:CODEBOOK_BYTES], "<u2").reshape(256, 4)
    idx_tw = np.frombuffer(data[CODEBOOK_BYTES:CODEBOOK_BYTES + bn * bn], np.uint8)
    lab = idx_tw[twiddle_table(bn).reshape(-1)]                 # linear block order
    tex = rgb565_to_rgb(cb[lab])                                  # (N, 4, 3) order dx,dy
    tex = tex.reshape(bn, bn, 2, 2, 3).transpose(0, 3, 1, 2, 4)   # by, dy, bx, dx, c
    return tex.reshape(size, size, 3)


# --------------------------------------------------------------------------
# AICA (Yamaha) 4-bit ADPCM - same algorithm as GD MENU Card Manager's BGM
# --------------------------------------------------------------------------
_INDEX_SCALE = [230, 230, 230, 230, 307, 409, 512, 614] * 2
_DIFF = [1, 3, 5, 7, 9, 11, 13, 15, -1, -3, -5, -7, -9, -11, -13, -15]


def _tdiv(a, b):
    q = abs(a) // abs(b)
    return q if (a >= 0) == (b > 0) else -q


class AdpcmEncoder:
    def __init__(self):
        self.pred = 0
        self.step = 127

    def encode(self, s):
        delta = s - self.pred
        n = min(7, (abs(delta) * 4) // self.step)
        if delta < 0:
            n += 8
        self.pred += _tdiv(self.step * _DIFF[n], 8)
        self.pred = max(-32768, min(32767, self.pred))
        self.step = max(127, min(24576, (self.step * _INDEX_SCALE[n]) >> 8))
        return n


def encode_adpcm_chunk(pcm, encoders):
    """pcm: int16 array (frames, channels). Encoders keep state between calls so
    the stream stays continuous across chunks. Stereo: one frame per byte, left in
    the high nibble (what KOS snd_adpcm_split expects). Mono: two samples per byte,
    low nibble first."""
    out = bytearray()
    if len(encoders) == 2:
        el, er = encoders
        for l, r in pcm.tolist():
            out.append((el.encode(l) << 4) | er.encode(r))
    else:
        e = encoders[0]
        s = pcm[:, 0].tolist()
        for i in range(0, len(s) - 1, 2):
            out.append(e.encode(s[i]) | (e.encode(s[i + 1]) << 4))
    return bytes(out)


# --------------------------------------------------------------------------
# ffmpeg helpers
# --------------------------------------------------------------------------
def probe(path):
    r = subprocess.run(["ffprobe", "-v", "error", "-show_streams", "-show_format", "-of", "json", path],
                       capture_output=True, text=True)
    if r.returncode != 0:
        raise SystemExit(f"ffprobe falhou em {path}: {r.stderr.strip()}")
    return json.loads(r.stdout)


def read_video_frames(path, size, fps, start, duration):
    # The whole frame is squeezed into the square texture; the player draws it
    # back at the original aspect (display_w:display_h from the header).
    vf = f"fps={fps},scale={size}:{size}:flags=lanczos"
    cmd = ["ffmpeg", "-v", "error", "-ss", str(start), "-t", str(duration), "-i", path,
           "-vf", vf, "-pix_fmt", "rgb24", "-f", "rawvideo", "-"]
    p = subprocess.Popen(cmd, stdout=subprocess.PIPE)
    fsz = size * size * 3
    while True:
        buf = p.stdout.read(fsz)
        if len(buf) < fsz:
            break
        yield np.frombuffer(buf, np.uint8).reshape(size, size, 3)
    p.wait()


def read_audio(path, rate, channels, start, duration):
    cmd = ["ffmpeg", "-v", "error", "-ss", str(start), "-t", str(duration), "-i", path,
           "-vn", "-ac", str(channels), "-ar", str(rate), "-f", "s16le", "-"]
    r = subprocess.run(cmd, capture_output=True)
    if r.returncode != 0 or not r.stdout:
        return None
    return np.frombuffer(r.stdout, "<i2").reshape(-1, channels)


# --------------------------------------------------------------------------
# Clip writer
# --------------------------------------------------------------------------
def pad_sector(b):
    rem = len(b) % SECTOR
    return b if rem == 0 else b + bytes(SECTOR - rem)


def audio_bounds(i, rate, fps_num, fps_den, channels):
    # sample index where chunk i starts; even for mono so bytes stay whole
    s = (i * rate * fps_den) // fps_num
    return s & ~1 if channels == 1 else s


def encode_clip(src, dst, size=256, fps=20, duration=15.0, start=0.0, audio_rate=22050,
                channels=2, no_audio=False, iters=6, loop=True, quiet=False):
    if size not in (64, 128, 256, 512):
        raise SystemExit("--size precisa ser 64, 128, 256 ou 512")
    info = probe(src)
    vstreams = [s for s in info["streams"] if s.get("codec_type") == "video"]
    astreams = [s for s in info["streams"] if s.get("codec_type") == "audio"]
    if not vstreams:
        raise SystemExit(f"{src}: nenhum stream de video")
    vs = vstreams[0]
    dw, dh = int(vs["width"]), int(vs["height"])
    sar = vs.get("sample_aspect_ratio", "1:1")
    try:
        sn, sd = (int(v) for v in sar.split(":"))
        if sn > 0 and sd > 0:
            dw = dw * sn // sd
    except ValueError:
        pass
    g = math.gcd(dw, dh)
    disp_w, disp_h = dw // g, dh // g
    while disp_w > 0xFFFF or disp_h > 0xFFFF:
        disp_w //= 2
        disp_h //= 2

    total = float(info["format"].get("duration", duration))
    duration = max(0.1, min(duration, total - start)) if total > start else duration

    has_audio = bool(astreams) and not no_audio
    pcm = read_audio(src, audio_rate, channels, start, duration) if has_audio else None
    if pcm is None:
        has_audio = False
    else:
        # Short fades so a looping clip does not click: the decoder state at the
        # end of the clip lands close to the encoder's starting state.
        pcm = pcm.astype(np.float32)
        fi, fo = min(len(pcm), audio_rate // 100), min(len(pcm), audio_rate // 20)
        pcm[:fi] *= np.linspace(0, 1, fi, dtype=np.float32)[:, None]
        pcm[len(pcm) - fo:] *= np.linspace(1, 0, fo, dtype=np.float32)[:, None]
        pcm = np.rint(pcm).astype(np.int16)

    video_bytes = CODEBOOK_BYTES + (size // 2) ** 2
    video_sectors = -(-video_bytes // SECTOR)
    chunk_sectors = video_sectors + (1 if has_audio else 0)

    if has_audio:
        per_chunk = audio_rate / fps * (channels == 2 and 1 or 0.5)
        if per_chunk + 4 > SECTOR:
            raise SystemExit(f"audio nao cabe no setor por frame ({per_chunk:.0f} bytes). "
                             f"Aumente --fps ou reduza --audio-rate.")

    enc = VQEncoder(size)
    adpcm = [AdpcmEncoder() for _ in range(channels)]
    chunks = []
    t0 = time.time()
    n = 0
    for frame in read_video_frames(src, size, fps, start, duration):
        chunk = pad_sector(enc.encode(frame, iters))
        if has_audio:
            a0 = audio_bounds(n, audio_rate, fps, 1, channels)
            a1 = audio_bounds(n + 1, audio_rate, fps, 1, channels)
            part = pcm[a0:a1]
            if len(part) < a1 - a0:
                part = np.vstack([part, np.zeros((a1 - a0 - len(part), channels), np.int16)])
            out = encode_adpcm_chunk(part, adpcm)
            chunk += pad_sector(struct.pack("<I", len(out)) + out)
        assert len(chunk) == chunk_sectors * SECTOR
        chunks.append(chunk)
        n += 1
        if not quiet and n % 10 == 0:
            el = time.time() - t0
            print(f"\r  {os.path.basename(src)}: frame {n} ({n / el:.1f} fps)", end="", flush=True)
    if not quiet:
        print()
    if n == 0:
        raise SystemExit(f"{src}: nenhum frame decodificado")

    flags = FLAG_LOOP if loop else 0
    hdr = CLIP_HEADER.pack(CLIP_MAGIC, size, size, fps, 1, n,
                           audio_rate if has_audio else 0, channels if has_audio else 0,
                           chunk_sectors, video_bytes, disp_w, disp_h, flags)
    with open(dst, "wb") as f:
        f.write(pad_sector(hdr))
        for c in chunks:
            f.write(c)
    sz = os.path.getsize(dst)
    rate = chunk_sectors * SECTOR * fps / 1024
    if not quiet:
        print(f"  -> {dst}: {n} frames, {n / fps:.1f}s, {sz / 1048576:.2f} MB, leitura {rate:.0f} KB/s")
    return dst


# --------------------------------------------------------------------------
# Pack
# --------------------------------------------------------------------------
def parse_clip_header(b):
    if len(b) < CLIP_HEADER.size or b[:4] != CLIP_MAGIC:
        return None
    f = CLIP_HEADER.unpack(b[:CLIP_HEADER.size])
    keys = ("magic", "width", "height", "fps_num", "fps_den", "frame_count", "audio_rate",
            "audio_channels", "chunk_sectors", "video_bytes", "display_w", "display_h", "flags")
    return dict(zip(keys, f))


def sanitize_id(name):
    s = os.path.splitext(os.path.basename(name))[0].upper()
    s = "".join(ch for ch in s if ch.isalnum())
    if not s or len(s) > 15:
        raise SystemExit(f"nome invalido para serial: {name!r} (use o serial, ex. T8119N)")
    return s


def build_pack(clips, dst):
    """clips: list of (id, path)."""
    clips = sorted(clips, key=lambda c: c[0])
    ids = [c[0] for c in clips]
    if len(set(ids)) != len(ids):
        raise SystemExit("seriais repetidos no pacote")
    index_sectors = max(1, -(-len(clips) * INDEX_ENTRY.size // SECTOR))
    cur = 1 + index_sectors
    entries = []
    for cid, path in clips:
        with open(path, "rb") as f:
            h = parse_clip_header(f.read(SECTOR))
        if not h:
            raise SystemExit(f"{path} nao e um .omv valido")
        nsec = os.path.getsize(path) // SECTOR
        entries.append((cid, path, cur, nsec, h["frame_count"]))
        cur += nsec
    with open(dst, "wb") as out:
        out.write(pad_sector(struct.pack("<4sIII", PACK_MAGIC, PACK_VERSION, len(entries), index_sectors)))
        idx = b"".join(INDEX_ENTRY.pack(e[0].encode("ascii"), e[2], e[3], e[4], 0) for e in entries)
        out.write(idx + bytes(index_sectors * SECTOR - len(idx)))
        for _, path, _, _, _ in entries:
            with open(path, "rb") as f:
                while True:
                    b = f.read(1 << 20)
                    if not b:
                        break
                    out.write(b)
    print(f"{dst}: {len(entries)} video(s), {os.path.getsize(dst) / 1048576:.1f} MB")


def read_pack_index(path):
    with open(path, "rb") as f:
        h = f.read(SECTOR)
        magic, ver, count, isec = struct.unpack("<4sIII", h[:16])
        if magic != PACK_MAGIC:
            return None
        raw = f.read(isec * SECTOR)
    out = []
    for i in range(count):
        cid, start, nsec, frames, _ = INDEX_ENTRY.unpack_from(raw, i * INDEX_ENTRY.size)
        out.append((cid.rstrip(b"\0").decode(), start, nsec, frames))
    return out


# --------------------------------------------------------------------------
# CLI
# --------------------------------------------------------------------------
def add_encode_args(p):
    p.add_argument("--size", type=int, default=256, help="lado da textura (padrao 256)")
    p.add_argument("--fps", type=int, default=20, help="quadros por segundo (padrao 20)")
    p.add_argument("--duration", type=float, default=15.0, help="segundos maximos (padrao 15)")
    p.add_argument("--start", type=float, default=0.0, help="comeca em N segundos do video")
    p.add_argument("--audio-rate", type=int, default=22050, help="taxa do audio (padrao 22050)")
    p.add_argument("--mono", action="store_true", help="audio mono (metade do tamanho)")
    p.add_argument("--no-audio", action="store_true", help="sem audio")
    p.add_argument("--no-loop", action="store_true", help="nao repetir o video")
    p.add_argument("--iters", type=int, default=6, help="iteracoes do k-means por frame (qualidade)")


def enc_kwargs(a):
    return dict(size=a.size, fps=a.fps, duration=a.duration, start=a.start, audio_rate=a.audio_rate,
                channels=1 if a.mono else 2, no_audio=a.no_audio, iters=a.iters, loop=not a.no_loop)


def main(argv=None):
    ap = argparse.ArgumentParser(description="Videos para o openMenu (Dreamcast)")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p = sub.add_parser("encode", help="converte um video em .omv")
    p.add_argument("input")
    p.add_argument("-o", "--output")
    add_encode_args(p)

    p = sub.add_parser("build", help="converte uma pasta de videos e gera VIDEO.DAT")
    p.add_argument("folder")
    p.add_argument("-o", "--output", default="VIDEO.DAT")
    p.add_argument("--cache", help="pasta para guardar os .omv (padrao: <pasta>/omv)")
    p.add_argument("--force", action="store_true", help="reconverte mesmo se o .omv existir")
    add_encode_args(p)

    p = sub.add_parser("pack", help="junta arquivos .omv em VIDEO.DAT")
    p.add_argument("folder")
    p.add_argument("-o", "--output", default="VIDEO.DAT")

    p = sub.add_parser("info", help="mostra o conteudo de um .omv ou VIDEO.DAT")
    p.add_argument("file")

    p = sub.add_parser("preview", help="salva frames decodificados em PNG")
    p.add_argument("file")
    p.add_argument("-o", "--output", default="preview")
    p.add_argument("--every", type=int, default=20)

    a = ap.parse_args(argv)

    if a.cmd == "encode":
        out = a.output or os.path.splitext(a.input)[0] + ".omv"
        encode_clip(a.input, out, **enc_kwargs(a))

    elif a.cmd == "build":
        cache = a.cache or os.path.join(a.folder, "omv")
        os.makedirs(cache, exist_ok=True)
        clips = []
        for name in sorted(os.listdir(a.folder)):
            if not name.lower().endswith(VIDEO_EXTS):
                continue
            cid = sanitize_id(name)
            dst = os.path.join(cache, cid + ".OMV")
            src = os.path.join(a.folder, name)
            if a.force or not os.path.exists(dst) or os.path.getmtime(dst) < os.path.getmtime(src):
                print(f"[{cid}] convertendo {name}")
                encode_clip(src, dst, **enc_kwargs(a))
            else:
                print(f"[{cid}] ja convertido")
            clips.append((cid, dst))
        if not clips:
            raise SystemExit("nenhum video encontrado (nomeie como <SERIAL>.mp4)")
        build_pack(clips, a.output)

    elif a.cmd == "pack":
        clips = [(sanitize_id(n), os.path.join(a.folder, n)) for n in sorted(os.listdir(a.folder))
                 if n.lower().endswith(".omv")]
        if not clips:
            raise SystemExit("nenhum .omv na pasta")
        build_pack(clips, a.output)

    elif a.cmd == "info":
        idx = read_pack_index(a.file)
        if idx is not None:
            print(f"VIDEO.DAT com {len(idx)} video(s):")
            with open(a.file, "rb") as f:
                for cid, start, nsec, frames in idx:
                    f.seek(start * SECTOR)
                    h = parse_clip_header(f.read(SECTOR))
                    print(f"  {cid:<12} {frames:5d} frames  {h['fps_num']}/{h['fps_den']} fps  "
                          f"{h['width']}x{h['height']}  audio {h['audio_rate']}Hz/{h['audio_channels']}ch  "
                          f"{nsec * SECTOR / 1048576:.2f} MB")
        else:
            with open(a.file, "rb") as f:
                h = parse_clip_header(f.read(SECTOR))
            if not h:
                raise SystemExit("arquivo nao reconhecido")
            for k, v in h.items():
                print(f"  {k}: {v}")
            fps = h["fps_num"] / h["fps_den"]
            print(f"  leitura: {h['chunk_sectors'] * SECTOR * fps / 1024:.0f} KB/s")

    elif a.cmd == "preview":
        from PIL import Image
        os.makedirs(a.output, exist_ok=True)
        with open(a.file, "rb") as f:
            h = parse_clip_header(f.read(SECTOR))
            cs = h["chunk_sectors"] * SECTOR
            for i in range(0, h["frame_count"], a.every):
                f.seek(SECTOR + i * cs)
                img = vq_decode(f.read(cs), h["width"])
                w = h["width"]
                hh = max(1, round(w * h["display_h"] / h["display_w"]))
                Image.fromarray(img).resize((w, hh), Image.BILINEAR).save(
                    os.path.join(a.output, f"frame_{i:05d}.png"))
        print(f"frames salvos em {a.output}")


if __name__ == "__main__":
    main()
