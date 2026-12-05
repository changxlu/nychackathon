#!/usr/bin/env python3
"""Stage the pinned Home/Simulate project into a NEW directory; never modify the source project.
Only pinned, public blobs are copied. Use --fetch-lfs only to download the original named LFS objects.
"""
import argparse, concurrent.futures, hashlib, json, os, re, shutil, subprocess, sys, tempfile, urllib.request
from pathlib import Path

PKG = Path(__file__).resolve().parent
ROOT = PKG.parents[2]
BASE = '085ad4827a785312d4a93ff40032489aef0cbb1d'
UPSTREAM = 'changxlu/nychackathon'
PROJECT = ('unity/Assets','unity/Packages','unity/ProjectSettings','unity/config','AGENTS.md','contracts','assets/case_001','assets/environments/charite_or','assets/props/operating_table','assets/instruments/grasper/grasper_closed.glb')

def git(*args):
    return subprocess.check_output(['git', '-C', str(ROOT), *args])

def native_tape(temp):
    # Inferred original post-nudge home for this frozen diagnostic, stored as an explicit INPUT.
    # No accepted transform feeds back into the sequence. Unity X flip exactly once.
    import csv, io
    home=(.047940394,-.040492836,.029524658)
    steps=json.loads((temp/'assets/case_001/step_targets.json').read_text())['steps']
    stops=[home]+[(-m['pos'][0],m['pos'][1],m['pos'][2]) for name in ('clip_duct','clip_artery') for m in steps[name]['clips']]
    assert len(stops)==7
    file=io.StringIO(); w=csv.writer(file,lineterminator='\n'); w.writerow(['row','case_x','case_y','case_z']); i=0
    for a,b in zip(stops,stops[1:]):
        for j in range(79):
            k=j/78; k=k*k*(3-2*k); w.writerow([i,*[format(v+(u-v)*k,'.9f') for v,u in zip(a,b)]]); i+=1
    raw=file.getvalue().encode('ascii'); (temp/'matched-native-input.csv').write_bytes(raw); return hashlib.sha256(raw).hexdigest()

def stage(dest, fetch):
    # Use Git object data for unmodified sources, not local edits, private sites, session files or optional models.
    names = git('ls-tree','-r','--name-only',BASE,'--',*PROJECT).decode().splitlines()
    if 'unity/Assets/Scenes/PegTransfer.unity' not in names: raise ValueError('Pinned scene missing; fetch baseline history (not just a source ZIP).')
    # Restrict data to manifest inputs; do not copy readmes/photos/auxiliary source scans as runtime data.
    names = [n for n in names if not n.startswith('assets/') or Path(n).suffix in {'.glb','.json'}]
    if dest == ROOT or ROOT in dest.parents: raise ValueError('Stage outside the source repository.')
    if dest.exists(): raise ValueError('Choose a NEW output folder; existing folders are never overwritten.')
    dest.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix='.contact-prepare-',dir=dest.parent) as scratch:
        temp = Path(scratch)/'project'; temp.mkdir()
        def cp(name):
            data = git('show',BASE+':'+name); path = temp/name; path.parent.mkdir(parents=True,exist_ok=True)
            if data.startswith(b'version https://git-lfs.github.com/spec/v1'):
                oid = re.search(rb'^oid sha256:([0-9a-f]{64})$',data,re.M).group(1).decode()
                size = int(re.search(rb'^size (\d+)$',data,re.M).group(1)); local = ROOT/name
                if local.exists() and local.stat().st_size == size: data = local.read_bytes()
                elif fetch:
                    url=f'https://media.githubusercontent.com/media/{UPSTREAM}/{BASE}/{name}'
                    with urllib.request.urlopen(url, timeout=90) as r: data = r.read(size+1)
                else: raise ValueError('Missing Git LFS data: '+name+'; run git lfs pull or explicitly add --fetch-lfs.')
                if len(data)!=size or hashlib.sha256(data).hexdigest()!=oid: raise ValueError('LFS size/hash mismatch: '+name)
                if name.endswith('.glb') and data[:4]!=b'glTF': raise ValueError('Invalid GLB: '+name)
                path.write_bytes(data); return name, oid
            path.write_bytes(data); return name,None
        with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool: copied = dict(pool.map(cp,names))
        # Worktree clone alone does not install compare behavior. Apply only to the disposable copy.
        patch = PKG/'host.patch'
        if not patch.is_file(): raise ValueError('Missing pinned demo host overlay.')
        for opts in (['--check'],[]):
            subprocess.run(['git','apply','--whitespace=error',*opts,str(patch)],cwd=temp,check=True)
        for layer, target in [('Engine','Scripts/ContactCompare/Engine'),('Host','Scripts/ContactCompare/Host'),('Native','Editor/ContactCompare')]:
            files = sorted((PKG/layer).glob('*.cs'))
            if not files: raise ValueError('Missing '+layer+' C# sources.')
            td = temp/'unity/Assets'/target; td.mkdir(parents=True)
            for p in files: shutil.copyfile(p,td/p.name)
        result = {'baseline':BASE,'source_commit':git('rev-parse','HEAD').decode().strip(),'editor':'6000.3.30f1','lfs_sha256':{k:v for k,v in copied.items() if v}, 'matched_native_tape_sha256':native_tape(temp), 'native_run':False}
        (temp/'stage.json').write_text(json.dumps(result,indent=2)+'\n'); temp.rename(dest)
    return result

def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--out', required=True,type=Path,help='new, disposable directory OUTSIDE this repo')
    ap.add_argument('--mode',choices=('finite','stock'),default='finite'); ap.add_argument('--fetch-lfs',action='store_true',help='download only SHA-pinned public LFS objects into the output, never the source checkout')
    ap.add_argument('--editor',default=os.environ.get('UNITY_EDITOR'),help='licensed 6000.3.30f1 Unity executable; or set UNITY_EDITOR')
    ap.add_argument('--prepare-only',action='store_true',help='verify dependencies and stage files; do not launch the Editor')
    ap.add_argument('--batch',action='store_true',help='headless five-part smoke through actual DemoFlow; not proof of task reach')
    ap.add_argument('--matched-tape',action='store_true',help='with --batch: replay an identical 474-row neutral-case input through the actual right-hand tool instead of running the five parts')
    ap.add_argument('--require-reach',action='store_true',help='strict extra gate: fail if ANY finite authored mark was missed (five-part --batch --mode finite only)')
    ap.add_argument('--lifecycle',action='store_true',help='with --batch --mode finite: test native camera isolation, writer ownership, missing collider refusal and cleanup/reentry')
    a = ap.parse_args(argv);
    if a.lifecycle and (not a.batch or a.mode!='finite' or a.matched_tape or a.require_reach): ap.error('--lifecycle requires --batch --mode finite and is separate from matched/reach gates')
    if a.require_reach and (not a.batch or a.matched_tape or a.mode!='finite'): ap.error('--require-reach needs --batch --mode finite (not --matched-tape)')
    if a.matched_tape and not a.batch: ap.error('--matched-tape requires --batch')
    dest=a.out.expanduser().resolve(); editor=Path(a.editor).expanduser().resolve() if a.editor else None
    if not a.prepare_only and (not editor or not editor.is_file()): ap.error('supply --editor /path/to/Unity or --prepare-only; no Unity license or Editor is bundled')
    out=stage(dest,a.fetch_lfs); print('Staged',len(out['lfs_sha256']),'hash-checked original LFS objects in',dest,flush=True)
    if a.prepare_only: return 0
    flags=['-projectPath',str(dest/'unity'),'-sessionsDir',str(dest/'sessions'),'-logFile',str(dest/'editor.log')]
    if a.mode=='stock': flags.append('-stockDemoContact')
    if a.matched_tape: flags.append('-contactMatchedTape')
    if a.require_reach: flags.append('-contactRequireReach')
    if a.batch: flags+=['-batchmode','-executeMethod',('HostLifecycleProbe.Run' if a.lifecycle else 'ContactCompareAcceptance.Run')]
    else: flags+=['-openfile',str(dest/'unity/Assets/Scenes/PegTransfer.unity')]
    print(' '.join([str(editor),*flags]),flush=True)
    try: rc=subprocess.call([str(editor),*flags],timeout=1800 if a.batch else None)
    except subprocess.TimeoutExpired: print('Native acceptance timed out; inspect editor.log.',file=sys.stderr); return 2
    if a.batch:
        receipt=dest/('native-lifecycle.json' if a.lifecycle else 'native-smoke.json')
        data=json.loads(receipt.read_text()) if receipt.is_file() else {}
        passed=(data.get('result')=='passed' and data.get('expectedMissingColliderRefusal') is True and data.get('assertions',0)>0) if a.lifecycle else data.get('passed') is True
        if rc or not passed: print('NO native pass. Inspect',dest/'editor.log',file=sys.stderr); return rc or 1
        if any((dest/'sessions').glob('*.jsonl')): print('Unexpected assessment session written; gate failed.',file=sys.stderr); return 1
    return rc
if __name__=='__main__':
    try: sys.exit(main())
    except (OSError,ValueError,subprocess.SubprocessError) as e: sys.exit('Contact demo: '+str(e))
