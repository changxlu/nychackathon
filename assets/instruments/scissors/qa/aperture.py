"""Project #139 finite-section helpers (YZ projection)."""
import numpy as np
from shapely.geometry import Polygon,Point,LineString,MultiPoint,box
from shapely.ops import unary_union
def clip_z(poly,z0,z1):
    for z,sgn in [(z0,1),(z1,-1)]:
        new=[]
        if not len(poly):break
        for a,b in zip(poly,np.roll(poly,-1,axis=0)):
            ina=sgn*(a[2]-z)>=0;inb=sgn*(b[2]-z)>=0
            if ina:new.append(a)
            if ina!=inb:new.append(a+(b-a)*(z-a[2])/(b[2]-a[2]))
        poly=np.array(new)
    return poly

def projection(polys):
    parts=[]
    for v in polys:
        if len(v)<3:continue
        p=Polygon(v[:,[2,1]])
        parts.append(p if p.area>1.e-14 and p.is_valid else MultiPoint(v[:,[2,1]]).convex_hull)  # Edge-on bevels project to lines; keep them.
    return unary_union(parts)

def active_intervals(polys):
    intervals=sorted((p[:,2].min(),p[:,2].max()) for p in polys if len(p)>=3);lo,hi=intervals[0]
    for a,b in intervals[1:]:
        if a>hi+1e-8:raise ValueError('disconnected projected active edge')
        hi=max(b,hi)
    return [float(lo),float(hi)]

def gap_bounds(shapes,z0,z1):
    cut=LineString([(z0,-1000),(z0,1000)]) if z0==z1 else box(z0,-1000,z1,1000)
    a=shapes['left'].intersection(cut);b=shapes['right'].intersection(cut)
    if a.is_empty or b.is_empty:raise ValueError('missing blade at requested station')
    lo=a.bounds[1];hi=b.bounds[3];return {'z_root_mm':[z0,z1],'upper_inner_floor_y_mm':lo,'lower_inner_ceiling_y_mm':hi,'signed_edge_gap_y_mm':lo-hi,'mid_y_mm':(lo+hi)/2}

