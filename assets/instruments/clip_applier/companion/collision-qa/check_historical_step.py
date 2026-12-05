#!/usr/bin/env python3
"""OPTIONAL original CAD provenance check. Usage: python check_historical_step.py PATH_TO_ORIGINAL_parts
Writes evidence to stdout. build123d required. Final-visual QA has no STEP dependency.
"""

from pathlib import Path
from hashlib import sha256
import argparse, json, math
from build123d import import_step

p = argparse.ArgumentParser(description=__doc__)
p.add_argument("parts", type=Path)
args = p.parse_args()
results = []
for side, s in [("upper", 1), ("lower", -1)]:
    file = args.parts / f"clip_applier_{side}_jaw.step"
    part = import_step(str(file))
    assert part.is_valid and len(part.solids()) == 1
    seats = []
    for face in part.faces():
        n = face.normal_at()
        c = face.center()
        if (
            abs(n.Y + s / math.hypot(1, 0.18)) < 1e-8
            and abs(s * c.Y - 0.18 * c.Z - 0.16) < 1e-8
        ):
            edges = [[v.X, v.Y, v.Z] for v in face.vertices()]
            assert len(edges) == 6 and abs(face.area - 11.907591717378141) < 1e-7
            seats.append(
                {
                    "area_mm2": round(face.area, 12),
                    "normal_xyz": [round(n.X, 12), round(n.Y, 12), round(n.Z, 12)],
                    "boundary_vertices_unordered_parent_local_mm": sorted(
                        [list(map(lambda x: round(x, 12), xyz)) for xyz in edges]
                    ),
                }
            )
    assert len(seats) == 1
    results.append(
        {
            "file": file.name,
            "sha256": sha256(file.read_bytes()).hexdigest(),
            "valid_solids": 1,
            "one_finite_bed_face": seats[0],
        }
    )
print(
    json.dumps(
        {
            "purpose": "Direct optional historical STEP check. The deployable polygons/IDs are extracted independently from the hashed final glTF triangles, not copied from these CAD vertices.",
            "jaws": results,
        },
        indent=2,
    )
)
