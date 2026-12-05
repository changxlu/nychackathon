#!/usr/bin/env python3
"""Private, read-only Git fixture hydration. Never writes into the review checkout. Python 3.13 tested."""

import argparse, concurrent.futures, hashlib, io, json, os, re, shutil, subprocess, sys, tarfile, tempfile, urllib.request, zipfile
from pathlib import Path

MAIN = "69cc63df7d9c3062cb56e4356f3798248b5ec2ac"
P139 = "d1006894c552e162aa882533dd9725361b71065e"
P144 = "e1c856726d9413df1dada0e4bc88343ac898a79a"
P147 = "759708f4aec2a2b7e97b97acbeb28f33fddf5df2"
B = "assets/instruments/"
CASES = ("case_001", "case_004")
SID = ("cystic_duct", "cystic_artery")
FIVE = set(SID) | {"common_bile_duct", "common_hepatic_duct", "right_hepatic_artery"}
H = lambda b: hashlib.sha256(b).hexdigest()


def git(repo, *args):
    return subprocess.check_output(["git", "-C", str(repo), *args])


def blob(repo, rev, path):
    return git(repo, "show", f"{rev}:{path}")


def lock(repo, rev, path):
    z = re.fullmatch(
        rb"version https://git-lfs.github.com/spec/v1\noid sha256:([0-9a-f]{64})\nsize (\d+)\n?",
        blob(repo, rev, path),
    )
    assert z, path
    return z[1].decode(), int(z[2])


def private_dir(path, repo):
    path = path.resolve()
    assert (
        Path("/tmp") in path.parents
        and not path.is_relative_to(repo.resolve())
        and not repo.resolve().is_relative_to(path)
    ), "private path outside checkout under /tmp required"
    anchor = next(p for p in [path, *path.parents] if p.exists())
    probe = subprocess.run(
        ["git", "-C", str(anchor), "rev-parse", "--git-dir"], capture_output=True
    )
    assert probe.returncode != 0, "cache/output cannot be within a Git repository"
    path.mkdir(parents=True, exist_ok=True)
    assert path.stat().st_uid == os.getuid()
    os.chmod(path, 0o700)
    return path


def save(p, b):
    p.parent.mkdir(parents=True, exist_ok=True)
    fd, name = tempfile.mkstemp(dir=p.parent)
    os.close(fd)
    t = Path(name)
    try:
        t.write_bytes(b)
        os.replace(t, p)
    finally:
        t.unlink(missing_ok=True)


def material(repo, cache, paths, roots, media):
    common = Path(
        git(repo, "rev-parse", "--path-format=absolute", "--git-common-dir")
        .decode()
        .strip()
    )

    def one(rel):
        oid, size = lock(repo, MAIN, rel)
        dst = cache / rel
        obj = cache / "objects" / oid
        candidates = [
            dst,
            obj,
            common / "lfs/objects" / oid[:2] / oid[2:4] / oid,
            repo / rel,
        ]
        for root in roots:
            candidates += [
                root / oid,
                root / rel,
                root / oid[:2] / oid[2:4] / oid,
                root / Path(rel).name,
            ]
        for p in candidates:
            if p.is_file() and p.stat().st_size == size:
                b = p.read_bytes()
                if H(b) == oid:
                    break
        else:
            if not media:
                raise RuntimeError(
                    f"{rel}: missing verified object {oid}; see README for targeted git lfs fetch"
                )
            url = f"https://media.githubusercontent.com/media/changxlu/nychackathon/{MAIN}/{rel}"
            with urllib.request.urlopen(url, timeout=50) as f:
                b = f.read(size + 1)
        assert (
            len(b) == size and H(b) == oid and b[:4] == b"glTF"
        ), f"{rel}: actual payload != pinned LFS pointer"
        save(obj, b)
        save(dst, b)
        return rel, dict(
            sha256=oid,
            bytes=size,
            git_blob=git(repo, "rev-parse", f"{MAIN}:{rel}").decode().strip(),
        )

    with concurrent.futures.ThreadPoolExecutor(5) as ex:
        return dict(ex.map(one, paths))


def archive(repo, pin, paths, dest):
    b = git(repo, "archive", pin, *paths)
    with tarfile.open(fileobj=io.BytesIO(b)) as z:
        z.extractall(dest, filter="data")


def scoped(cmd, cwd=None):
    subprocess.run(
        list(map(str, cmd)),
        cwd=cwd,
        check=True,
        env=dict(
            os.environ,
            PYTHONDONTWRITEBYTECODE="1",
            OPENBLAS_NUM_THREADS="1",
            OMP_NUM_THREADS="1",
        ),
    )


def hydrate(a):
    if not __debug__:
        raise ValueError("Do not run with -O")
    os.umask(0o077)
    repo = a.repo.resolve()
    cache = private_dir(a.cache, repo)
    files = {}
    paths = []
    for case in CASES:
        prefix = f"assets/{case}/"
        m = json.loads(blob(repo, MAIN, prefix + "manifest.json"))
        assert {x["id"] for x in m["structures"] if x["critical"]} == FIVE
        for n in ["manifest.json", m["centerlines"], m["step_targets"]]:
            rel = prefix + n
            b = blob(repo, MAIN, rel)
            save(cache / rel, b)
            files[rel] = dict(
                sha256=H(b),
                bytes=len(b),
                git_blob=git(repo, "rev-parse", f"{MAIN}:{rel}").decode().strip(),
            )
        group = (
            m["structures"] + m["surfaces"] + m["dissection"]
            if a.inventory
            else [
                v
                for v in m["structures"]
                if v["critical"]
                or v["id"] in ["liver", "gallbladder", "portal_vein_and_splenic_vein"]
            ]
            + m["dissection"]
        )
        paths += [prefix + x["mesh"] for x in group]
    if a.inventory:
        for prefix in [
            "assets/environments/charite_or/",
            "assets/props/operating_table/",
        ]:
            paths.append(
                prefix + json.loads(blob(repo, MAIN, prefix + "manifest.json"))["mesh"]
            )
    full = B + "grasper/grasper_closed.glb"
    paths.append(full)
    files.update(material(repo, cache, sorted(set(paths)), a.source, a.media))
    record = json.loads(
        blob(repo, P147, B + "qa/loader-pickup/action-frame-merge.json")
    )
    assert H((cache / full).read_bytes()) == record["grasper"]["full_visual"]
    with tempfile.TemporaryDirectory(dir=cache) as td:
        tmp = Path(td)
        arch = B + "clip_applier/clip_applier.glb.zip"
        base = zipfile.ZipFile(io.BytesIO(blob(repo, MAIN, arch))).read(
            "clip_applier.glb"
        )
        relbase = B + "clip_applier/reference/clip_applier.glb"
        assert (
            H(base)
            == "7fa6c49bf0c430ec24d50fabdc72cac9dbc2a776a47b82979679977ad011b9b5"
        )
        save(cache / relbase, base)
        files[relbase] = dict(sha256=H(base), bytes=len(base))
        srcs = {
            "clip_applier": "clip_applier_loader.glb",
            "hook": "hook.glb",
            "scissors": "scissors.glb",
        }
        for name, fn in srcs.items():
            rel = B + name + "/" + fn
            wanted = record[name]["full_visual"]
            p = cache / rel
            b = p.read_bytes() if p.exists() else b""
            if H(b) != wanted:
                for root in a.source:
                    for q in [root / wanted, root / rel, root / fn]:
                        if q.is_file() and H(q.read_bytes()) == wanted:
                            b = q.read_bytes()
                            break
                    if H(b) == wanted:
                        break
            if H(b) != wanted:
                if name == "clip_applier":
                    s = B + name + "/loader-v2/add_clip_marker.py"
                    frm = B + name + "/companion/clip_applier_frames.json"
                    archive(repo, P147, [s, frm], tmp)
                    scoped(
                        [sys.executable, tmp / s, cache / relbase, tmp / frm, tmp / fn]
                    )
                    q = tmp / fn
                elif name == "hook":
                    s = B + "hook/source/build.py"
                    archive(repo, P144, [s], tmp)
                    scoped([sys.executable, tmp / s])
                    q = tmp / rel
                else:
                    s = B + "scissors/source/build.py"
                    a0 = B + "optional-visuals/laparoscopic-instrument-finishes-v1.zip"
                    archive(repo, P147, [s, B + "scissors/source/meshlib.py", a0], tmp)
                    q = tmp / "built" / fn
                    scoped(
                        [
                            sys.executable,
                            tmp / s,
                            "--archive",
                            tmp / a0,
                            "--out",
                            q.parent,
                        ]
                    )
                b = q.read_bytes()
            assert (
                H(b) == wanted
            ), f"{name}: regeneration SHA mismatch; supply a verified owner visual"
            save(p, b)
            files[rel] = dict(sha256=wanted, bytes=len(b))
    save(
        cache / "verified.json",
        (
            json.dumps(
                {"main": MAIN, "instruments": P147, "files": files},
                indent=2,
                sort_keys=True,
            )
            + "\n"
        ).encode(),
    )
    print(f"{len(files)} verified files; local-only: {cache}")


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--repo", required=True, type=Path)
    p.add_argument("--cache", required=True, type=Path)
    p.add_argument(
        "--source",
        action="append",
        default=[],
        type=Path,
        help="additional private checkout, visual, or OID directory; always verifies bytes",
    )
    p.add_argument(
        "--media",
        action="store_true",
        help="read missing existing repository blobs from public SHA-pinned GitHub media",
    )
    p.add_argument(
        "--inventory",
        action="store_true",
        help="also hydrate noncritical context, skin, room and table for historical complete-scene tests",
    )
    hydrate(p.parse_args())
