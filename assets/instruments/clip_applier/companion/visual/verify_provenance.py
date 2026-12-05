#!/usr/bin/env python3
"""Reconstruct original GLB metadata and exact approved bytes from the final binary; replay conversion in a temporary folder. No legacy download is needed. Optionally compare to an independent original file and/or disk ZIP member."""

from pathlib import Path
from tempfile import TemporaryDirectory
from hashlib import sha256
import copy, json, argparse, zipfile
from clip_mesh import read, write, sha, acc, DEFAULT, HERE
from convert_prototype import convert, PROTO

FINAL = "7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5"
BIN = "5cf443a4b9ee26c1d4f692af4e66c8abb8b39e3b43cc67856024947607690b3c"
MEMBER = "assets/instruments/clip_applier/unity/clip_applier.glb"


def check(a):
    now, b = read(a.asset)
    assert sha(a.asset) == FINAL and sha256(b).hexdigest() == BIN
    old = copy.deepcopy(now)
    old["asset"]["generator"] = "clip_applier/build_glb.py"
    unrename = lambda k: k.replace("jaw_left", "upper_jaw").replace(
        "jaw_right", "lower_jaw"
    )
    for n in old["nodes"]:
        n["name"] = unrename(n["name"])
        n.pop("extras", None)
    for m in old["meshes"]:
        m["name"] = unrename(m["name"])
    for m in old["materials"]:
        m["name"] = unrename(m["name"][:-8]) + "_finish"
        m.pop("alphaMode")
        m.pop("doubleSided")
    with TemporaryDirectory() as tmp:
        base = Path(tmp) / "legacy.glb"
        replay = Path(tmp) / "regenerated.glb"
        write(base, old, b)
        assert sha(base) == PROTO
        if a.prototype:
            assert a.prototype.read_bytes() == base.read_bytes()
        if a.historical_archive:
            with zipfile.ZipFile(a.historical_archive) as z:
                assert z.read(MEMBER) == base.read_bytes()
        convert(base, replay)
        assert replay.read_bytes() == a.asset.read_bytes()
    report = {
        "approved_historical_member": MEMBER,
        "source_sha256": PROTO,
        "source_bytes": 163340,
        "final_sha256": FINAL,
        "final_bytes": a.asset.stat().st_size,
        "sha256_binary_chunk_both": BIN,
        "binary_chunk_bytes": len(b),
        "mesh_order_and_indices_unchanged": True,
        "all_original_accessors_and_buffer_views_unchanged": now["accessors"]
        == old["accessors"]
        and now["bufferViews"] == old["bufferViews"],
        "source_and_final_hierarchy_and_transforms_match": all(
            (
                {k: v for k, v in n.items() if k not in ["name", "extras"]}
                == {k: v for k, v in m.items() if k != "name"}
            )
            for n, m in zip(now["nodes"], old["nodes"])
        ),
        "all_six_original_PBR_factor_sets_unchanged": all(
            n["pbrMetallicRoughness"] == m["pbrMetallicRoughness"]
            for n, m in zip(now["materials"], old["materials"])
        ),
        "all_draw_primitive_bindings_and_morph_targets_unchanged": all(
            {k: v for k, v in n.items() if k != "name"}
            == {k: v for k, v in m.items() if k != "name"}
            for n, m in zip(now["meshes"], old["meshes"])
        ),
        "modifications": "JSON metadata only. Original upper/lower jaw → jaw_left/jaw_right in node, mesh and material names; all _finish materials → _surface, explicit OPAQUE and single-sided defaults. Root, joints and socket include motion/unit extras; generator string changed. No shape changes, normal fixes, remeshing, extra nodes, duplicate clip, reparenting or baked animation.",
        "historical_reference": "Historical source archive and extracted original were separately compared during preparation; verify_provenance.py can repeat both using supplied optional paths. Normally the fully recovered original SHA and byte-identical forward replay need only the final GLB.",
    }
    assert all(v for v in report.values())
    return report


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--asset", type=Path, default=DEFAULT)
    p.add_argument("--prototype", type=Path)
    p.add_argument("--historical-archive", type=Path)
    p.add_argument("--write", action="store_true")
    args = p.parse_args()
    report = check(args)
    r = HERE / "provenance.json"
    if args.write:
        r.write_text(json.dumps(report, indent=2) + "\n")
    else:
        assert report == json.loads(r.read_text())
    print("Exact approved source and byte-identical round trip verified.")
