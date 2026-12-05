"""Output dimensioned silhouettes and finite edge diagrams from final GLB geometry, not illustrative shapes."""
from silhouette import *
from meshlib import *
from matplotlib import pyplot as plt
from matplotlib.path import Path as MP
from matplotlib.patches import PathPatch,Rectangle
from PIL import Image,ImageOps,ImageDraw,ImageFont
from matplotlib.collections import LineCollection
from shapely.geometry import Polygon
from matplotlib.lines import Line2D
A=ROOT/'evidence';A.mkdir(exist_ok=True);BG='#f8fafb';INK='#172f3d';GRAY='#687b85';DARK='#2b4a59';GREEN='#0f7e80';ORANGE='#c65128';MINT='#d2e7e7';LINE='#bdd1d7'
plt.rcParams.update({'font.family':'DejaVu Sans','font.size':10,'figure.facecolor':BG,'axes.facecolor':BG,'axes.edgecolor':LINE,'xtick.color':GRAY,'ytick.color':GRAY,'text.color':INK,'axes.labelcolor':GRAY,'savefig.facecolor':BG})
def decorate(fig,k,h,sub):
 fig.text(.055,.955,k,va='top',fontsize=10,fontweight='bold',color=GREEN);fig.text(.055,.905,h,va='top',fontsize=24,fontweight='bold');fig.text(.055,.839,sub,va='top',fontsize=11.5,color=GRAY)
def fill(ax,g,col,ec=None,lw=.6,alpha=1,ls='-'):
 for pp in get_parts(g):
  if pp.geom_type!='Polygon':continue
  verts=[];codes=[]
  for r in [pp.exterior,*pp.interiors]:
   v=np.array(r.coords);verts.extend(v);codes.extend([MP.MOVETO]+[MP.LINETO]*(len(v)-2)+[MP.CLOSEPOLY]);
  ax.add_patch(PathPatch(MP(np.array(verts),np.array(codes)),facecolor=col,edgecolor=ec,linewidth=lw,alpha=alpha,linestyle=ls,joinstyle='round'))
def axes(ax,xlabel=None,ylabel=None):
 ax.spines[['right','top']].set_visible(False);ax.set_aspect('equal');ax.tick_params(labelsize=8,length=3);ax.set_xlabel(xlabel or '');ax.set_ylabel(ylabel or '')
full,lod=[getmeshes(ROOT/'models'/n)[1] for n in FILENAMES];S=surfaces(full);sres=json.load(open(A/'silhouette-results.json'));sg=json.load(open(ROOT/'blade-interface.json'));J=['Closed','Half open','Fully open'];gap=sg['primary_pose_samples']

def silhouette_plate():
 fig=plt.figure(figsize=(14,8));decorate(fig,'01  /  RIG + LOD','One hinge rig, three poses','Same 1,012 blade triangles in both tiers. The full silhouette is filled; the dashed teal line is the LOD outline.')
 ax=fig.add_axes([.072,.52,.88,.27]);ax.set_xlim(-90,354);ax.set_ylim(-68,13);g1=proj(full,.5,[1,0,0]);g2=proj(lod,.5,[1,0,0]);fill(ax,g1,DARK);fill(ax,g2,'none',GREEN,.8,1,'--');axes(ax,'Root +Z, distal (mm)','+Y (mm)');ax.set_xticks([-80,0,80,160,240,330]);ax.set_yticks([-60,-30,0]);ax.text(.55,.57,'WHOLE TOOL   /   HALF OPEN',transform=ax.transAxes,fontsize=9,color=GRAY,fontweight='bold',va='top')
 for i,j in enumerate(PO):
  ax=fig.add_axes([.068+i*.316,.155,.274,.270]);gg,hh=[proj(d,j,[1,0,0]) for d in [full,lod]];fill(ax,gg,DARK);fill(ax,hh,'none',GREEN,1.12,1,'--');ax.set_xlim(327,350.5);ax.set_ylim(-10.25,8.2);axes(ax,'Root +Z (mm)','+Y (mm)' if i==0 else '');ax.set_xticks([330,340,350]);ax.set_yticks([-8,0,8]);ax.plot(330,0,'o',mfc=BG,mec=GRAY,ms=3);ax.set_title(f'{J[i]}   /   {int(44*j)}° included',loc='left',fontweight='bold',fontsize=12,pad=7)
 out=f"Worst whole-tool deviation: {sres['per_pose'][0]['max_observed_mm']:.3f} mm observed; ≤ {math.ceil(sres['per_pose'][0]['max_bound_mm']*1000)/1000:.3f} mm in the six tested views, at each pose. Working blades: 0.000 mm."
 fig.text(.055,.062,out,fontsize=11,color=INK,fontweight='bold');fig.text(.055,.028,'Orthographic projections; distances measured on exterior and hole outlines in both directions. Not an all-view surface bound. Units: mm.',fontsize=9,color=GRAY);fig.savefig(A/'silhouette-poses.png',dpi=145);plt.close(fig)

def edge_plate():
 fig=plt.figure(figsize=(14,7.9));decorate(fig,'02  /  GEOMETRY ONLY','The cutting land is not the blade back','Orange marks a finite, jaw-local surface patch. Cyan marks the opposite noncutting back. Neither patch is a solid collider.')
 ax=fig.add_axes([.065,.265,.47,.485]);right=fig.add_axes([.618,.265,.335,.485]);proxy=getmeshes(ROOT/'companion/proxy_reference.glb')[1];
 for k in ['scissors_jaw_left','scissors_jaw_right']:
  g=proj(full,1,[1,0,0],{k});from shapely.affinity import translate
  fill(ax,translate(g,xoff=-330), '#b7c9d0',DARK,.8);side=k.split('_')[-1];sgn=SIDES[side];
  for tag,color in [('passive_back',GREEN),('active_edge',ORANGE)]:
   v,f,n=proxy[f'scissors_label_{tag}_{side}'];tris=v[f]@rotx(-sgn*MAX).T;lines=[p[[0,1,2,0],:][:,[2,1]] for p in tris];ax.add_collection(LineCollection(lines,colors=color,linewidths=1.8))
  # Actual section of triangulated solid / finite label at local z=12.5mm, jaws closed.
  v,f,n=full[k];m=unit_mesh(v,f);s=m.section([0,0,1],[0,0,12.5]);
  for chain in s.discrete:right.fill(chain[:,0],chain[:,1],fc='#b7c9d0',ec=DARK,lw=.8)
  for tag,color in [('passive_back',GREEN),('active_edge',ORANGE)]:
   v,f,n=proxy[f'scissors_label_{tag}_{side}'];t=v[f];lines=[clip(a,2,12.5,12.5)[:,:2] for a in t if min(a[:,2])<12.5<max(a[:,2])];right.add_collection(LineCollection(lines,colors=color,linewidths=3.3))
 o=sg['primary_open'];yl=o['lower_ceiling_y_mm'];yu=o['upper_floor_y_mm'];x0,x1=PRIMARY;ax.add_patch(Rectangle((x0,yl),x1-x0,yu-yl,facecolor=MINT,edgecolor=GREEN,lw=1.05,alpha=.85));ax.annotate('',(12.6,yu),(12.6,yl),arrowprops={'arrowstyle':'<->','color':GREEN,'lw':1.2});ax.text(13.0,-.60,'8.073',fontsize=9,fontweight='bold',color=GREEN,rotation=90,ha='center',va='center');ax.set_xlim(-2,20);ax.set_ylim(-10,8.6);axes(ax,'Distance distal to hinge, +Z (mm)','Opening axis, +Y (mm)');ax.set_title('Fully open  /  view along +X',loc='left',fontweight='bold',fontsize=12,pad=8);ax.plot(0,0,'+',c=GRAY);ax.set_xticks([0,5,10,15,20]);
 right.set_title('Closed  /  transverse section at Z = 12.5 mm',loc='left',fontweight='bold',fontsize=11.1,pad=8);right.set_xlim(-1.16,1.17);right.set_ylim(-2.3,1.3);axes(right,'Transverse +X (mm)','+Y (mm)');right.axvline(0,color=GRAY,linewidth=.6,ls=':',alpha=.6);right.set_xticks([-1,-.5,0,.5,1]);right.text(.96,.94,'left / upper  +X',transform=right.transAxes,color=GRAY,ha='right',fontsize=9);right.text(.04,.016,'right / lower  −X',transform=right.transAxes,color=GRAY,ha='left',fontsize=9)
 fig.text(.055,.152,'Full-open working band: 10.5–14.5 mm distal to the pin.',fontweight='bold',fontsize=11);fig.text(.055,.112,'Minimum upper Y across that whole band minus maximum lower Y gives a rectangular clear opening of 8.073 mm. Both witnesses lie on active lands.',fontsize=10.3,color=GRAY);fig.text(.055,.068,'Each land is 0.18 mm wide in X; closed bypass separation is 0.06 mm. Whole-blade and tip-to-tip distances are not a cutting test.',fontsize=10.3,color=GRAY);fig.savefig(A/'edge-regions.png',dpi=145);plt.close(fig)

def beauty():
 raw=ROOT/'.scratch/render';f=Image.new('RGB',(1460,1035),'#f8fafb');d=ImageDraw.Draw(f);font=lambda size,bold=False:ImageFont.truetype('/usr/share/fonts/truetype/dejavu/DejaVuSans'+('-Bold' if bold else '')+'.ttf',size)
 d.text((55,35),'03  /  VISUAL ASSET',font=font(17,True),fill=GREEN);d.text((52,66),'Laparoscopic scissors',font=font(48,True),fill=INK);d.text((55,135),'Actual full GLB · opaque PBR · five independently named rigid parts · no Unity runtime capture',font=font(19),fill=GRAY)
 def put(name,xy,sz):
  i=Image.open(raw/(name+'.png')).convert('RGB');l,t=xy;w,h=sz;z=ImageOps.contain(i,sz);border=i.getpixel((4,4));d.rectangle([l,t,l+w,t+h],fill=border);f.paste(z,(l+(w-z.width)//2,t+(h-z.height)//2))
 put('beauty_full',(55,180),(1350,322));d.text((55,516),'Whole instrument  /  half open',font=font(17,True),fill=INK)
 put('beauty_handle',(55,565),(650,348));put('beauty_tip',(753,565),(652,348));d.text((55,927),'Fixed proximal grip',font=font(21,True),fill=INK);d.text((753,927),'Articulated distal fork and blades',font=font(21,True),fill=INK);d.text((55,965),'Open finger rings, sculpted arms and molded barrel ribs.',font=font(16),fill=GRAY);d.text((753,965),'Both sibling jaws at 22°; the pin stays fixed.',font=font(16),fill=GRAY);f.save(A/'scissors-overview.jpg',quality=90,subsampling=0)
if __name__=='__main__':silhouette_plate();edge_plate();beauty()
