"""Compose the spec-shaped companion from the loose docs and one central, verified proxy ZIP."""
from pathlib import Path
from zipfile import ZipFile,ZipInfo,ZIP_DEFLATED
import sys,hashlib,json,io
if not __debug__:raise SystemExit('checks require nonoptimized Python')
root=Path(sys.argv[1]).resolve();out=Path(sys.argv[2]).resolve();assert not out.is_relative_to(root) and not out.exists(),'output must be new, outside input delta';x=root/'assets/instruments/lod-scissors-checkpoint';m=json.loads((x/'MANIFEST.json').read_text())['payloads']['scissors_proxy'];c=root/'assets/instruments/scissors/companion';files={q.relative_to(c).as_posix():q.read_bytes() for q in c.rglob('*') if q.is_file()};sha=lambda b:hashlib.sha256(b).hexdigest();raw=(root/m['archive']).read_bytes();assert sha(raw)==m['archive_sha256'];z=ZipFile(io.BytesIO(raw));assert z.namelist()==['proxy_reference.glb'] and z.testzip() is None;files['proxy_reference.glb']=z.read('proxy_reference.glb');assert sha(files['proxy_reference.glb'])==m['sha256'];expected=''.join(f'{sha(b)}  {n}\n' for n,b in sorted(files.items()) if n!='SHA256SUMS.txt').encode();assert expected==files['SHA256SUMS.txt'];b=io.BytesIO()
with ZipFile(b,'w',compression=ZIP_DEFLATED,compresslevel=9) as z:
 for n,x in sorted(files.items()):
  i=ZipInfo(n,(1980,1,1,0,0,0));i.create_system=3;i.external_attr=0o100644<<16;z.writestr(i,x,compress_type=ZIP_DEFLATED,compresslevel=9)
with ZipFile(io.BytesIO(b.getvalue())) as z:assert {k:z.read(k) for k in z.namelist()}==files and z.testzip() is None
out.write_bytes(b.getvalue());print(out,sha(b.getvalue()))
