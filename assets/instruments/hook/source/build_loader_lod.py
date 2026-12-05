#!/usr/bin/env python3
"""Mesh LOD for the exact PR 144 rigid hook. Does not write canonical source, proxy or frames.
Use: python build_hook_lod.py <#144 hook/source/build.py> <out/hook_lod.glb>
Dependencies: the canonical build's NumPy/SciPy. All temporary, non-authoritative builder sidecars are discarded.
"""
import argparse, hashlib, importlib.util, tempfile, shutil
from pathlib import Path
import numpy as np
PIN='d33ab29b8d4054e74ebbc7de8e3023998ea028cf019125b828ff4ec9c675f9f0'
def main(src,dst):
    if hashlib.sha256(src.read_bytes()).hexdigest()!=PIN: raise ValueError('not the exact original hook generator')
    spec=importlib.util.spec_from_file_location('source_hook',src); m=importlib.util.module_from_spec(spec); spec.loader.exec_module(m)
    source_loft=m.loft; calls=[]
    def reduce(rings,material,*args,**kwargs):
        shape=(len(rings),len(rings[0])); calls.append(shape)
        if shape[1]==40:
            zs=np.array([r[0,2] for r in rings]); wanted=[-126,-123,-113,-111.6,-107,-89,-78,-65,-43,-29,-21,-14,-12.9,-9.6,0]
            ix=[list(zs).index(z) for z in wanted]; js=[0,2,5,7,10,12,15,17,20,22,25,27,30,32,35,37]
        elif shape==(2,48): ix=[0,1];js=list(range(0,48,4))
        elif shape==(11,32):ix=list(range(11));js=list(range(0,32,4))
        elif shape==(28,32):return source_loft(rings,material,*args,**kwargs) # whole electrode preserved
        else: raise ValueError('Unexpected full ring map: '+str(shape))
        def projected(s,j):
            ia,ib=ix[s],ix[s+1]; ja,jb=js[j],js[j+1] if j+1<len(js) else shape[1]
            return material((ia+ib-1)//2,(ja+jb-1)//2)
        return source_loft([rings[i][js] for i in ix],projected,*args,**kwargs)
    with tempfile.TemporaryDirectory() as t:
        m.OUT=Path(t);m.COMP=m.OUT/'companion';m.VERIFY=m.COMP/'verification';m.loft=reduce;m.make()
        assert len(calls)==4;dst.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(m.OUT/'hook.glb',dst)
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('source',type=Path);p.add_argument('out',type=Path);a=p.parse_args();main(a.source,a.out)
