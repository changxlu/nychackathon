"""Read-only, commit-pinned verification: HTTPS GETs only, no git or git-lfs client."""
from pathlib import Path
import argparse,hashlib,json,urllib.request as u,zipfile
from concurrent.futures import ThreadPoolExecutor
LOCK=json.loads(Path(__file__).with_name('source-lock.json').read_text());sha=lambda x:hashlib.sha256(x).hexdigest()
def verify(data,rec):
 assert (len(data),sha(data))==(rec['size'],rec['sha256']),rec
 if 'git_blob' in rec:assert hashlib.sha1(b'blob '+str(len(data)).encode()+b'\0'+data).hexdigest()==rec['git_blob']
 return data
def collect(out,repo_cache=None,grasper_cache=None,offline=False):
 out.mkdir(parents=True,exist_ok=True)
 def get(url):
  if offline:raise RuntimeError('No verified cache; HTTPS GET disabled by --offline: '+url)
  with u.urlopen(url,timeout=45) as res:return res.read()
 def repo(rec):
  p=rec['path'];cache=(repo_cache/p if repo_cache else out/'repo'/p);d=verify(cache.read_bytes() if cache.is_file() else get(rec['url']),rec);dest=out/'repo'/p;dest.parent.mkdir(parents=True,exist_ok=True);dest.write_bytes(d)
 with ThreadPoolExecutor(max_workers=6) as ex:list(ex.map(repo,LOCK['repo_files']))
 for name,r in LOCK['binary_inputs'].items():
  if 'media' in r:
   cache=grasper_cache or out/name;p=(out/'repo'/r['pointer_path']).read_text();assert ('oid sha256:'+r['sha256']) in p and ('size '+str(r['size'])) in p;d=cache.read_bytes() if cache.is_file() else get(r['media'])
  else:
   with zipfile.ZipFile(out/'repo'/r['archive_path']) as z:assert z.namelist()==[r['single_member']];d=z.read(r['single_member'])
  verify(d,r);(out/name).write_bytes(d);t='grasper' if name=='grasper_closed.glb' else 'clip_applier';pr=json.loads((out/'repo'/'assets'/'instruments'/t/'physics_profile.json').read_text());assert pr['assets']['variants'][0]['sha256']==r['sha256'];print(name,len(d),sha(d))
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--out',type=Path,required=True);ap.add_argument('--repo-cache',type=Path);ap.add_argument('--grasper-cache',type=Path);ap.add_argument('--offline',action='store_true');a=ap.parse_args();collect(a.out,a.repo_cache,a.grasper_cache,a.offline)
