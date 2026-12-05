#!/usr/bin/env python3
"""Managed two-hand phase schedule, not Unity execution. Run from a fresh checkout after staging the original case."""
from pathlib import Path
import struct,json,hashlib,argparse,subprocess,tempfile,os
import numpy as np,trimesh
p=argparse.ArgumentParser(description=__doc__);p.add_argument('--stage',required=True,type=Path);p.add_argument('--out',required=True,type=Path);p.add_argument('--dotnet',default='dotnet');a=p.parse_args();pkg=Path(__file__).resolve().parent;ids=json.loads((pkg/'Evidence/staging-inputs.json').read_text())['original_LFS_files'];assert not a.out.exists(),'output exists: choose a new file'
with tempfile.TemporaryDirectory() as td:
 t=Path(td);subprocess.run([a.dotnet,'build',pkg/'Tests/HostReplay.csproj','-c','Release','--artifacts-path',t/'build','--nologo'],check=True)
 for n in ['liver','gallbladder','cystic_duct','cystic_artery','common_bile_duct','common_hepatic_duct','right_hepatic_artery']:
  rel='assets/case_001/'+n+'.glb'; f=a.stage/rel;meta=ids[rel]
  if f.stat().st_size!=meta['bytes'] or hashlib.sha256(f.read_bytes()).hexdigest()!=meta['sha256']:raise RuntimeError('Input failed verification: '+rel)
  m=trimesh.load(f,force='mesh',process=False);m.apply_transform(np.diag([-1.,1.,1.,1.]));(t/(n+'.bin')).write_bytes(struct.pack('<ii',len(m.vertices),len(m.faces))+np.asarray(m.vertices,dtype='<f4').tobytes()+np.asarray(m.faces,dtype='<i4').tobytes())
 b=subprocess.check_output([a.dotnet,t/'build/bin/HostReplay/release/HostReplay.dll',pkg/'Evidence/case_001-command-inputs.json',t]);rows=json.loads(b);assert len(rows)==4
 a.out.write_bytes(b);print('Managed phase reconstruction only:',[(r['hz'],r['spike'],r['clipIllustrations'],r['cutIllustrations'],r['specimenRetained']) for r in rows]);print('SHA-256:',hashlib.sha256(b).hexdigest())
