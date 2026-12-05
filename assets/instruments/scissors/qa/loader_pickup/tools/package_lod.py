"""Write the single-member standard GLB delivery ZIP to a requested destination; no git or LFS."""
import sys,zipfile,hashlib
from pathlib import Path
SHA='c73c1f54d28f44d52c1797bbc3f5875ed60cd9b6ba3fe9d35f566085bd2efcb7';ZSHA='69bfe4c7c146fad15913a793ca04ceff3a1df78c77dcdf10d4712358330f9a27'
def seal(src,dest):
 b=src.read_bytes();assert hashlib.sha256(b).hexdigest()==SHA and b[:4]==b'glTF';i=zipfile.ZipInfo('scissors_lod.glb',(1980,1,1,0,0,0));i.compress_type=zipfile.ZIP_DEFLATED;i.external_attr=0o100644<<16
 with zipfile.ZipFile(dest,'w') as f:f.writestr(i,b,compresslevel=9)
 with zipfile.ZipFile(dest) as f:assert f.namelist()==[i.filename] and f.read(i.filename)==b
 assert hashlib.sha256(dest.read_bytes()).hexdigest()==ZSHA
if __name__=='__main__':seal(*map(Path,sys.argv[1:]))
