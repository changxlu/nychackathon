"""Read-only source resolution. Only instrument blobs are read. No network or Git writes."""

import argparse, hashlib, io, json, os, re, struct, subprocess, sys, tempfile, zipfile
from pathlib import Path

MAIN = "30998c5f49e178a15769e6450f820dfae67d45d1"
P147 = "759708f4aec2a2b7e97b97acbeb28f33fddf5df2"
P144 = "e1c856726d9413df1dada0e4bc88343ac898a79a"
VISUAL = {
    "grasper": (
        "grasper_closed.glb",
        195484,
        "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    ),
    "hook": (
        "hook.glb",
        166924,
        "7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85",
    ),
    "clip_applier": (
        "clip_applier_loader.glb",
        164224,
        "6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa",
    ),
    "scissors": (
        "scissors.glb",
        168588,
        "cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1",
    ),
}
MEMBERS = {
    "grasper": {"shaft": ["shaft", "hinge"], "left_jaw": ["jaw_left"], "right_jaw": ["jaw_right"]},
    "hook": {"shaft": ["shaft", "neck"], "bend": ["electrode"]},
    "clip_applier": {
        "shaft": ["shaft", "hinge"],
        "left_jaw": ["jaw_left"],
        "right_jaw": ["jaw_right"],
    },
    "scissors": {
        "shaft": ["shaft", "clevis", "hinge"],
        "left_blade": ["jaw_left"],
        "right_blade": ["jaw_right"],
    },
}
sha = lambda b: hashlib.sha256(b).hexdigest()


def blob(repo, rev, path):
    key = rev + ":" + path
    obj = subprocess.check_output(["git", "-C", str(repo), "rev-parse", key], text=True).strip()
    data = subprocess.check_output(["git", "-C", str(repo), "cat-file", "blob", obj])
    assert hashlib.sha1(b"blob " + str(len(data)).encode() + b"\0" + data).hexdigest() == obj
    return data, dict(commit=rev, path=path, git_blob_sha1=obj, sha256=sha(data))


def lock(repo, t, data):
    name, size, h = VISUAL[t]
    assert (len(data), sha(data)) == (size, h) and data[:4] == b"glTF"
    path = "assets/instruments/" + t + "/"
    spec, s = blob(repo, P147, path + "tool.json")
    spec = json.loads(spec)
    assert spec["visual"] == name
    meta, m = blob(repo, P147, "assets/instruments/PICKUP_STATUS.md")
    assert h.encode() in meta
    frames, f = blob(repo, P147, path + "frames.json")
    out = dict(
        visual_path=path + name,
        visual_bytes=size,
        visual_sha256=h,
        selection=s,
        frames=f,
        acceptance_manifest=m,
        main_pin=MAIN,
    )
    if t == "grasper":
        p, g = blob(repo, MAIN, path + name)
        assert re.search(rb"oid sha256:([0-9a-f]{64})", p).group(1).decode() == h
        assert int(re.search(rb"size (\d+)", p).group(1)) == size
        out["main_lfs_pointer"] = g
    if t == "clip_applier":
        archive, g = blob(repo, MAIN, path + "clip_applier.glb.zip")
        raw = zipfile.ZipFile(io.BytesIO(archive)).read("clip_applier.glb")
        assert sha(raw) == "7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5"
        a = lambda b: b[20 + struct.unpack_from("<I", b, 12)[0] :]
        assert a(raw) == a(data)
        out["original_clip"] = {
            **g,
            "zip_member_sha256": sha(raw),
            "unchanged_bin_chunk_sha256": sha(a(data)),
        }
    return out, spec, json.loads(frames)


def materialize(repo, dest, grasper):
    if dest.exists() and any(dest.iterdir()):
        raise ValueError("Use a new, empty output directory outside the checkout.")
    if dest.resolve().is_relative_to(repo.resolve()):
        raise ValueError("Refusing to hydrate the source checkout.")
    with tempfile.TemporaryDirectory() as td:
        w = Path(td)
        prefix = "assets/instruments/"

        def copy(rev, path, target):
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(blob(repo, rev, prefix + path)[0])
            return target

        def run(src, *args):
            subprocess.run(
                [sys.executable, "-B", str(src), *map(str, args)], check=True, stdout=sys.stderr
            )

        g = grasper or (repo / prefix / "grasper/grasper_closed.glb")
        values = {"grasper": g.read_bytes()}
        hook = copy(P144, "hook/source/build.py", w / "hook/source/build.py")
        run(hook)
        values["hook"] = (w / "hook/hook.glb").read_bytes()
        scr = copy(P147, "scissors/source/build.py", w / "scissors/source/build.py")
        copy(P147, "scissors/source/meshlib.py", scr.with_name("meshlib.py"))
        arch = copy(
            MAIN, "optional-visuals/laparoscopic-instrument-finishes-v1.zip", w / "finish.zip"
        )
        run(scr, "--archive", arch, "--out", w / "scissors")
        values["scissors"] = (w / "scissors/scissors.glb").read_bytes()
        marker = copy(P147, "clip_applier/loader-v2/add_clip_marker.py", w / "add_marker.py")
        frames = copy(P147, "clip_applier/companion/clip_applier_frames.json", w / "frames.json")
        z = blob(repo, MAIN, prefix + "clip_applier/clip_applier.glb.zip")[0]
        raw = w / "original.glb"
        raw.write_bytes(zipfile.ZipFile(io.BytesIO(z)).read("clip_applier.glb"))
        out = w / "marked.glb"
        run(marker, raw, frames, out)
        values["clip_applier"] = out.read_bytes()
        for t, v in values.items():
            lock(repo, t, v)
        for t, v in values.items():
            p = dest / t / VISUAL[t][0]
            p.parent.mkdir(parents=True, exist_ok=True)
            p.write_bytes(v)


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Assertions must be enabled")
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", type=Path, required=True)
    p.add_argument("--dest", type=Path, required=True)
    p.add_argument(
        "--grasper",
        type=Path,
        help="Optional verified hydrated grasper; otherwise uses the checkout copy",
    )
    a = p.parse_args()
    materialize(a.repo, a.dest, a.grasper)
