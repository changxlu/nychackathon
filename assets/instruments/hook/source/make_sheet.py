"""Compose already-rendered RGBA views from render_review.py; optional, no GLB edit."""

import argparse
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

D = Path(__file__).resolve().parents[1]
a = argparse.ArgumentParser()
a.add_argument("views", type=Path)
args = a.parse_args()
W, H = 1440, 900
out = Image.new("RGB", (W, H), "#f8faf9")
d = ImageDraw.Draw(out)


def font(size, bold=False, mono=False):
    return ImageFont.truetype(
        (
            "DejaVuSansMono.ttf"
            if mono
            else ("DejaVuSans-Bold.ttf" if bold else "DejaVuSans.ttf")
        ),
        size,
    )


def tx(x, y, text, size, c="#183239", bold=False, mono=False):
    d.text((x, y), text, font=font(size, bold, mono), fill=c)


def tile(name, box, bg):
    x, y, w, h = box
    d.rectangle((x, y, x + w - 1, y + h - 1), fill=bg)
    im = Image.open(args.views / (name + ".png")).convert("RGBA")
    bb = im.getchannel("A").getbbox()
    assert bb and bb[0] > 0 and bb[1] > 0 and bb[2] < im.width and bb[3] < im.height, (
        name,
        bb,
    )
    im = im.crop(bb)
    im.thumbnail((w - 48, h - 28), Image.Resampling.LANCZOS)
    out.paste(
        im, (x + (w - im.width) // 2, y + (h - im.height) // 2), im.getchannel("A")
    )


tx(54, 31, "INSTRUMENT LIBRARY  /  CHOLE_CVS", 17, "#15776e", mono=True)
tx(54, 60, "Fixed L-hook", 53, bold=True)
tx(1020, 47, "GEOMETRY REVIEW   /   01", 20, "#355259", mono=True)
tx(1020, 78, "Training asset · Not for clinical use", 16, "#53696b")
d.line((54, 140, 1386, 140), fill="#b9caca", width=2)
tx(54, 161, "01    FULL INSTRUMENT", 17, "#15776e", mono=True)
tx(1012, 161, "+Z distal     |     unit scale", 16, "#52676b", mono=True)
tile("whole", (54, 198, 1332, 186), "#edf2f1")
tx(54, 417, "02    HANDPIECE", 16, "#15776e", mono=True)
tx(756, 417, "03    WORKING END", 16, "#15776e", mono=True)
tile("grip", (54, 454, 652, 233), "#edf2f1")
tile("patch", (756, 454, 630, 233), "#edf2f1")
tx(54, 704, "Fixed contoured shell and grip panels.", 20)
tx(756, 704, "Orange: eligible faces in this QA view only.", 20)
d.line((54, 764, 1386, 764), fill="#b9caca", width=2)
for x, tag, val in [
    (54, "AXIAL REACH", "353.2 mm"),
    (375, "STRAIGHT SHAFT", "Ø5 × 325.5 mm"),
    (755, "INNER RADIUS", "0.90 mm"),
    (1090, "ACTIVE SURFACE", "5.416 mm²"),
]:
    tx(x, 788, tag, 15, "#15776e", mono=True)
    tx(x, 818, val, 30, bold=True)
out.save(D / "companion/verification/inspection.png", optimize=True)
