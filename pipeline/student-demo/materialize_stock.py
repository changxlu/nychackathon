#!/usr/bin/env python3
"""Prepare the three #226 loose visuals in a chosen local checkout; never start Unity or publish."""
import argparse
import contextlib
import io
import os
from pathlib import Path
import sys
import tempfile
import zipfile

import launch

TARGETS = ('clip_applier/clip_applier_loader.glb', 'hook/hook.glb', 'scissors/scissors.glb')
GRASPER = 'grasper/grasper_closed.glb'
ARCHIVE = 'assets/simulation/portable-physics/Dextra-Unity-Physics.zip'


def materialize(repo, apply=False):
    src = repo / 'assets/instruments'
    archive = repo / ARCHIVE  # local release only; no network fallback
    with tempfile.TemporaryDirectory(prefix='stock-validate-') as tmp:
        # Reuse qualified host, archive and collision checks. This overlay supplies bytes;
        # readiness printed below is read back from the actual stock path, never this copy.
        with contextlib.redirect_stdout(io.StringIO()):
            prepared = launch.prepare(repo, Path(tmp).resolve(), archive)
        for name, expected in launch.PINS.items():
            if name.endswith('.json'):
                launch.require((src/name).is_file() and launch.digest((src/name).read_bytes()) == expected,
                               'refusing missing/different stock metadata: ' + name)
        launch.require((src/GRASPER).is_file(), 'original grasper absent; no grasper writes permitted')
        missing = []
        for name in TARGETS:
            p = src/name
            if p.exists():
                launch.require(launch.digest(p.read_bytes()) == launch.PINS[name],
                               'existing stock target is not the full verified GLB; will not overwrite: ' + name)
            else:
                missing.append(name)
        if apply:
            # Link from a fully written temp on the same filesystem. Unlike replace(), link()
            # fails if another provider appears. Undo only links we made, never a foreign file.
            with contextlib.ExitStack() as temps:
                created = []
                try:
                    for name in missing:
                        dest = src / name
                        launch.require(dest.parent.resolve() == dest.parent, 'changed parent: ' + name)
                        with tempfile.NamedTemporaryFile(dir=dest.parent, prefix='.pickup-', delete=False) as f:
                            tmpfile = Path(f.name)
                            temps.callback(tmpfile.unlink, missing_ok=True)
                            f.write((prepared/name).read_bytes())
                            f.flush()
                            os.fsync(f.fileno())
                        os.link(tmpfile, dest)
                        created.append((tmpfile, dest))
                    for name in TARGETS:
                        launch.require(launch.digest((src/name).read_bytes()) == launch.PINS[name],
                                       'stock readback failed: ' + name)
                except BaseException:
                    for temp, dest in reversed(created):
                        if not dest.is_symlink() and dest.exists() and dest.samefile(temp):
                            dest.unlink()
                    raise
        for name in missing:
            print(('CREATED ' if apply else 'WOULD CREATE ') + name)
    full = {name for name in set(launch.SLOTS.values()) if (src/name).is_file() and
            launch.digest((src/name).read_bytes()) == launch.PINS[name]}
    slots = sum(name in full for name in launch.SLOTS.values())
    print(f'STOCK ON DISK: {len(full)}/4 exact full GLBs; {slots}/5 slot paths have full bytes. No native test.')
    if GRASPER not in full:
        print('Original grasper is still an LFS pointer; its two slots are not byte-ready. Grasper not modified.')
    return len(full) == 4


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument('--apply', action='store_true', help='create absent files only, in this designated checkout')
    mode.add_argument('--verify', action='store_true', help='read-only, exit 3 unless the four stock full GLBs match')
    args = parser.parse_args()
    try:
        ready = materialize(Path.cwd().resolve(), args.apply)
        sys.exit(3 if args.verify and not ready else 0)
    except (OSError, ValueError, KeyError, zipfile.BadZipFile) as exc:
        sys.exit('stock materialization: ' + str(exc))
