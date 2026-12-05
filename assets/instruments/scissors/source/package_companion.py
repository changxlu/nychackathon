"""Create the tool-contract companion ZIP from loose local artifacts; not a Git LFS transport."""
from pathlib import Path
import hashlib, zipfile
root=Path(__file__).resolve().parents[1]; c=root/'companion'
files=sorted(n for n in c.rglob('*') if n.is_file() and n.name!='SHA256SUMS.txt')
required={'START_HERE_B-William.md','proxy_reference.glb','proxy_spec.json','scissors_contact_reference.json','scissors_frames.json','geometry/pose_gaps.csv','geometry/pose_overlay.svg'}
assert {n.relative_to(c).as_posix() for n in files}==required
(c/'SHA256SUMS.txt').write_text(''.join(hashlib.sha256(n.read_bytes()).hexdigest()+'  '+n.relative_to(c).as_posix()+'\n' for n in files))
with zipfile.ZipFile(root/'scissors-companion.zip','w') as z:
    for p in sorted(files+[c/'SHA256SUMS.txt']):
        i=zipfile.ZipInfo(p.relative_to(c).as_posix(),(1980,1,1,0,0,0));i.external_attr=0o100644<<16;i.compress_type=zipfile.ZIP_DEFLATED;z.writestr(i,p.read_bytes(),compresslevel=9)
with zipfile.ZipFile(root/'scissors-companion.zip') as z:
    assert z.testzip() is None and all(z.read(k)==(c/k).read_bytes() for k in z.namelist())
