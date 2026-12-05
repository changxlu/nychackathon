"""Amend only the SHA of the loose frames. Keep companion member and its published source/GLB hashes independent. Produces an in-place safe copy in the requested destination."""
from pathlib import Path
import sys,json,hashlib

def sync(src,fr,dest):
 j=json.loads(src.read_text());new=hashlib.sha256(fr.read_bytes()).hexdigest();assert j['assets']['loose_frames']=='frames.json' and j['assets']['loose_frames_sha256'] in ('10889fa484fd5637e83dd156f0b3abd735ac56363624e980e8e88f81d6faf0c2',new);j['assets']['loose_frames_sha256']=new;dest.write_text(json.dumps(j,indent=2)+'\n')
if __name__=='__main__':sync(*map(Path,sys.argv[1:]))
