"""Offline tests using the real release; run from the repo root (see README)."""
import contextlib
import io
import json
import shutil
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path

from unittest import mock
import launch
import materialize_stock as stock


def inventory(root):
    return {p.relative_to(root).as_posix(): launch.digest(p.read_bytes())
            for p in root.rglob('*') if p.is_file()}


class StudentDemoTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.repo = Path.cwd()
        cls.archive = Path(ARCHIVE).resolve()
        with zipfile.ZipFile(cls.archive) as release:
            cls.real = {name: release.read(launch.PREFIX + name) for name in launch.PINS}

    def setUp(self):
        tmp = tempfile.TemporaryDirectory(prefix='student test with spaces ')
        self.addCleanup(tmp.cleanup)
        self.top = Path(tmp.name).resolve()
        self.copy = self.top / 'clean checkout'
        self.src = self.copy / 'assets/instruments'
        shutil.copytree(self.repo / 'assets/instruments', self.src)
        for name in launch.B_SOURCE:
            p = self.copy / name
            p.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(self.repo / name, p)
        self.work = self.top / 'private'
        self.work.mkdir()

    def prepare(self, archive=None):
        with contextlib.redirect_stdout(io.StringIO()):
            return launch.prepare(self.copy, self.work, self.archive if archive is None else archive)

    def test_actual_payload_and_all_extras(self):
        before = inventory(self.src)
        out = self.prepare()
        self.assertEqual(inventory(out), {**before, **launch.PINS})
        self.assertEqual(inventory(self.src), before)
        self.assertEqual(sum(len(b) for b in self.real.values()), 1010044)
        actual = {}
        for p in out.glob('*/tool.json'):
            spec = json.loads(p.read_bytes())
            full = p.parent / spec['visual']
            self.assertEqual(full.read_bytes()[:4], b'glTF')
            self.assertEqual((p.parent / spec['proxies']).parent.name, 'loader-v2')
            for key in spec['tool_ids']:
                self.assertNotIn(key, actual)
                actual[key] = full.relative_to(out).as_posix()
        self.assertEqual(actual, launch.SLOTS)

    def test_already_hydrated_grasper(self):
        grasper = launch.SLOTS['grasper_R']
        (self.src / grasper).write_bytes(self.real[grasper])
        self.assertEqual((self.prepare() / grasper).read_bytes(), self.real[grasper])

    def test_foreign_or_shadowing_provider_never_overwritten(self):
        cases = {'grasper/grasper_closed.glb': b'wrong', 'hook.glb': b'glTF',
                 'aaa/tool.json': b'{"tool_ids":["hook"]}', 'grasper/alternate.glb': b'wrong',
                 'clip_applier/frames.json': b'{}', 'grasper/tool.json': b'{}'}
        for name, bad in cases.items():
            with self.subTest(name=name):
                p = self.src / name
                old = p.read_bytes() if p.exists() else None
                p.parent.mkdir(exist_ok=True, parents=True)
                p.write_bytes(bad)
                with self.assertRaises(ValueError):
                    self.prepare()
                self.assertEqual(p.read_bytes(), bad)
                shutil.rmtree(self.work / 'instruments')
                if old is None:
                    p.unlink()
                else:
                    p.write_bytes(old)

    def test_nested_lod_is_preserved_but_not_a_full_provider(self):
        full = launch.SLOTS['hook']
        rel = 'hook/lod/hook_lod.glb'
        with zipfile.ZipFile(self.archive) as z:
            lod = z.read('DextraPractice/OptionalVisuals/' + rel)
        nested = self.src / rel
        nested.parent.mkdir(exist_ok=True, parents=True)
        nested.write_bytes(lod)
        out = self.prepare()
        self.assertEqual((out / rel).read_bytes(), lod)
        self.assertEqual((out / full).read_bytes(), self.real[full])
        shutil.rmtree(out)
        (self.src / full).write_bytes(lod)
        with self.assertRaisesRegex(ValueError, 'unrecognized existing bytes'):
            self.prepare()

    def test_unknown_registry_stops_before_overlay(self):
        ids = self.copy / 'unity/Assets/Scripts/Core/Ids.cs'
        ids.write_bytes(ids.read_bytes() + b'\n// unqualified revision\n')
        with self.assertRaisesRegex(ValueError, 'B changed .*Ids[.]cs'):
            self.prepare()
        self.assertFalse((self.work / 'instruments').exists())

    def test_lfs_pointer_must_match_full_oid_and_size(self):
        name = launch.SLOTS['grasper_R']
        p = self.src / name
        size, sha = len(self.real[name]), launch.PINS[name]
        for oid, length in [('0' * 64, size), (sha, size + 1)]:
            with self.subTest(oid=oid, length=length):
                bad = f'version https://git-lfs.github.com/spec/v1\noid sha256:{oid}\nsize {length}\n'.encode()
                p.write_bytes(bad)
                with self.assertRaisesRegex(ValueError, 'unrecognized existing bytes'):
                    self.prepare()
                self.assertEqual(p.read_bytes(), bad)
                shutil.rmtree(self.work / 'instruments')

    def test_bad_zip_or_forwarder_refused(self):
        bad = self.work / 'wrong.zip'
        bad.write_bytes(b'not the pinned ZIP')
        with self.assertRaisesRegex(ValueError, 'wrong #178'):
            self.prepare(bad)
        (self.copy / launch.LAUNCHER).write_text('# no forwarding\n')
        with self.assertRaisesRegex(ValueError, 'B changed'):
            self.prepare()

    def test_symlink_cannot_escape_or_clobber_catalog(self):
        marker = self.top / 'marker'
        marker.write_text('do not overwrite')
        spec = self.src / 'grasper/tool.json'
        if spec.exists():  # #147 already ships this descriptor; mutate the sandbox fixture only.
            spec.unlink()
        spec.symlink_to(marker)
        with self.assertRaisesRegex(ValueError, 'symlink'):
            self.prepare()
        self.assertEqual(marker.read_text(), 'do not overwrite')

    def stock(self, apply=False):
        archive = self.copy / stock.ARCHIVE
        archive.parent.mkdir(exist_ok=True, parents=True)
        shutil.copy(self.archive, archive)
        with contextlib.redirect_stdout(io.StringIO()):
            return stock.materialize(self.copy, apply)

    def test_materialize_stock_adds_only_the_three_absent_full_files(self):
        g = stock.GRASPER
        (self.src / g).write_bytes(self.real[g])
        for name in stock.TARGETS:
            (self.src / name).unlink(missing_ok=True)
        before = inventory(self.src)
        self.assertFalse(self.stock())
        self.assertEqual(before, inventory(self.src))
        self.assertTrue(self.stock(True))
        expected = dict(before, **{name: launch.PINS[name] for name in stock.TARGETS})
        self.assertEqual(inventory(self.src), expected)
        self.assertTrue(self.stock(True))
        self.assertEqual(inventory(self.src), expected)

    def test_stock_refuses_target_pointer_and_rolls_back_partial_creation(self):
        for name in stock.TARGETS:
            (self.src / name).unlink(missing_ok=True)
        before = inventory(self.src)
        actual_link = stock.os.link
        def fail_second(src, dst):
            if dst.name == 'hook.glb':
                raise OSError('simulated collision')
            actual_link(src, dst)
        with mock.patch.object(stock.os, 'link', side_effect=fail_second):
            with self.assertRaisesRegex(OSError, 'simulated collision'):
                self.stock(True)
        self.assertEqual(inventory(self.src), before)
        n = stock.TARGETS[-1]
        p = self.src / n
        p.write_text(f'version https://git-lfs.github.com/spec/v1\noid sha256:{launch.PINS[n]}\nsize {len(self.real[n])}\n')
        still = inventory(self.src)
        with self.assertRaisesRegex(ValueError, 'will not overwrite'):
            self.stock(True)
        self.assertEqual(inventory(self.src), still)

    def test_stock_fails_on_missing_metadata_and_unknown_loader(self):
        p = self.src / 'hook/tool.json'
        p.unlink()
        before = inventory(self.src)
        with self.assertRaisesRegex(ValueError, 'stock metadata'):
            self.stock(True)
        q = self.copy / 'unity/Assets/Scripts/Runtime/Instruments/ToolModelLoader.cs'
        q.write_bytes(q.read_bytes() + b'\n// unknown revision\n')
        with self.assertRaisesRegex(ValueError, 'B changed .*ToolModelLoader'):
            self.stock(True)
        self.assertEqual(inventory(self.src), before)

    def test_only_actual_attach_messages_from_expected_root_count(self):
        root = self.work / 'instruments'
        p = launch.MountProof(root)
        with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()):
            for key, rel in launch.SLOTS.items():
                p.line(f'[ToolModelLoader] {key}: {root/rel}, 2 jaw node(s)')
            self.assertFalse(p.seen)
            for key, rel in launch.SLOTS.items():
                p.line(f'[ToolModelLoader] {key} now shows {root/rel}; no built-in proxies.')
            self.assertEqual(p.seen, set(launch.SLOTS))
            self.assertFalse(p.failed)
            for line in ('hook now shows /elsewhere/hook.glb; no built-in proxies.',
                         f'hook now shows {root/launch.SLOTS["hook"]}; solid proxies.',
                         'no tool models under somewhere; tools keep their primitive visuals.'):
                bad = launch.MountProof(root)
                bad.line('[ToolModelLoader] ' + line)
                self.assertTrue(bad.failed)


if __name__ == '__main__':
    if len(sys.argv) != 2:
        sys.exit('usage: python3 -B pipeline/student-demo/test_launch.py /path/to/Dextra-Unity-Physics.zip')
    ARCHIVE = sys.argv.pop()
    unittest.main(verbosity=2)
