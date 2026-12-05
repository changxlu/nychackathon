"""Plotting helper for slab_contact.py (uses only measured polygons and sections)."""
import numpy as np
import trimesh
from shapely.geometry import MultiPoint, Polygon, box


def draw(result, regs, proxy, path):
    import matplotlib
    matplotlib.use('Agg')
    import matplotlib.pyplot as plt
    from matplotlib.lines import Line2D
    from matplotlib.patches import Patch, Rectangle
    from matplotlib import rcParams
    rcParams.update({'font.family':'DejaVu Sans','font.size':10,'axes.labelsize':10,'xtick.labelsize':9,
                     'ytick.labelsize':9,'hatch.linewidth':0.75, 'svg.fonttype':'none'})
    ink='#192E38'; muted='#435965'; light='#CED8DA'; paper='#FFFFFF'; jaw='#CAD3D5'
    ochre='#94682C'; gold='#F1D89F'; aqua='#65CAC0'; deep='#145C61'; berry='#91214E'; tissue='#E4EEF6'; blue='#356785'
    fig=plt.figure(figsize=(14.2,9.3),facecolor=paper)
    def text(x,y,v,size=10,color=ink,weight='normal',**kw):
        return fig.text(x,y,v,fontsize=size,color=color,fontweight=weight,va='top',**kw)
    def panel(x,y,tag,title,sub):
        text(x,y,tag,10,deep,'bold'); text(x+.030,y+.002,title,14,ink,'bold'); text(x+.030,y-.030,sub,10,muted)
    def axes(bounds):
        a=fig.add_axes(bounds); a.set_facecolor('white')
        for k in ('right','top'): a.spines[k].set_visible(False)
        for k in ('left','bottom'): a.spines[k].set_color('#98ABAD')
        a.tick_params(length=3,colors=muted,pad=3); a.xaxis.label.set_color(muted); a.yaxis.label.set_color(muted)
        a.grid(False); return a
    def fill(a,poly,**kw):
        if poly.is_empty or poly.geom_type!='Polygon': return
        xs,zs=poly.exterior.xy; a.fill(zs,xs,**kw)
    def annotate(a,txt,src,dst,ha='left',color=ink):
        a.annotate(txt,xy=src,xytext=dst,ha=ha,va='center',fontsize=9,color=color,
                   arrowprops={'arrowstyle':'-','color':color,'linewidth':.9,'shrinkA':1,'shrinkB':2})
    def gband(v): return f'{v:.2f}' if abs(v-round(v,2))<1e-10 else f'{v:g}'
    band,fine=result['band_mm'],result['fine_band_mm']; r=result['box']['marker_local_z_mm']; w=result['box']['world_X_limits_mm']
    p2,p4=result['poses']; L=.057; R=.538; text(L,.972,'Grasper geometry  /  02',10,deep,'bold')
    text(L,.935,'A rigid slab touches each nose along a line, not a face',23,ink,'bold')
    text(L,.884,'At the distal-marker stop, the ideal contact area is exactly 0 mm² on all eight gold patches. A distance band measures nearby label area only.',11,muted)
    fig.add_artist(Line2D([L,.966],[.85,.85],transform=fig.transFigure,color=light,lw=.9))
    panel(L,.832,'A','Finite slab in the jaw opening','4 mm stop shown • actual nose proxy sections at X = 0')
    panel(R,.832,'B','Where the physical line falls','One jaw shown in its own plane • both jaws give the same areas')
    ax=axes([.077,.590,.385,.157]); ax.set_xlim(20.95,25.68); ax.set_ylim(-3.65,3.65)
    t=p4['t_mm']; s=p4['sin_theta']; c=p4['cos_theta']; Z0=p4['Z0_mm_from_hinge']; depth=result['box']['axial_depth_mm']
    ax.add_patch(Rectangle((Z0,-t/2),depth,t,fc=tissue,ec=blue,lw=1.35,zorder=1))
    for side,j in [(-1,'left'),(1,'right')]:
        _,meshkey=proxy.graph['px_'+j+'_nose']; m=proxy.geometry[meshkey]
        line=trimesh.intersections.mesh_plane(m,[1,0,0],[0,0,0]).reshape(-1,3)*1000
        X,Y,Z=line.T; YY=c*Y+side*s*Z; ZZ=-side*s*Y+c*Z
        hull=MultiPoint(np.column_stack((ZZ,YY))).convex_hull
        x,y=hull.exterior.xy; ax.fill(x,y,facecolor=jaw,edgecolor='#60757F',lw=1,zorder=2)
        flat=Z[Y==0]; ext=np.array([flat.min(),flat.max()]); ax.plot(c*ext,side*s*ext,lw=2.1,color=ochre,zorder=3)
        ax.plot([Z0],[side*t/2],marker='D',color=berry,markersize=5,zorder=5)
    ax.text(Z0+depth*.57,0,'Rigid slab',ha='center',va='center',fontsize=10,fontweight='bold',color=blue)
    ax.text(21.63,0,'No slab\nproximal\nto edge',va='center',ha='center',fontsize=8.5,color=muted)
    annotate(ax,'Edge touch',(Z0,t/2),(23.32,2.92),color=berry)
    ax.set_xticks([21,22,23,24,25]); ax.set_yticks([-2,0,2]); ax.set_xlabel('World Z from hinge (mm)   → distal'); ax.set_ylabel('World Y (mm)')
    b=axes([.558,.590,.384,.157]); b.set_xlim(2.05,23.75); b.set_ylim(-2.75,2.75)
    patches={q['id']:Polygon(np.array(q['polygon_xz_m'])*1000) for q in regs if '_left_' in q['id']}
    for name,poly in patches.items(): fill(b,poly,fc=gold,ec=ochre,lw=1.15)
    nose=patches['inner_left_nose']; nr=next(x for x in p4['patches'] if x['patch_id'].endswith('left_nose'))
    xmin,xmax=nr['touch_line_x_min_mm'],nr['touch_line_x_max_mm']; b.plot([r,r],[xmin,xmax],lw=2.9,color=berry,zorder=4)
    b.text(4.12,0,'Heel',ha='center',va='center',fontsize=8.8,color=ink)
    b.text(12.5,0,'Open window',ha='center',va='center',fontsize=9,color=muted)
    b.text(12.5,1.71,'+X rail',ha='center',va='center',fontsize=8.5,color=ink,bbox=dict(fc=gold,ec='none',pad=.8)); b.text(12.5,-1.68,'−X rail',ha='center',va='center',fontsize=8.5,color=ink,bbox=dict(fc=gold,ec='none',pad=.8))
    annotate(b,'Nose line',(r,0.45),(20.60,.39),ha='right',color=berry)
    b.set_xticks([3,5,10,15,20,22.4]); b.set_xticklabels(['3','5','10','15','20','22.4']); b.set_yticks([-2,0,2]); b.set_xlabel('Local jaw z (mm)   → distal'); b.set_ylabel('Local x (mm)')
    fig.add_artist(Line2D([L,.966],[.507,.507],transform=fig.transFigure,color=light,lw=.9))
    for i,p in enumerate((p2,p4)):
        sideX=(L,R)[i]; n=next(x for x in p['patches'] if x['patch_id'].endswith('left_nose'))
        panel(sideX,.488,('C','D')[i],f"{p['t_mm']:g} mm slab  ·  one nose",f"{p['left_deg']:.5f}° per jaw   |   Physical contact: {n['touch_line_length_mm']:.3f} mm line, 0 mm²")
        a=axes([(.077,.558)[i],.208,.385,.180]); a.set_xlim(21.52,22.84); a.set_ylim(-1.95,1.95)
        # Only distal-of-edge area inside the finite slab footprint participates.
        fill(a,nose,fc=gold,ec=ochre,lw=1.2)
        for delta,clr,hatch in [(band,aqua,None),(fine,'#C0E6DE','////')]:
            top=min(r+depth/p['cos_theta'],r+delta/p['sin_theta']); pp=nose.intersection(box(w[0],r,w[1],top)); fill(a,pp,fc=clr,ec=deep,lw=.8,hatch=hatch)
        a.plot([r,r],[xmin,xmax],color=berry,lw=2.9,zorder=5,solid_capstyle='butt')
        a.scatter([r,r],[xmin,xmax],s=16,color=berry,zorder=6)
        a.text(21.92,.1,'Outside slab\nfootprint',ha='center',va='center',color='#665634',fontsize=9)
        a.set_xticks([21.6,22.0,22.4,22.765]); a.set_xticklabels(['21.6','22.0','22.4','22.765']); a.set_yticks([-1.5,0,1.5]); a.set_xlabel('Local jaw z (mm)   → distal'); a.set_ylabel('Local x (mm)')
        text(sideX+.022,.130,f"{gband(band)} mm band: {n['within_band_patch_area_mm2']:.5f} mm²     |     {gband(fine)} mm band: {n['within_fine_band_patch_area_mm2']:.5f} mm²",10,ink,'bold')
    handles=[Patch(facecolor=gold,edgecolor=ochre,label='Gold label'),Line2D([],[],color=berry,lw=3,label='Physical touch line'),Patch(facecolor=aqua,edgecolor=deep,label=f'Within {gband(band)} mm of slab face'),Patch(facecolor='#C0E6DE',edgecolor=deep,hatch='////',label=f'Within {gband(fine)} mm (subset)')]
    fig.legend(handles=handles,loc='center',bbox_to_anchor=(.5,.077),ncol=4,frameon=False,handlelength=2.1,columnspacing=2.6,labelcolor=ink,fontsize=10)
    text(L,.043,'Distances are normal to the slab (world Y). Slab spans each jaw across X; there is no slab proximal to the leading edge. Axis scales differ. No material model or solver offset.',9,muted)
    fig.savefig(path,dpi=170,metadata={'Software':'slab_contact.py / companion v2'}); plt.close(fig)
