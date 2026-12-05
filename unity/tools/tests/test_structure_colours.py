"""Checks unity/config/structure_colours.json, the display colours CaseLoader gives case structures. Standard library only.
Run from the repo root:

    python3 -m unittest unity/tools/tests/test_structure_colours.py -v

What it checks:
  1. The file is schema_version 1, every colour is #RRGGBB, no ID or tissue is listed twice, and tissue names are the
     five Contract 1 tissues.
  2. Every structure ID in contracts/ids.json has its own colour, and the file names no ID outside ids.json.
  3. The built-in table in unity/Assets/Scripts/Runtime/Visual/StructureColours.cs (used when the file is missing)
     holds the same values as the file.
  4. Contrast. Every pair of listed structures differs by at least MIN_PAIR_DE (CIEDE2000) for normal colour vision
     and for simulated protanopia and deuteranopia; cystic_duct vs common_bile_duct by at least MIN_DUCT_DE.
     Colour-vision simulation: Machado, Oliveira and Fernandes 2009, severity 1.0 matrices, applied in linear RGB.
     CIEDE2000: Sharma, Wu and Dalal 2005. Flat colours only: Unity shading changes what is seen, so this is a
     floor, not a perception study. Tritanopia is printed by the report but not enforced (rare, under 0.01%).
"""
import json
import math
import re
import unittest
from itertools import combinations
from pathlib import Path

TOOLS = Path(__file__).resolve().parents[1]
UNITY = TOOLS.parent
REPO = UNITY.parent
COLOURS_JSON = UNITY / "config" / "structure_colours.json"
COLOURS_CS = UNITY / "Assets" / "Scripts" / "Runtime" / "Visual" / "StructureColours.cs"
IDS_JSON = REPO / "contracts" / "ids.json"

TISSUES = {"soft", "duct", "vessel", "bone", "rigid"}  # AGENTS.md Contract 1
HEX = re.compile(r"^#[0-9A-Fa-f]{6}$")
MIN_PAIR_DE = 8.0
MIN_DUCT_DE = 25.0
ENFORCED_VISION = ("normal", "protan", "deutan")

# Machado, Oliveira & Fernandes 2009, "A Physiologically-based Model for Simulation of Color Vision Deficiency",
# IEEE TVCG 15(6). Severity 1.0 rows, linear RGB.
CVD = {
    "normal": ((1, 0, 0), (0, 1, 0), (0, 0, 1)),
    "protan": ((0.152286, 1.052583, -0.204868), (0.114503, 0.786281, 0.099216), (-0.003882, -0.048116, 1.051998)),
    "deutan": ((0.367322, 0.860646, -0.227968), (0.280085, 0.672501, 0.047413), (-0.011820, 0.042940, 0.968881)),
    "tritan": ((1.255528, -0.076749, -0.178779), (-0.078411, 0.930809, 0.147602), (0.004733, 0.691367, 0.303900)),
}


def hex_rgb(h):
    return tuple(int(h[i:i + 2], 16) / 255.0 for i in (1, 3, 5))


def to_linear(c):
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4


def to_srgb(c):
    c = min(1.0, max(0.0, c))
    return c * 12.92 if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055


def simulate(rgb, vision):
    lin = [to_linear(c) for c in rgb]
    m = CVD[vision]
    return tuple(to_srgb(sum(m[r][k] * lin[k] for k in range(3))) for r in range(3))


def to_lab(rgb):
    r, g, b = (to_linear(c) for c in rgb)
    x = (0.4124564 * r + 0.3575761 * g + 0.1804375 * b) / 0.95047
    y = (0.2126729 * r + 0.7151522 * g + 0.0721750 * b) / 1.0
    z = (0.0193339 * r + 0.1191920 * g + 0.9503041 * b) / 1.08883

    def f(t):
        return t ** (1 / 3) if t > (6 / 29) ** 3 else t / (3 * (6 / 29) ** 2) + 4 / 29

    fx, fy, fz = f(x), f(y), f(z)
    return 116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz)


def ciede2000(lab1, lab2):
    l1, a1, b1 = lab1
    l2, a2, b2 = lab2
    c_bar = (math.hypot(a1, b1) + math.hypot(a2, b2)) / 2
    g = 0.5 * (1 - math.sqrt(c_bar ** 7 / (c_bar ** 7 + 25 ** 7)))
    a1p, a2p = (1 + g) * a1, (1 + g) * a2
    c1p, c2p = math.hypot(a1p, b1), math.hypot(a2p, b2)
    h1 = math.degrees(math.atan2(b1, a1p)) % 360
    h2 = math.degrees(math.atan2(b2, a2p)) % 360
    dl, dc = l2 - l1, c2p - c1p
    if c1p * c2p == 0:
        dh = 0.0
    else:
        dh = h2 - h1
        if dh > 180:
            dh -= 360
        elif dh < -180:
            dh += 360
    d_h = 2 * math.sqrt(c1p * c2p) * math.sin(math.radians(dh / 2))
    l_bar, cp_bar = (l1 + l2) / 2, (c1p + c2p) / 2
    if c1p * c2p == 0:
        h_bar = h1 + h2
    elif abs(h1 - h2) <= 180:
        h_bar = (h1 + h2) / 2
    elif h1 + h2 < 360:
        h_bar = (h1 + h2 + 360) / 2
    else:
        h_bar = (h1 + h2 - 360) / 2
    t = (1 - 0.17 * math.cos(math.radians(h_bar - 30)) + 0.24 * math.cos(math.radians(2 * h_bar))
         + 0.32 * math.cos(math.radians(3 * h_bar + 6)) - 0.20 * math.cos(math.radians(4 * h_bar - 63)))
    d_theta = 30 * math.exp(-(((h_bar - 275) / 25) ** 2))
    r_c = 2 * math.sqrt(cp_bar ** 7 / (cp_bar ** 7 + 25 ** 7))
    s_l = 1 + 0.015 * (l_bar - 50) ** 2 / math.sqrt(20 + (l_bar - 50) ** 2)
    s_c = 1 + 0.045 * cp_bar
    s_h = 1 + 0.015 * cp_bar * t
    r_t = -math.sin(math.radians(2 * d_theta)) * r_c
    return math.sqrt((dl / s_l) ** 2 + (dc / s_c) ** 2 + (d_h / s_h) ** 2 + r_t * (dc / s_c) * (d_h / s_h))


def delta_e(hex1, hex2, vision):
    return ciede2000(to_lab(simulate(hex_rgb(hex1), vision)), to_lab(simulate(hex_rgb(hex2), vision)))


def load():
    return json.loads(COLOURS_JSON.read_text(encoding="utf-8"))


def cs_table(name):
    """Rows { "a", "#RRGGBB" } of a string[,] field in StructureColours.cs."""
    src = COLOURS_CS.read_text(encoding="utf-8")
    m = re.search(r"static readonly string\[,\] " + name + r"\s*=\s*\{(.*?)\};", src, re.S)
    if not m:
        raise AssertionError(name + " not found in " + str(COLOURS_CS))
    return dict(re.findall(r'\{\s*"([a-z0-9_]+)"\s*,\s*"(#[0-9A-Fa-f]{6})"\s*\}', m.group(1)))


class StructureColoursFile(unittest.TestCase):
    def setUp(self):
        self.data = load()
        self.by_id = {e["id"]: e["colour"] for e in self.data["structures"]}
        self.by_tissue = {e["tissue"]: e["colour"] for e in self.data["tissue"]}

    def test_schema_and_format(self):
        self.assertEqual(self.data["schema_version"], 1)
        ids = [e["id"] for e in self.data["structures"]]
        tissues = [e["tissue"] for e in self.data["tissue"]]
        self.assertEqual(len(ids), len(set(ids)), "an ID is listed twice")
        self.assertEqual(len(tissues), len(set(tissues)), "a tissue is listed twice")
        self.assertTrue(set(tissues) <= TISSUES, "unknown tissue: " + str(set(tissues) - TISSUES))
        for e in self.data["structures"] + self.data["tissue"]:
            self.assertRegex(e["colour"], HEX)
        self.assertRegex(self.data["default"], HEX)

    def test_ids_match_contract(self):
        contract = set(json.loads(IDS_JSON.read_text(encoding="utf-8"))["structures"])
        listed = set(self.by_id)
        self.assertEqual(listed - contract, set(), "IDs not in contracts/ids.json")
        self.assertEqual(contract - listed, set(), "contract IDs without their own colour")

    def test_builtin_table_matches_file(self):
        self.assertEqual({k: v.upper() for k, v in cs_table("BuiltInStructures").items()},
                         {k: v.upper() for k, v in self.by_id.items()})
        self.assertEqual({k: v.upper() for k, v in cs_table("BuiltInTissues").items()},
                         {k: v.upper() for k, v in self.by_tissue.items()})
        m = re.search(r'const string BuiltInDefault = "(#[0-9A-Fa-f]{6})";', COLOURS_CS.read_text(encoding="utf-8"))
        assert m is not None, "BuiltInDefault not found in StructureColours.cs"
        self.assertEqual(m.group(1).upper(), self.data["default"].upper())

    def test_cystic_duct_and_common_bile_duct_stay_apart(self):
        for vision in ENFORCED_VISION:
            d = delta_e(self.by_id["cystic_duct"], self.by_id["common_bile_duct"], vision)
            self.assertGreaterEqual(d, MIN_DUCT_DE, "cystic_duct vs common_bile_duct, %s: dE %.1f" % (vision, d))

    def test_every_pair_is_distinguishable(self):
        low = []
        for a, b in combinations(sorted(self.by_id), 2):
            for vision in ENFORCED_VISION:
                d = delta_e(self.by_id[a], self.by_id[b], vision)
                if d < MIN_PAIR_DE:
                    low.append("%s vs %s, %s: dE %.1f" % (a, b, vision, d))
        self.assertEqual(low, [], "pairs too close")


class ColourMaths(unittest.TestCase):
    def test_ciede2000_reference_pairs(self):
        # Sharma, Wu & Dalal 2005, Table 1, pairs 1, 7 and 17.
        self.assertAlmostEqual(ciede2000((50, 2.6772, -79.7751), (50, 0, -82.7485)), 2.0425, places=4)
        self.assertAlmostEqual(ciede2000((50, 0, 0), (50, -1, 2)), 2.3669, places=4)
        self.assertAlmostEqual(ciede2000((50, 2.5, 0), (73, 25, -18)), 27.1492, places=4)

    def test_identical_colours_have_zero_distance(self):
        for vision in CVD:
            self.assertAlmostEqual(delta_e("#3CC0C0", "#3CC0C0", vision), 0.0, places=9)

    def test_old_palette_fails(self):
        # Before this change both ducts were #CCB847 (tissue "duct"), which must fail the duct check.
        self.assertLess(delta_e("#CCB847", "#CCB847", "normal"), MIN_DUCT_DE)


def report():
    data = load()
    by_id = {e["id"]: e["colour"] for e in data["structures"]}
    rows = []
    for a, b in combinations(sorted(by_id), 2):
        ds = {v: delta_e(by_id[a], by_id[b], v) for v in CVD}
        rows.append((min(ds[v] for v in ENFORCED_VISION), a, b, ds))
    rows.sort()
    for _worst, a, b, ds in rows:
        print("%-30s %-30s " % (a, b) + "  ".join("%s %5.1f" % (v, ds[v]) for v in CVD))


if __name__ == "__main__":
    report()
