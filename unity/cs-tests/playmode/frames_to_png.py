#!/usr/bin/env python3
"""Convert ReplayFrameRecorder frames (frame_NNNNNN.tga) to PNG and print the ffmpeg command for an mp4.

Standard library only. Reads true-colour TGA (type 2 uncompressed or type 10 run-length encoded,
24 or 32 bits, either row order); writes 8-bit RGB PNG with zlib.

    python3 frames_to_png.py FRAMES_DIR [--out PNG_DIR] [--fps N] [--mp4 OUT.mp4] [--ffmpeg]

PNG_DIR defaults to FRAMES_DIR/png. --fps defaults to the "fps:" line of FRAMES_DIR/frames.txt
(written by the recorder), else 15. ffmpeg is run only with --ffmpeg and only if it is on PATH;
otherwise the command is printed and nothing else happens. Exit code 0 on success, 1 on any bad frame.

The frames carry "REPLAY of <session_id>" and "Not for clinical use. Simulated training task." in
their pixels; this script converts pixels as they are and never removes or crops that notice.
"""
import argparse
import os
import re
import shlex
import shutil
import struct
import subprocess
import sys
import zlib

FRAME_RE = re.compile(r"^frame_(\d{6})\.tga$")


def read_tga(path):
    """Return (width, height, rgb bytes top row first)."""
    with open(path, "rb") as f:
        d = f.read()
    if len(d) < 18:
        raise ValueError("shorter than a TGA header")
    id_len, cmap_type, img_type = d[0], d[1], d[2]
    width, height = struct.unpack_from("<HH", d, 12)
    bits, desc = d[16], d[17]
    if cmap_type != 0 or img_type not in (2, 10):
        raise ValueError("only true-colour TGA (type 2 or 10) is supported, got type %d" % img_type)
    if bits not in (24, 32):
        raise ValueError("only 24 or 32 bits per pixel is supported, got %d" % bits)
    if desc & 0x10:
        raise ValueError("right-to-left TGA is not supported")
    if width < 1 or height < 1:
        raise ValueError("empty image %dx%d" % (width, height))
    step = bits // 8
    pixels = width * height
    p = 18 + id_len
    if img_type == 2:
        need = pixels * step
        if p + need > len(d):
            raise ValueError("pixel data ends early")
        raw = d[p:p + need]
    else:
        out = bytearray()
        done = 0
        while done < pixels:
            if p >= len(d):
                raise ValueError("pixel data ends early")
            head = d[p]
            p += 1
            count = (head & 0x7F) + 1
            if done + count > pixels:
                raise ValueError("more pixels than the header says")
            if head & 0x80:
                if p + step > len(d):
                    raise ValueError("pixel data ends early")
                out += d[p:p + step] * count
                p += step
            else:
                n = count * step
                if p + n > len(d):
                    raise ValueError("pixel data ends early")
                out += d[p:p + n]
                p += n
            done += count
        raw = bytes(out)
    # BGR(A) -> RGB, rows in file order.
    rgb = bytearray(pixels * 3)
    rgb[0::3] = raw[2::step]
    rgb[1::3] = raw[1::step]
    rgb[2::3] = raw[0::step]
    row = width * 3
    top_down = bool(desc & 0x20)
    if top_down:
        return width, height, bytes(rgb)
    flipped = bytearray(len(rgb))
    for y in range(height):
        src = (height - 1 - y) * row
        flipped[y * row:(y + 1) * row] = rgb[src:src + row]
    return width, height, bytes(flipped)


def png_bytes(width, height, rgb):
    """8-bit RGB PNG, filter 0 on every row."""
    row = width * 3
    scan = bytearray()
    for y in range(height):
        scan.append(0)
        scan += rgb[y * row:(y + 1) * row]

    def chunk(kind, data):
        c = struct.pack(">I", len(data)) + kind + data
        return c + struct.pack(">I", zlib.crc32(kind + data) & 0xFFFFFFFF)

    ihdr = struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0)
    return (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", ihdr) +
            chunk(b"IDAT", zlib.compress(bytes(scan), 6)) + chunk(b"IEND", b""))


def read_fps(frames_dir):
    info = os.path.join(frames_dir, "frames.txt")
    try:
        with open(info, "r", encoding="utf-8") as f:
            for line in f:
                if line.startswith("fps:"):
                    return int(line.split(":", 1)[1].strip())
    except (OSError, ValueError):
        pass
    return None


def ffmpeg_command(png_dir, fps, mp4):
    return ["ffmpeg", "-y", "-framerate", str(fps), "-i", os.path.join(png_dir, "frame_%06d.png"),
            "-c:v", "libx264", "-pix_fmt", "yuv420p", "-vf", "pad=ceil(iw/2)*2:ceil(ih/2)*2", mp4]


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("frames_dir")
    ap.add_argument("--out", help="PNG folder (default FRAMES_DIR/png)")
    ap.add_argument("--fps", type=int, help="frame rate for the video (default from frames.txt, else 15)")
    ap.add_argument("--mp4", help="video file (default FRAMES_DIR/replay.mp4)")
    ap.add_argument("--ffmpeg", action="store_true", help="run ffmpeg if it is on PATH")
    args = ap.parse_args(argv)

    frames_dir = os.path.abspath(args.frames_dir)
    if not os.path.isdir(frames_dir):
        print("FAIL: not a folder: %s" % frames_dir)
        return 1
    names = sorted(n for n in os.listdir(frames_dir) if FRAME_RE.match(n))
    if not names:
        print("FAIL: no frame_NNNNNN.tga files in %s" % frames_dir)
        return 1
    numbers = [int(FRAME_RE.match(n).group(1)) for n in names]
    if numbers != list(range(len(numbers))):
        print("FAIL: frame numbers are not 0..%d without gaps (ffmpeg would stop at the first gap)" % (len(numbers) - 1))
        return 1

    png_dir = os.path.abspath(args.out) if args.out else os.path.join(frames_dir, "png")
    os.makedirs(png_dir, exist_ok=True)
    for n in os.listdir(png_dir):  # stale PNGs from a longer earlier run would end up in the video
        if re.match(r"^frame_\d{6}\.png$", n) and n[:-4] + ".tga" not in names:
            os.remove(os.path.join(png_dir, n))

    bad = 0
    size = None
    for n in names:
        src = os.path.join(frames_dir, n)
        try:
            w, h, rgb = read_tga(src)
        except (OSError, ValueError) as e:
            print("BAD %s: %s" % (n, e))
            bad += 1
            continue
        if size is None:
            size = (w, h)
        elif size != (w, h):
            print("BAD %s: %dx%d, first frame is %dx%d" % (n, w, h, size[0], size[1]))
            bad += 1
            continue
        dst = os.path.join(png_dir, n[:-4] + ".png")
        with open(dst + ".part", "wb") as f:
            f.write(png_bytes(w, h, rgb))
        os.replace(dst + ".part", dst)

    fps = args.fps or read_fps(frames_dir) or 15
    mp4 = os.path.abspath(args.mp4) if args.mp4 else os.path.join(frames_dir, "replay.mp4")
    cmd = ffmpeg_command(png_dir, fps, mp4)
    print("converted %d of %d frame(s) to %s (%s)" % (len(names) - bad, len(names), png_dir,
                                                     "%dx%d" % size if size else "no size"))
    print("ffmpeg command:")
    print("  " + " ".join(shlex.quote(c) for c in cmd))
    if bad:
        print("FAIL: %d bad frame(s); not running ffmpeg" % bad)
        return 1
    if args.ffmpeg:
        if shutil.which("ffmpeg") is None:
            print("ffmpeg is not on PATH: run the command above where it is installed")
        else:
            r = subprocess.run(cmd)
            if r.returncode != 0:
                print("FAIL: ffmpeg exited with %d" % r.returncode)
                return 1
            print("wrote %s" % mp4)
    return 0


if __name__ == "__main__":
    sys.exit(main())
