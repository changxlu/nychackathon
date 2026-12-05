#!/usr/bin/env python3
"""Verify the complete, archived independent QA submission (no dependencies or assets)."""
from pathlib import Path
import hashlib,json

def main():
    root=Path(__file__).resolve().parents[1]; evidence=root/'Evidence'
    sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
    ref=json.loads((evidence/'qa-artifact-map.json').read_text());manifest=evidence/'qa-manifest.json'
    if sha(manifest)!=ref['manifest_sha256']: raise SystemExit('Manifest identity changed')
    claims=json.loads(manifest.read_text())['artifacts'];paths=ref['package_paths']
    if set(claims)!=set(paths): raise SystemExit('Incomplete mapping')
    for name,expected in claims.items():
        item=(root/paths[name]).resolve()
        if not item.is_relative_to(root) or not item.is_file() or sha(item)!=expected:raise SystemExit('Mismatch: '+name)
    print(f'{len(claims)}/{len(claims)} frozen QA files match SHA-256; no Unity or simulation run implied.')
if __name__=='__main__':main()
