"""Room scan upload: metadata is removed, input is checked, and A's pipeline is called, not copied."""
import json
import struct
import subprocess
import tempfile
import threading
import unittest
import urllib.error
import urllib.request
from pathlib import Path

from edu.app import sites
from edu.app.server import make_server


def glb(doc, binary=b"\x00\x00\x80\x3f"):
    text = json.dumps(doc).encode()
    text += b" " * (-len(text) % 4)
    chunk = struct.pack("<I", len(binary)) + b"BIN\x00" + binary
    return b"glTF" + struct.pack("<II", 2, 20 + len(text) + len(chunk)) + struct.pack("<I", len(text)) + b"JSON" + text + chunk


def read_glb(data):
    size = struct.unpack_from("<I", data, 12)[0]
    return json.loads(data[20:20 + size]), data[20 + size:]


SCAN = glb({"asset": {"version": "2.0", "generator": "PhoneScan", "copyright": "Dr. Jane Roe"},
            "extras": {"device_owner": "Jane's iPhone"}, "nodes": [{"name": "room", "extras": {"gps": [40.7, -74.0]}}]})


def fake_pipeline(calls, ok=True, stderr=""):
    def runner(command, **kwargs):
        calls.append(command)
        if ok:
            target = Path(command[3])
            target.mkdir(parents=True)
            (target / "environment.glb").write_bytes(Path(command[2]).read_bytes())
            (target / "manifest.json").write_text(json.dumps({"schema_version": 1, "site_id": target.name,
                                                              "mesh": "environment.glb", "source": command[command.index("--source") + 1],
                                                              "kind": "scan", "scale_verified": False, "size_m": [5, 3, 6], "triangles": 12}))
        return subprocess.CompletedProcess(command, 0 if ok else 1, "", stderr)
    return runner


class Clean(unittest.TestCase):
    def test_glb_metadata_is_removed_and_geometry_kept(self):
        suffix, cleaned = sites.clean_scan("Jane Roe OR 3.GLB", SCAN)
        doc, rest = read_glb(cleaned)
        self.assertEqual(suffix, ".glb")
        self.assertEqual(doc, {"asset": {"version": "2.0"}, "nodes": [{"name": "room"}]})
        self.assertEqual(rest, read_glb(SCAN)[1])
        self.assertEqual(struct.unpack_from("<I", cleaned, 8)[0], len(cleaned))
        self.assertNotIn(b"Jane", cleaned)

    def test_obj_and_ply_comments_are_removed(self):
        self.assertEqual(sites.clean_scan("a.obj", b"# scanned by Jane\nv 0 0 0\nf 1 1 1")[1], b"v 0 0 0\nf 1 1 1")
        ply = b"ply\nformat ascii 1.0\ncomment Jane's phone\nelement vertex 1\nend_header\n0 0 0\n"
        self.assertEqual(sites.clean_scan("a.ply", ply)[1], b"ply\nformat ascii 1.0\nelement vertex 1\nend_header\n0 0 0\n")

    def test_other_files_are_refused(self):
        for name, data in (("scan.dcm", b"x"), ("scan.glb", b"not a glb at all, really"), ("scan.ply", b"nope"), ("scan.obj", b"")):
            with self.assertRaises(sites.SiteError):
                sites.clean_scan(name, data)


class Build(unittest.TestCase):
    def build(self, repo, calls, **kw):
        args = dict(site_id="site_or3", filename="x.glb", data=SCAN, source="Dr. Lee, OR 3, Polycam", up="y",
                    runner=fake_pipeline(calls), have=lambda name: "/usr/bin/npx")
        args.update(kw)
        return sites.build(Path(repo), **args)

    def test_runs_the_pipeline_into_the_private_folder(self):
        with tempfile.TemporaryDirectory() as repo:
            calls = []
            site = self.build(repo, calls)
            self.assertEqual((site["site_id"], site["private"]), ("site_or3", True))
            command = calls[0]
            self.assertTrue(command[1].endswith("pipeline/build_site.py"))
            self.assertEqual(Path(command[3]), Path(repo) / "sites" / "site_or3")
            self.assertFalse(Path(command[2]).exists())  # the temporary copy is gone
            self.assertNotIn(b"Jane", (Path(repo) / "sites" / "site_or3" / "environment.glb").read_bytes())
            self.assertEqual([s["site_id"] for s in sites.list_sites(Path(repo))], ["site_or3"])

    def test_bad_input_never_reaches_the_pipeline(self):
        with tempfile.TemporaryDirectory() as repo:
            calls = []
            for change in ({"site_id": "../etc"}, {"site_id": "or3"}, {"site_id": "site_OR"}, {"source": " "},
                           {"up": "x"}, {"filename": "x.exe"}, {"have": lambda name: None}):
                with self.assertRaises(sites.SiteError, msg=change):
                    self.build(repo, calls, **change)
            self.assertEqual(calls, [])
            self.assertFalse((Path(repo) / "sites").exists())

    def test_a_failed_conversion_is_reported(self):
        with tempfile.TemporaryDirectory() as repo:
            with self.assertRaises(sites.SiteError) as caught:
                self.build(repo, [], runner=fake_pipeline([], ok=False, stderr="Traceback\nValueError: Scan has no triangles"))
            self.assertIn("Scan has no triangles", str(caught.exception))


class Routes(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.server = make_server(port=0, quiet=True)
        cls._tmp = tempfile.TemporaryDirectory()
        cls.server.RequestHandlerClass.sites_root = Path(cls._tmp.name)  # never the real repo
        cls.base = f"http://127.0.0.1:{cls.server.server_address[1]}"
        threading.Thread(target=cls.server.serve_forever, daemon=True).start()

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()
        cls.server.server_close()
        cls._tmp.cleanup()

    def post(self, query, data=SCAN, headers=None):
        request = urllib.request.Request(self.base + "/api/sites?" + query, data=data, method="POST", headers=headers or {})
        try:
            with urllib.request.urlopen(request) as response:
                return response.status, json.loads(response.read())
        except urllib.error.HTTPError as err:
            return err.code, json.loads(err.read())

    def test_shared_rooms_are_listed(self):
        with urllib.request.urlopen(self.base + "/api/sites") as response:
            rooms = json.loads(response.read())["sites"]
        self.assertIn("charite_or", [room["site_id"] for room in rooms])

    def test_upload_needs_the_empty_room_confirmation_and_good_input(self):
        good = "site_id=site_or3&source=Dr.+Lee+OR+3&name=x.glb"
        self.assertEqual(self.post(good)[0], 400)
        self.assertEqual(self.post(good + "&empty_room=yes", headers={"Origin": "http://elsewhere.example"})[0], 403)
        self.assertEqual(self.post("site_id=..%2Fx&source=Dr.+Lee&name=x.glb&empty_room=yes")[0], 422)
        self.assertEqual(self.post("site_id=site_or3&source=Dr.+Lee&name=x.txt&empty_room=yes")[0], 422)
        self.assertFalse((Path(self._tmp.name) / "sites").exists())


if __name__ == "__main__":
    unittest.main()
