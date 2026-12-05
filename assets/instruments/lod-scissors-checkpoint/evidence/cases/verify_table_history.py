#!/usr/bin/env python3
"""Verify that the historical '99,638' source differs only in the table payload, not its fixture membership."""
from pathlib import Path
import json,concurrent.futures,hashlib,argparse
from acquire_case_inputs import HERE,REPO,PIN,OLD,OLD_TABLE,RAW,GRASP,get,src,sha
UPDATE='e018c7f107bb1e3e76ec159002f3dc57a00d4aa5'
def run(cache):
    root=cache/'historical'/OLD/'comparison';root.mkdir(exist_ok=True,parents=True);current=json.loads((HERE/'input-provenance.json').read_bytes());paths=[a['path'] for a in current['assets']]; paths+=['assets/case_001/manifest.json','assets/case_004/manifest.json','assets/environments/charite_or/manifest.json','assets/props/operating_table/manifest.json'];
    def compare(p):
        f=root/p;f.parent.mkdir(exist_ok=True,parents=True)
        if not f.exists():f.write_bytes(get(RAW.replace(PIN,OLD)+p))
        now=src(cache,p);old=f.read_bytes();r={'path':p,'identical_git_blob_contents':now==old,'historical_source':f'{REPO}/blob/{OLD}/{p}','pinned_source':f'{REPO}/blob/{PIN}/{p}'}
        if p.endswith('.glb'):r.update({'old_binary_sha256':old.decode().split('sha256:')[1].split()[0],'pinned_binary_sha256':now.decode().split('sha256:')[1].split()[0]});
        else:r.update({'old_json_sha256':sha(old),'pinned_json_sha256':sha(now)})
        return r
    with concurrent.futures.ThreadPoolExecutor(max_workers=6) as ex:rows=list(ex.map(compare,paths))
    different=[a['path'] for a in rows if not a['identical_git_blob_contents']];asset_diffs=[p for p in different if p.endswith('.glb')];assert asset_diffs==[OLD_TABLE],asset_diffs
    def items(j):return [(g,x['id'],x['mesh']) for g in ['structures','surfaces'] for x in j.get(g,[])]
    for c in ('case_001','case_004'):
        p=f'assets/{c}/manifest.json';assert set(items(json.loads((root/p).read_bytes())))==set(items(json.loads(src(cache,p))))
    commitcache=root/'table-update.json';url=f'https://api.github.com/repos/changxlu/nychackathon/commits/{UPDATE}';
    if not commitcache.exists():commitcache.write_bytes(get(url))
    j=json.loads(commitcache.read_bytes());assert j['sha']==UPDATE;files={f['filename']:f.get('patch','') for f in j['files']};p=files['assets/props/operating_table/manifest.json'];assert '-  "triangles": 2800' in p and '+  "triangles": 880' in p
    return {'historical_pin':OLD,'current_pin':PIN,'table_change_commit':UPDATE,'table_change_url':j['html_url'],'verified_manifest_diff':p,'verified_pointer_diff':files[OLD_TABLE],'case_mesh_membership_identical':True,'checked_binary_payloads':len(asset_diffs)+sum(1 for a in rows if a['path'].endswith('.glb') and a['identical_git_blob_contents']),'changed_binary_payloads':asset_diffs,'changed_text_files':[p for p in different if not p.endswith('.glb')],'comparisons':rows}
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cache',type=Path,default=HERE/'.cache');p.add_argument('--out',type=Path,default=HERE/'historical-reconciliation.json');a=p.parse_args();r=run(a.cache);a.out.write_text(json.dumps(r,indent=2)+'\n');print(r['checked_binary_payloads'],'old/new GLB pointers checked; changed:',r['changed_binary_payloads'],'; commit:',r['table_change_url']);print('text manifests with content changes:',r['changed_text_files'])
