#!/usr/bin/env python3
"""Fetch pinned sources/pointers and SHA256-verified binary assets. Cache is disposable."""
import argparse, concurrent.futures, hashlib, json, re, urllib.request, time
from pathlib import Path
PIN='ffee2b904f1d0d367354ca3eb38b1cf09a3a2db8'
REPO='https://github.com/changxlu/nychackathon'
RAW=f'https://raw.githubusercontent.com/changxlu/nychackathon/{PIN}/'
MEDIA=f'https://media.githubusercontent.com/media/changxlu/nychackathon/{PIN}/'
HERE=Path(__file__).resolve().parent
CASES=('case_001','case_004')
ENVS=('assets/environments/charite_or','assets/props/operating_table'); GRASP='assets/instruments/grasper/grasper_closed.glb'
CODE=['AGENTS.md','COMMUNICATION.md','assets/instruments/TOOL_SPEC.md','contracts/tasks/chole_cvs.json','contracts/environment.md','unity/docs/chole-cvs-design.md','unity/Assets/Scripts/Runtime/CaseLoader.cs','unity/Assets/Scripts/Runtime/Chole/TubeModel.cs','unity/Assets/Scripts/Runtime/Chole/CholeScene.cs','unity/Assets/Scripts/Runtime/Chole/CholeConfig.cs','unity/Assets/Scripts/Runtime/Instruments/Scissors.cs','pipeline/model_cystic.py','pipeline/README.md']
OLD='61ba379a85444324388821fa0144615c15867406'
OLD_TABLE='assets/props/operating_table/operating_table.glb'
def historic_table(cache):
    """Verify archived table at the commit which introduced the 99,638 text."""
    prefix=RAW.replace(PIN,OLD);oid='fed448121766acb46e8037252bd7795b3c8093ad62a2c4cdba4f22f3a1898383';n=508524
    root=cache/'historical'/OLD;pointer=root/'table.pointer';out=root/'operating_table.glb';root.mkdir(exist_ok=True,parents=True)
    if not pointer.exists():pointer.write_bytes(get(prefix+OLD_TABLE))
    assert f'oid sha256:{oid}\nsize {n}' in pointer.read_text()
    if not out.exists():out.write_bytes(get(MEDIA.replace(PIN,OLD)+OLD_TABLE))
    assert sha(out.read_bytes())==oid and out.stat().st_size==n
    return {'commit':OLD,'path':OLD_TABLE,'sha256':oid,'bytes':n,'source':f'{REPO}/blob/{OLD}/{OLD_TABLE}','manifest':f'{REPO}/blob/{OLD}/assets/props/operating_table/manifest.json','historical_budget':f'{REPO}/blob/{OLD}/pipeline/README.md'}
def link(path,lines=''):return f'{REPO}/blob/{PIN}/{path}{lines}'
def get(url):
    for i in range(3):
        try:
            with urllib.request.urlopen(url,timeout=35) as r:return r.read()
        except Exception:
            if i==2:raise
            time.sleep(1+i)
def src(cache,p):
    out=cache/'repo'/p
    if not out.is_file():
        out.parent.mkdir(exist_ok=True,parents=True);out.write_bytes(get(RAW+p))
    return out.read_bytes()
def sha(b):return hashlib.sha256(b).hexdigest()
def acquire(cache):
    roots=[f'assets/{c}' for c in CASES]+list(ENVS)
    for p in CODE: src(cache,p)
    paths=[GRASP];manifest_rows=[]
    for root in roots:
        p=root+'/manifest.json'; b=src(cache,p);j=json.loads(b);manifest_rows.append({'path':p,'sha256':sha(b),'source':link(p)})
        paths += [root+'/'+i['mesh'] for i in j.get('structures',[])+j.get('surfaces',[])] if 'structures' in j else [root+'/'+j['mesh']]
    def one(p):
        pointer=src(cache,p); m=re.fullmatch(rb'version https://git-lfs.github.com/spec/v1\noid sha256:([0-9a-f]{64})\nsize (\d+)\n?',pointer);assert m, p
        h=m.group(1).decode();n=int(m.group(2));q=cache/'blobs'/p
        if not q.is_file() or sha(q.read_bytes())!=h:
            b=get(MEDIA+p);assert sha(b)==h and len(b)==n,(p,'nonmatching LFS object');q.parent.mkdir(exist_ok=True,parents=True);q.write_bytes(b)
        b=q.read_bytes();assert sha(b)==h and len(b)==n and b.startswith(b'glTF'),p
        return {'path':p,'sha256':h,'bytes':n,'source':link(p),'verified_binary_url':MEDIA+p,'git_pointer_blob_sha1':hashlib.sha1(f'blob {len(pointer)}\0'.encode()+pointer).hexdigest()}
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:rows=list(pool.map(one,paths))
    return {'repository':REPO,'commit':PIN,'assets':rows,'historical_table':historic_table(cache),'sources':manifest_rows+[{'path':p,'sha256':sha(src(cache,p)),'source':link(p)} for p in CODE]}
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cache',type=Path,default=HERE/'.cache');p.add_argument('--out',type=Path,default=HERE/'input-provenance.json');a=p.parse_args();r=acquire(a.cache);a.out.write_text(json.dumps(r,indent=2)+'\n');print('Verified',len(r['assets']),'actual GLBs;',a.out)
