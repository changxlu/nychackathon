#!/usr/bin/env python3
"""Build one pinned, unmodified C++ TU in a tempdir; run it and verify published CSVs.
Usage: python3 reproduce.py [--source /path/to/existing/git/repository] [--emit DIR]
The default is read-only; --emit writes a separate pair of CSV files instead of comparing.
"""
# SPDX-License-Identifier: MIT (synthetic reference harness only)
import argparse
import csv
import hashlib
import io
import json
import math
import os
from pathlib import Path
import subprocess as sp
import tarfile
import tempfile

HERE = Path(__file__).resolve().parent
PIN = '10a70bc146a97873dc3c8fef372f5217e010542e'
FORK = 'https://github.com/changxlu/PositionBasedDynamics.git'
TU = 'PositionBasedDynamics/XPBD.cpp'
TU_SHA256 = '884158fcf17cbc7498f5ca0e8f52f936f1dbc33906d1cb4723807889c671b791'
LICENSE_SHA256 = '825d46292692c501a88ddd745cddf69e2198b8354f44ae1f192627d79bad2ae7'
SOURCE_PATHS = ['LICENSE', TU, 'PositionBasedDynamics/XPBD.h',
                'PositionBasedDynamics/PositionBasedDynamics.h', 'PositionBasedDynamics/MathFunctions.h',
                'Common/Common.h', 'extern/eigen/Eigen']
INPUT = 'id,p0x,p0y,p0z,p1x,p1y,p1z,w0,w1,rest,compliance,dt,lambda_in'.split(',')
DELTA = 'dx0,dy0,dz0,dx1,dy1,dz1,lambda_out'.split(',')
CXX_FLAGS = ['-std=c++17', '-O1', '-DUSE_DOUBLE', '-DEIGEN_MPL2_ONLY', '-DEIGEN_DONT_VECTORIZE',
             '-ffp-contract=off', '-ffunction-sections', '-fdata-sections']


def read_csv(path):
    with path.open(encoding='ascii', newline='') as f:
        return list(csv.reader(f))


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def compile_oracle(tmp, local_source):
    if local_source is None:
        repo = tmp / 'git'
        sp.run(['git', 'init', '--bare', '--quiet', str(repo)], check=True)
        sp.run(['git', '-C', str(repo), 'remote', 'add', 'origin', FORK], check=True)
        sp.run(['git', '-C', str(repo), 'fetch', '--depth=1', '--no-tags', '--filter=blob:none', 'origin', PIN], check=True)
    else:
        repo = Path(local_source).resolve()
    git = ['git', '-C', str(repo)]
    commit = sp.check_output(git + ['rev-parse', '--verify', PIN + '^{commit}'], text=True).strip()
    if commit != PIN:
        raise RuntimeError('wrong source commit')
    # Extract from the commit object, not the current branch or dirty working files.
    raw = sp.check_output(git + ['archive', '--format=tar', PIN, *SOURCE_PATHS])
    src = tmp / 'src'
    src.mkdir()
    with tarfile.open(fileobj=io.BytesIO(raw), mode='r:') as archive:
        for m in archive:
            if m.isdir():
                continue
            if not m.isfile() or not ((m.name in SOURCE_PATHS) or m.name.startswith('extern/eigen/Eigen/')) or '..' in Path(m.name).parts:
                raise RuntimeError('unexpected source tree entry ' + m.name)
            dest = src / m.name
            dest.parent.mkdir(parents=True, exist_ok=True)
            dest.write_bytes(archive.extractfile(m).read())
    if sha(src / TU) != TU_SHA256 or sha(src / 'LICENSE') != LICENSE_SHA256 or sha(HERE / 'PositionBasedDynamics-LICENSE.txt') != LICENSE_SHA256:
        raise RuntimeError('pinned TU or MIT notice hash mismatch')
    # Unused XPBD routines reference other TUs; discard their sections at link, rather
    # than editing the file or linking the original engine, demos, OpenGL or Python.
    exe = tmp / 'oracle'
    cxx = os.environ.get('CXX', 'c++')
    sp.run([cxx, *CXX_FLAGS, '-I' + str(src), '-I' + str(src/'extern/eigen'),
            '-x', 'c++', str(HERE/'oracle.cpp.txt'), str(src/TU), '-Wl,--gc-sections', '-o', str(exe)], check=True)
    version = sp.check_output([cxx, '--version'], text=True).splitlines()[0]
    return exe, version


class Oracle:
    def __init__(self, exe):
        self.p = sp.Popen([str(exe)], stdin=sp.PIPE, stdout=sp.PIPE, text=True)
        self.calls = 0

    def __call__(self, values):
        if len(values) != 12 or not all(math.isfinite(float(v)) for v in values):
            raise ValueError('invalid numerical input')
        self.p.stdin.write(' '.join(map(str, values)) + '\n')
        self.p.stdin.flush()
        result = [float(v) for v in self.p.stdout.readline().split()]
        if len(result) != 7 or not all(map(math.isfinite, result)):
            raise RuntimeError('oracle returned malformed output')
        self.calls += 1
        return result

    def close(self):
        self.p.stdin.close()
        self.p.stdout.close()
        if self.p.wait() != 0:
            raise RuntimeError('upstream adapter failed')


def fmt(x):
    return '0' if x == 0 else format(x, '.17g')


def independent_vectors(oracle):
    header, *rows = read_csv(HERE/'distance_inputs.csv')
    if header != INPUT or any(len(r) != len(header) for r in rows) or len(set(r[0] for r in rows)) != len(rows):
        raise ValueError('invalid independent case schema')
    return [header + DELTA] + [r + [fmt(x) for x in oracle(r[1:])] for r in rows]


def chain_vectors(oracle):
    c = json.loads((HERE/'chain_input.json').read_text(encoding='ascii'))
    pts, w = c['xyz_m'], c['inverse_mass_1_per_kg']
    edges, lengths, comps = c['edges_in_solver_order'], c['rest_m'], c['compliance_m_per_N']
    dt, marks = c['dt_s'], c['record_after_sweeps']
    lam = [0.] * len(edges)
    head = ['sweep','max_abs_C_m','rms_C_m','max_abs_augmented_C_m']
    head += [f'p{i}{axis}_m' for i in range(len(pts)) for axis in 'xyz']
    head += [f'lambda{i}_kg_m' for i in range(len(edges))]
    out = [head]
    for sweep in range(max(marks) + 1):
        if sweep:
            for j, (a, b) in enumerate(edges):
                q = oracle(pts[a] + pts[b] + [w[a], w[b], lengths[j], comps[j], dt, lam[j]])
                pts[a] = [p+d for p, d in zip(pts[a], q[:3])]
                pts[b] = [p+d for p, d in zip(pts[b], q[3:6])]
                lam[j] = q[6]
        if sweep in marks:
            residuals = [math.dist(pts[a], pts[b]) - r for (a,b), r in zip(edges, lengths)]
            augmented = [r + g * l / dt**2 for r,g,l in zip(residuals, comps, lam)]
            vals = [max(map(abs, residuals)), math.sqrt(sum(r*r for r in residuals)/len(residuals)), max(map(abs, augmented))]
            vals += [x for pt in pts for x in pt] + list(lam)
            out.append([str(sweep)] + [fmt(v) for v in vals])
    return out


def compare(filename, got):
    ref = read_csv(HERE / filename)
    if len(ref) != len(got) or ref[0] != got[0]:
        raise AssertionError(f'{filename}: header/row count mismatch')
    err = 0.
    for n, (a, b) in enumerate(zip(ref[1:], got[1:]), start=2):
        if a[0] != b[0] or len(a) != len(ref[0]) or len(b) != len(a):
            raise AssertionError(f'{filename}:{n}: row key/length mismatch')
        for k in range(1, len(a)):
            x,y = float(a[k]),float(b[k]); e = abs(x-y)
            if not math.isfinite(x) or not math.isfinite(y) or e > 2e-12:
                raise AssertionError(f'{filename}:{n}:{ref[0][k]}: {x} != {y}')
            err = max(err,e)
    return err


def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source', type=Path, help='existing local Git repository containing the pin; worktree need not be checked out')
    p.add_argument('--emit', type=Path, help='save regenerated CSVs here instead of comparing')
    a=p.parse_args()
    if a.emit and a.emit.resolve() == HERE:
        p.error('--emit must target a separate directory, not the published goldens')
    with tempfile.TemporaryDirectory(prefix='nych-xpbd-') as t:
        exe, compiler=compile_oracle(Path(t), a.source)
        oracle=Oracle(exe)
        try:
            outputs={'distance_vectors.csv':independent_vectors(oracle), 'chain_convergence.csv':chain_vectors(oracle)}
        finally:
            oracle.close()
        stats={}
        for name, rows in outputs.items():
            if a.emit:
                a.emit.mkdir(parents=True, exist_ok=True)
                with (a.emit/name).open('w', encoding='ascii', newline='') as f:
                    csv.writer(f, lineterminator='\n').writerows(rows)
                stats[name]={'rows':len(rows)-1,'sha256':sha(a.emit/name)}
            else:
                stats[name]={'rows':len(rows)-1,'max_abs_delta':compare(name, rows),'sha256':sha(HERE/name)}
        print(json.dumps({'mode':'emit' if a.emit else 'verified','source_sha':PIN,'compiler':compiler,
                          'original_solver_calls':oracle.calls,'datasets':stats},sort_keys=True,indent=2))


if __name__=='__main__':
    main()
