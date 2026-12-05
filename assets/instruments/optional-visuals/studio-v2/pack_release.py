#!/usr/bin/env python3
"""Deterministic Studio skin ZIP transport. Python 3.9+; stdlib only.
pack DIR OUT.zip | verify ZIP --sha256 HEX | unpack ZIP NEWDIR --sha256 HEX
This validates transport integrity; independent geometry/material gates are separate.
"""
import argparse
import hashlib
import io
from pathlib import Path, PurePosixPath
import re
import stat
import sys
import tempfile
import zipfile

STAMP = (1980, 1, 1, 0, 0, 0)
SUMS = 'SHA256SUMS.txt'
MAX_ZIP = 10_000_000
MAX_RAW = 64_000_000
MAX_FILES = 512


def require(ok, text):
    if not ok:
        raise ValueError(text)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def valid(n):
    require(isinstance(n, str) and re.fullmatch(r'[A-Za-z0-9._/-]+', n) is not None, 'unsafe filename')
    p = PurePosixPath(n)
    require(not p.is_absolute() and n == p.as_posix() and n != '.' and all(c not in ('', '.', '..') for c in n.split('/')), 'unsafe path: ' + n)
    for c in n.split('/'):
        require(not c.endswith('.') and c.split('.')[0].upper() not in {'CON','PRN','AUX','NUL',*(f'COM{i}' for i in range(1,10)),*(f'LPT{i}' for i in range(1,10))}, 'nonportable path: '+n)


def names_ok(ns):
    require(0 < len(ns) <= MAX_FILES, 'wrong entry count')
    for n in ns:
        valid(n)
    lower = {n.casefold() for n in ns}
    require(len(lower) == len(ns), 'duplicate member or case collision')
    dirs = {}
    for n in ns:
        for p in PurePosixPath(n).parents:
            s = str(p); k = s.casefold()
            require(k not in lower, 'file masks directory: ' + s)
            require(dirs.setdefault(k,s) == s, 'directory case collision: ' + s)


def checksums(files):
    return ''.join(f'{digest(files[n])}  {n}\n' for n in sorted(files)).encode('ascii')


def encode(source):
    require(source.is_dir() and not source.is_symlink(), 'input must be a regular directory')
    paths = list(source.rglob('*'))
    require(not any(p.is_symlink() for p in paths), 'symlinks not allowed')
    require(all(p.is_file() or p.is_dir() for p in paths), 'special file')
    paths = [p for p in paths if p.is_file()]; names = [p.relative_to(source).as_posix() for p in paths]
    names_ok(names); require(SUMS not in names, SUMS+' is generated, do not place it in input')
    require(sum(p.stat().st_size for p in paths) <= MAX_RAW, 'source exceeds unpacked budget')
    files = {n:p.read_bytes() for n,p in zip(names,paths)}; files[SUMS] = checksums(files); names_ok(list(files))
    stream = io.BytesIO()
    with zipfile.ZipFile(stream, 'w', allowZip64=False) as z:
        for n in sorted(files):
            i = zipfile.ZipInfo(n, STAMP); i.create_system = 3; i.external_attr = (stat.S_IFREG | 0o644) << 16
            z.writestr(i, files[n], compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
    data = stream.getvalue(); read(data, digest(data)); return data


def read(data, expected):
    require(0 < len(data) <= MAX_ZIP, 'archive exceeds 10 MB release budget or empty')
    require(re.fullmatch('[0-9a-f]{64}',expected or '') and digest(data) == expected, 'external SHA-256 mismatch')
    with zipfile.ZipFile(io.BytesIO(data),'r') as z:
        members = z.infolist(); names_ok([i.filename for i in members]); require(sum(i.file_size for i in members)<=MAX_RAW, 'unpacked size limit exceeded')
        for i in members:
            require(i.compress_type==zipfile.ZIP_DEFLATED and not i.is_dir() and not i.flag_bits & 1 and stat.S_ISREG(i.external_attr>>16), 'unsupported member type: '+i.filename)
        files = {i.filename:z.read(i) for i in members}
    sums=files.pop(SUMS,None); require(sums is not None and sums==checksums(files),'manifest or member mismatch')
    files[SUMS]=sums; return files


def verify_file(path, expected):
    require(path.stat().st_size<=MAX_ZIP, 'archive exceeds 10 MB'); return read(path.read_bytes(),expected)


def main():
    a=argparse.ArgumentParser(description=__doc__); sub=a.add_subparsers(dest='command',required=True)
    p=sub.add_parser('pack'); p.add_argument('source',type=Path); p.add_argument('zip',type=Path)
    for name in ['verify','unpack']:
        p=sub.add_parser(name);p.add_argument('zip',type=Path);p.add_argument('--sha256',required=True)
        if name=='unpack':p.add_argument('destination',type=Path)
    opt=a.parse_args()
    if opt.command=='pack':
        target=opt.zip.resolve(); require(target!=opt.source.resolve() and opt.source.resolve() not in target.parents, 'write output outside input tree')
        data=encode(opt.source)
        with opt.zip.open('xb') as fo: fo.write(data)
        print(digest(data)+'  '+opt.zip.name);return
    files=verify_file(opt.zip,opt.sha256)
    if opt.command=='unpack':
        target=opt.destination; require(not target.exists() and not target.is_symlink(), 'destination exists; never overwrite it')
        with tempfile.TemporaryDirectory(dir=target.parent) as td:
            staging=Path(td)/'validated'; staging.mkdir()
            for n,b in files.items():
                p=staging/n;p.parent.mkdir(parents=True,exist_ok=True);p.write_bytes(b)
            staging.rename(target)
    print(f'PASS {opt.sha256}: {len(files)-1} checksummed files and one complete manifest')


if __name__=='__main__':
    try:main()
    except (ValueError,KeyError,OSError,zipfile.BadZipFile) as e: sys.exit(f'FAIL: {e}')
