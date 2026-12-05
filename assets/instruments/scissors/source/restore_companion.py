"""Offline CLI for central one-GLB-ZIP depot: python source/restore_companion.py <scissors delta root> <new external-output.zip>."""
import hashlib,sys,zipfile
from pathlib import Path

def info(n):
 zi=zipfile.ZipInfo(n,(1980,1,1,0,0,0));zi.compress_type=zipfile.ZIP_DEFLATED;zi.create_system=3;zi.external_attr=0o100644<<16;return zi
def main():
 r=Path(sys.argv[1]).resolve();o=Path(sys.argv[2]).resolve();c=r/'companion';p=r/'proxy_reference.glb.zip';assert not o.exists() and not o.is_relative_to(r),'choose a new output outside input';members={f.relative_to(c).as_posix():f.read_bytes() for f in c.rglob('*') if f.is_file()}
 with zipfile.ZipFile(p) as z:assert z.namelist()==['proxy_reference.glb'];members['proxy_reference.glb']=z.read('proxy_reference.glb')
 sums={n:h for h,n in (s.split('  ',1) for s in members['SHA256SUMS.txt'].decode().splitlines())};assert set(sums)==set(members)-{'SHA256SUMS.txt'} and all(hashlib.sha256(members[n]).hexdigest()==h for n,h in sums.items());
 with zipfile.ZipFile(o,'w',compression=zipfile.ZIP_DEFLATED,compresslevel=9) as z:
  for n in sorted(members):z.writestr(info(n),members[n],compresslevel=9)
 print(o,len(members),'verified members')
if __name__=='__main__':main()
