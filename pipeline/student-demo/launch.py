#!/usr/bin/env python3
"""Select #147's four full visuals for William's student demo; never modify the checkout."""
import argparse
import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import time
import urllib.request
import zipfile
from pathlib import Path

# Keep the entrypoint self-contained so an immutable feature can be checked from main.
RELEASE = ('https://raw.githubusercontent.com/changxlu/nychackathon/'
           '14e1ffecb1cdffa916d29f19c845028757800767/assets/simulation/portable-physics/Dextra-Unity-Physics.zip')
ZIP_SIZE = 632594
ZIP_SHA = '053d0c1d865d28b5ab5535753def926250b2784b99ec0eed69fd7cea8e45abb5'
PREFIX = 'DextraPractice/PracticeData/instruments/'
# Exact `full` dictionary of #178's model-pins.json; no optional_lods or bench code.
PINS = {
    "clip_applier/clip_applier_loader.glb": "6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa",
    "clip_applier/frames.json": "93bd0a29df1b1f7fd261aa0fdff4a8fa8e509c18b0a261153eb6e9cb5ca2d79a",
    "clip_applier/loader-v2/contact_reference.json": "c3228ab972a96d8c08900d7a0adc985d2b9e7dea368a568872dc3507b9b65c04",
    "clip_applier/tool.json": "4f74c39b6d89e52cb6d39eaa24e7b37edd51654c453bff77e982a300ba8ba6b0",
    "grasper/frames.json": "2f8e22a87eb5a588f0903ed4d6cf51cef5408fb1bc81c458e2025694c42f1f86",
    "grasper/grasper_closed.glb": "742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e",
    "grasper/loader-v2/contact_reference.json": "b3796907859d0dd52921fc3cf91206f06666372d0570c625d446e39e67888a14",
    "grasper/tool.json": "5aa906e7d67c82e0dea004cc596151fb8d5fd796d34ebc494ca9a003429be809",
    "hook/frames.json": "44163a16b5b4cc31ceda49302231460bf14bb885c473ec2cd4d14aaa3ca1b4b4",
    "hook/hook.glb": "7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85",
    "hook/loader-v2/contact_reference.json": "67e8f350f9ca9c0c87deae9f97ec258dfcf51d8f2f1c1fc70df0c32c20bae99f",
    "hook/tool.json": "0eb72eb4782f9a33c1bdc24047459f408d75f54c3d700b0cf6f3180292e808ca",
    "scissors/frames.json": "b3371c840fe62e5db7a861060daee015da34c8ada5f579b0c9d6d41bfaa82e74",
    "scissors/loader-v2/contact_reference.json": "707dae12ed18b8f32a0f87503ba3ca9d1982e3ac194ad494e1b12c59f5963d1b",
    "scissors/scissors.glb": "cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1",
    "scissors/tool.json": "3b5c2badb79256bd04d1a1cbaaf940ae0dbf712c723fe3b363076d167cbae281"
}
SLOTS = {
    'grasper_L': 'grasper/grasper_closed.glb', 'grasper_R': 'grasper/grasper_closed.glb',
    'scissors': 'scissors/scissors.glb', 'clip_applier': 'clip_applier/clip_applier_loader.glb',
    'hook': 'hook/hook.glb',
}
# Only these superseded bytes on e9bee742 may be replaced, and only in the disposable copy.
OLD_FRAMES = {
    'grasper/frames.json': '0cca64ee26d36833cc8a22cc3655ad99477ca766fbc732018c8cfb37a18ff4aa',
    'clip_applier/frames.json': '51562cbc568421a050106398038cc4a2f42683b56feee0385b926b00d0d05e6e',
}
# If B changes the forwarding/selection/proof contract, stop rather than replay old assumptions.
LAUNCHER = 'unity/tools/demo.sh'
B_SOURCE = {
    LAUNCHER: '7dced853505e3e50b02c57b1f61b8109d1ce996a1eea6f68ab3b91687d0bfb39',
    # #212 added four registered support IDs, but no providers in the stock catalog.
    'unity/Assets/Scripts/Core/Ids.cs': '5a50ba1c5cd18d1ef132a42bff9ca5c1d42dbaa4b39f30e4332fd01572967c01',
    'unity/Assets/Scripts/Runtime/RepoPaths.cs': '39ce420d9fba2b9f25fb46b717fac1326dd6d08f883c445237a0891f747a8287',
    'unity/Assets/Scripts/Runtime/Instruments/ToolSpec.cs': 'b0deac687802bada0d21b481f1aa479238bc4757aac1a8904902e39f57430928',
    'unity/Assets/Scripts/Runtime/Instruments/ToolModelLoader.cs': '775781a089331b42454f5a5a8750fe32e0d059a95be0a552cb56264d1ff7e77c',
}


# Prior compatible revisions only. #212 extends the registry; #227 changes missing-file
# log severity, not discovery, file checking, fallback, or successful attachment text.
PREVIOUS_SOURCE = {
    'unity/Assets/Scripts/Core/Ids.cs': '88c2226a76b66403b64a82216b902561275eebefd10c3cb80a33d27da707408c',
    'unity/Assets/Scripts/Runtime/Instruments/ToolModelLoader.cs': '83fb7da2b619008e311381a22d851732aba0853f6fca3155fbf196b15eb0a4ce',
}


def digest(data):
    return hashlib.sha256(data).hexdigest()


def require(ok, message):
    if not ok:
        raise ValueError(message)


def members(local_zip):
    op = local_zip.open('rb') if local_zip else urllib.request.urlopen(RELEASE, timeout=45)
    with op as stream:
        blob = stream.read(ZIP_SIZE + 1)
    require(len(blob) == ZIP_SIZE and digest(blob) == ZIP_SHA, 'wrong #178 ZIP length or SHA-256')
    with zipfile.ZipFile(io.BytesIO(blob)) as z:
        files = {name: z.read(PREFIX + name) for name in PINS}  # never extract the ZIP tree
    for name, data in files.items():
        require(digest(data) == PINS[name], 'wrong source member: ' + name)
    return files


def prepare(repo, temp, local_zip):
    src = repo / 'assets/instruments'
    require(src.is_dir() and src.resolve() == src, 'run from the checkout root; expected real assets/instruments')
    require(repo != temp and repo not in temp.parents, 'TMPDIR must be outside the checkout')
    for rel, sha in B_SOURCE.items():
        actual = digest((repo / rel).read_bytes())
        require(actual == sha or actual == PREVIOUS_SOURCE.get(rel),
                'B changed ' + rel + '; review selection before use')
    families = {name.split('/')[0] for name in PINS}
    for entry in src.iterdir():
        if entry.name.lower() in families:
            require(entry.name in families, 'wrong case for model provider: ' + entry.name)
    files = members(local_zip)
    dst = temp / 'instruments'
    shutil.copytree(src, dst, symlinks=True)  # no links/hardlinks back into the real catalog
    nested_pointers = []
    for p in dst.rglob('*'):
        rel = p.relative_to(dst)
        name = rel.as_posix()
        require(not p.is_symlink(), 'catalog symlink not qualified: ' + name)
        if not p.is_file():
            continue
        # This overlay is qualified for four families/five slots, not every registered tool ID.
        # Never let another discoverable file win ordinal priority or hide a new official provider.
        glb = p.suffix.lower() == '.glb'
        scanned = ((len(rel.parts) <= 2 and glb) or
                   (len(rel.parts) == 2 and p.name.lower() == 'tool.json'))
        if scanned and (len(rel.parts) == 1 or not rel.parts[0].startswith('.')):
            require(name in files, 'unexpected loose provider; reconcile with B, not silently masked: ' + name)
        if glb and name not in files:
            with p.open('rb') as stream:
                if stream.read(42).startswith(b'version https://git-lfs.github.com/spec/v1'):
                    nested_pointers.append(name)
    for name, data in files.items():
        p = dst / name
        if p.exists():
            old = p.read_bytes()
            exact_pointer = ('version https://git-lfs.github.com/spec/v1\noid sha256:' + PINS[name] +
                             '\nsize ' + str(len(data)) + '\n').encode()
            require(old == data or (name.endswith('.glb') and old == exact_pointer) or
                    digest(old) == OLD_FRAMES.get(name), 'unrecognized existing bytes; review with B: ' + name)
        p.parent.mkdir(parents=True, exist_ok=True)
        p.write_bytes(data)
    for name, sha in PINS.items():
        require(digest((dst / name).read_bytes()) == sha, 'staged byte check failed: ' + name)
    # Verify the bindings of the actual staged descriptors, not just a list of expected filenames.
    claims = {}
    for full in sorted(set(SLOTS.values())):
        folder = Path(full).parent
        spec = json.loads((dst / folder / 'tool.json').read_bytes())
        require((folder / spec['visual']).as_posix() == full, 'wrong full visual in ' + str(folder))
        for key in spec['tool_ids']:
            require(key not in claims, 'duplicate ID: ' + key)
            claims[key] = full
    require(claims == SLOTS, 'not exactly the five approved ID-to-visual bindings')
    for name in sorted(nested_pointers):
        print('NOTE: preserved unhydrated nested reference (not selected): ' + name, flush=True)
    print('FILES VERIFIED: 16 SHA-256s; four full meshes, five explicit slots. Not a Unity pass.', flush=True)
    for key, full in SLOTS.items():
        print('  ' + key + ' <- ' + full, flush=True)
    return dst


class MountProof:
    """Accept only stock TryAttach success, not discovery/import, old logs or the wrong root."""
    def __init__(self, root):
        self.root = root
        self.seen = set()
        self.failed = False
        self.reported = False

    def line(self, line):
        tag = '[ToolModelLoader] '
        if tag not in line:
            return
        message = line.split(tag, 1)[1].strip()
        tool, sep, result = message.partition(' now shows ')
        if sep and tool in SLOTS and result == str(self.root / SLOTS[tool]) + '; no built-in proxies.':
            if tool not in self.seen:
                print('ATTACHED ' + tool + ' <- ' + SLOTS[tool] + '; no built-in proxies', flush=True)
            self.seen.add(tool)
            if self.seen == SLOTS.keys() and not self.failed and not self.reported:
                print('5/5 stock host mounts reported. B must still check visible hands, swaps and motion.', flush=True)
                self.reported = True
        elif sep or any(s in message for s in ('keeps its primitive', 'keep their primitive',
                                                'glTFast could not', ' Ask A.')):
            if not self.failed:
                print('STOP: unexpected asset, proxy state or loader failure. Do not present; inspect locally.',
                      file=sys.stderr, flush=True)
            self.failed = True


def launch(repo, root, temp):
    # A fresh, private per-launch log; never read/print prior Editor.log or publish the full log.
    log = temp / 'Editor.log'
    proof = MountProof(root)
    for k in ('DEXTRA_USER', 'DEXTRA_SITE', 'WS_PORT'):
        require(not os.environ.get(k, '').startswith('-'), 'not a valid ' + k + ' value')
    print('Waiting for 5 ATTACHED lines from this editor; start practice to exercise the rack. '
          'Do not show primitives to students.', flush=True)
    args = ['bash', str(repo / LAUNCHER), '-instrumentsDir', str(root), '-logFile', str(log)]
    inode, offset, pending = None, 0, b''
    remind_at = time.monotonic() + 120
    with subprocess.Popen(args, cwd=repo) as proc:
        while True:
            # Unity may create/replace the file at startup. Never tail an old open descriptor.
            # Observe exit first, then drain even an editor that exited between polls.
            code = proc.poll()
            if log.is_file():
                with log.open('rb') as stream:
                    stat = os.fstat(stream.fileno())
                    if inode != stat.st_ino or offset > stat.st_size:
                        inode, offset, pending, proof = stat.st_ino, 0, b'', MountProof(root)
                    stream.seek(offset)
                    for block in stream:
                        pending += block
                        if pending.endswith(b'\n'):
                            proof.line(pending.decode('utf-8', errors='replace'))
                            pending = b''
                    offset = stream.tell()
            if code is not None:
                if pending:
                    proof.line(pending.decode('utf-8', errors='replace'))
                break
            if time.monotonic() >= remind_at and len(proof.seen) < len(SLOTS):
                print('NOT READY: still missing native mount proof for ' + ', '.join(sorted(SLOTS.keys() - proof.seen)),
                      file=sys.stderr, flush=True)
                remind_at = time.monotonic() + 120
            time.sleep(0.3)
    if code:
        return code
    missing = sorted(SLOTS.keys() - proof.seen)
    if missing or proof.failed:
        print('NOT ACCEPTED: incomplete or conflicting native mounts. Missing: ' + (', '.join(missing) or 'none'),
              file=sys.stderr)
        return 3
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    parser.add_argument('--check-only', action='store_true', help='verify bytes and bindings without Unity or case data')
    parser.add_argument('--zip', type=Path, help='use an existing exact #178 ZIP instead of HTTPS')
    args = parser.parse_args()
    repo = Path.cwd().resolve()
    with tempfile.TemporaryDirectory(prefix='dextra-student-') as private:
        temp = Path(private).resolve()
        root = prepare(repo, temp, args.zip)
        return 0 if args.check_only else launch(repo, root, temp)


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (OSError, ValueError, zipfile.BadZipFile, KeyError) as exc:
        sys.exit('student instruments: ' + str(exc))
