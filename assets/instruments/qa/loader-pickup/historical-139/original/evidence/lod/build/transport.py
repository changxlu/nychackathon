"""Deterministic ordinary ZIP transport; one unpacked, canonically named GLB per inner archive."""
import io,zipfile,hashlib,argparse,json
from pathlib import Path
from assemble import FULL,NAMES
sha=lambda b:hashlib.sha256(b).hexdigest()
def pack_bytes(items):
 buf=io.BytesIO()
 with zipfile.ZipFile(buf,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=9) as z:
  for n,d in sorted(items.items()):
   i=zipfile.ZipInfo(n,(1980,1,1,0,0,0));i.create_system=3;i.external_attr=0o100644<<16;i.comment=b'';i.extra=b'';z.writestr(i,d,compress_type=zipfile.ZIP_DEFLATED,compresslevel=9)
 return buf.getvalue()
if __name__=='__main__':
 ap=argparse.ArgumentParser();ap.add_argument('--lod',type=Path,required=True);ap.add_argument('--out',type=Path,required=True);ap.add_argument('--report',type=Path,required=True);a=ap.parse_args();a.out.mkdir(exist_ok=True,parents=True);report={}
 for t in FULL:
  n=NAMES[t]+'.glb';d=(a.lod/n).read_bytes();z=pack_bytes({n:d});(a.out/(n+'.zip')).write_bytes(z)
  with zipfile.ZipFile(io.BytesIO(z)) as zp:assert zp.namelist()==[n] and zp.read(n)==d and zp.testzip() is None
  report[t]=dict(tracked_zip='assets/instruments/lod-scissors-checkpoint/'+n+'.zip',zip_sha256=sha(z),zip_bytes=len(z),member=n,glb_sha256=sha(d),glb_bytes=len(d),unpacked_promotion_path='assets/instruments/'+t+'/'+n,ordinary_one_member_zip=True)
 a.report.write_text(json.dumps(report,indent=2)+'\n')
