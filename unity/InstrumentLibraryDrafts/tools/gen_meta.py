#!/usr/bin/env python3
"""Create missing Unity .meta files under a folder (folders + .cs + .md).

Usage: gen_meta.py <dir>   (dir itself also gets a .meta next to it)
Skips any path that already has a .meta. Prints what it wrote.
"""
import os
import sys
import uuid

FOLDER = """fileFormatVersion: 2
guid: {g}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

CS = """fileFormatVersion: 2
guid: {g}
MonoImporter:
  externalObjects: {{}}
  serializedVersion: 2
  defaultReferences: []
  executionOrder: 0
  icon: {{instanceID: 0}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""

TEXT = """fileFormatVersion: 2
guid: {g}
TextScriptImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""


def write(path, tmpl):
    meta = path + ".meta"
    if os.path.exists(meta):
        return
    with open(meta, "w", newline="\n") as f:
        f.write(tmpl.format(g=uuid.uuid4().hex))
    print("wrote", meta)


def main(root):
    root = os.path.abspath(root.rstrip("/"))
    write(root, FOLDER)
    for d, subdirs, files in os.walk(root):
        subdirs[:] = [s for s in subdirs if not s.startswith(".")]
        for s in subdirs:
            write(os.path.join(d, s), FOLDER)
        for fn in files:
            if fn.endswith(".meta") or fn.startswith("."):
                continue
            p = os.path.join(d, fn)
            if fn.endswith(".cs"):
                write(p, CS)
            elif fn.endswith((".md", ".txt", ".json")):
                write(p, TEXT)


if __name__ == "__main__":
    main(sys.argv[1])
