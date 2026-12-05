"""Reproducible diagnostic sheet. Project actual GLB triangles, section actual edges; never synthetic outlines."""
import matplotlib
matplotlib.use('Agg')
import matplotlib.pyplot as plt
from matplotlib.collections import PolyCollection,LineCollection
from matplotlib.patches import Circle
import numpy as np

INK='#173544';TEAL='#08776F';MIST='#85BCC5';GOLD='#E5AB36';AMBER='#A45C00';PINK='#A52565';GRAY='#CBD6D9';BLUE='#29639C'
def mesh(sc,n):return np.asarray(sc.geometry[sc.graph[n][1]].triangles)*1000

def fill(ax,t,h,k,col,z=0):
    ax.add_collection(PolyCollection(t[:,:,[h,k]],facecolors=col,edgecolors=col,linewidths=.22,zorder=z,antialiased=False))

def section(t,z):
    seg=[]
    for tri in t[(t[:,:,2].min(1)<z)&(t[:,:,2].max(1)>z)]:
        ends=[]
        for a,b in zip(tri,np.roll(tri,-1,axis=0)):
            if (a[2]-z)*(b[2]-z)<0:ends.append((a+(b-a)*((z-a[2])/(b[2]-a[2])))[:2])
        if len(ends)==2:seg.append(ends)
    return seg

def fmt(ax,xlabel,ylabel):
    ax.spines[['top','right']].set_visible(False)
    for k in ('left','bottom'):ax.spines[k].set_color('#A7B7BD')
    ax.tick_params(colors='#496370',length=3,labelsize=9);ax.set_xlabel(xlabel,fontsize=10);ax.set_ylabel(ylabel,fontsize=10)

def mark(ax,xy,marker='o',col=TEAL,size=55):
    ax.scatter(*xy,s=size,marker=marker,c=col,edgecolor='white',linewidth=.7,zorder=10)

def overlay(path,rows,vsc,psc,regs):
    from probe_contacts import rotation,flat_id
    lookup={r['id']:r for r in rows}; iso=lambda case:lookup['isolated/left/r2/'+case]
    m=mesh(vsc,'grasper_jaw_left');pp={k:mesh(psc,k) for k in sorted(regs) if '_left_' in k}
    fig=plt.figure(figsize=(13.7,9.4),facecolor='white');f=fig.text
    plt.rcParams.update({'font.family':'DejaVu Sans','text.color':INK,'axes.labelcolor':INK})
    f(.055,.955,'GEOMETRY VERIFICATION  /  GRASPER COMPANION V2',size=11,color=TEAL,weight='bold')
    f(.055,.907,'Where the first sphere contact lands',size=28,color=INK,weight='bold')
    f(.055,.873,'Measured witnesses on the accepted visual and companion proxy, in authored millimetres. No physics engine or contact offset.',size=11)
    def header(x,y,k,title):f(x,y,k,size=11,weight='bold',color=TEAL);f(x+.023,y,title,size=14,weight='bold',color=INK)
    header(.055,.803,'A','Inner face · left jaw');header(.70,.803,'B','Outer rail strip · enlarged')
    a=fig.add_axes([.078,.586,.576,.203]);a.set_aspect('equal');fill(a,m,2,0,GRAY)
    fill(a,m[468:528],2,0,MIST,1)
    for n,t in pp.items():fill(a,t[[i for i in range(len(t)) if flat_id(n,i)]],2,0,GOLD,2)
    for c in ['gold_rail_pos','gold_rail_neg','gold_heel','gold_nose']:
        x,y,z=iso(c)['proxy']['witnesses'][0]['local_point_mm'];mark(a,(z,x))
    for c in ['heel_strip','outer_strip_pos','window_strip_neg','nose_window_strip','distal_strip']:
        rr=iso(c) if c!='heel_strip' else lookup['isolated/left/r1/heel_strip'];w=rr['visual']['witnesses'][0];x,y,z=w['local_point_mm'];mark(a,(z,x),'X',PINK,59)
    a.annotate('heel',xy=(4.1,0),xytext=(3.,-3.8),arrowprops={'arrowstyle':'-','color':INK},fontsize=9)
    a.annotate('nose',xy=(22.4,0),xytext=(22.5,-3.8),arrowprops={'arrowstyle':'-','color':INK},fontsize=9)
    a.text(8.0,3.0,'+X rail',fontsize=9);a.text(8.,-3.25,'−X rail',fontsize=9)
    a.set(xlim=(-.5,24.5),ylim=(-4.1,4.1),yticks=[-2,0,2],xticks=[0,5,10,15,20]);fmt(a,'Distal Z (mm)','X (mm)')
    f(.056,.504,'●  gold hit',size=10,color=TEAL,weight='bold');f(.151,.504,'✕  visual-flat hit omitted by gold',size=10,color=PINK,weight='bold')
    f(.378,.504,'Blue = visual flat   /   ochre = gold caps',size=10)
    b=fig.add_axes([.734,.587,.219,.193]);r=iso('outer_strip_pos');cvs=section(m,12.);cpx=section(pp['px_left_rail_xpos'],12.)
    for lines,col,lw in ((cvs,TEAL,3.2),(cpx,AMBER,1.6)):b.add_collection(LineCollection(lines,colors=col,linewidths=lw))
    for kind,marker,col in [('proxy','D',AMBER),('visual','X',PINK)]:
        x,y,z=r[kind]['witnesses'][0]['local_point_mm'];mark(b,(x,y),marker,col,80)
    b.annotate('proxy rim',xy=(1.865,0),xytext=(1.842,.013),ha='center',fontsize=9,arrowprops={'arrowstyle':'-','color':AMBER})
    b.annotate('visual flat',xy=(1.885,0),xytext=(1.904,.013),ha='center',fontsize=9,arrowprops={'arrowstyle':'-','color':PINK})
    b.set(xlim=(1.823,1.924),ylim=(-.033,.022),xticks=[1.84,1.865,1.885,1.91],yticks=[-.02,0]);fmt(b,'X (mm) · Z = 12 mm','Local Y (mm)')
    f(.70,.504,'20 μm transverse witness shift  /  R = 2 mm',size=10)
    header(.055,.438,'C','One sphere, two window witnesses');header(.531,.438,'D','Full open · opposite jaw blocks this path')
    c=fig.add_axes([.08,.139,.389,.254]);
    for t,col,lw in [(m,TEAL,3.0),*[(t,AMBER,1.55) for t in pp.values()]]:
        c.add_collection(LineCollection(section(t,13.4),colors=col,linewidths=lw))
    ev=iso('window_center')['proxy'];cen=np.array(ev['center_hinge_mm'])[:2];c.add_patch(Circle(cen,2,fill=False,edgecolor=BLUE,linewidth=1.6));c.plot(*cen,'+',color=BLUE)
    seen=set()
    for w in ev['witnesses']:
        x,y,z=w['local_point_mm'];k=(round(x,3),round(y,3))
        if k in seen:continue
        seen.add(k);mark(c,(x,y),'D',AMBER,67);c.plot([x,cen[0]],[y,cen[1]],'--',lw=1,color=BLUE)
    c.annotate('R = 2 mm',xy=(1.61,2.60),xytext=(2.08,2.89),fontsize=9,color=BLUE,arrowprops={'arrowstyle':'-','color':BLUE})
    c.set(xlim=(-3.35,3.5),ylim=(-1.55,3.65),yticks=[-1,0,1,2,3]);c.set_aspect('equal');fmt(c,'Transverse X (mm)','Local Y (mm)')
    d=fig.add_axes([.564,.139,.388,.254]); rr=lookup['full_open/left/r2/opposite_first'];event=rr['proxy'];
    for side in ('left','right'):
        RT=rotation(side,25).T;t=mesh(vsc,'grasper_jaw_'+side)@RT;fill(d,t,2,1,GRAY)
        for name in sorted(regs):
            if '_'+side+'_' not in name:continue
            t=mesh(psc,name);fill(d,t@RT,2,1,MIST,1)
            loop=np.array(regs[name]['polygon_xz_m'])*1000;v=np.c_[loop[:,0],np.zeros(len(loop)),loop[:,1]]@RT
            d.plot(v[:,2],v[:,1],color=AMBER,linewidth=1,zorder=2)
    RT=rotation('left',25).T;S=np.array(rr['start_target_local_mm'])@RT;E=np.array(rr['end_target_local_mm'])@RT;C=np.array(event['center_hinge_mm']);Q=np.array(event['witnesses'][0]['local_point_mm'])@rotation('right',25).T
    d.plot([S[2],C[2]],[S[1],C[1]],color=BLUE,linewidth=1.6);d.plot([C[2],E[2]],[C[1],E[1]],'--',color=BLUE,linewidth=1)
    d.add_patch(Circle((C[2],C[1]),2,fill=False,edgecolor=BLUE,linewidth=1.25,zorder=3));mark(d,(Q[2],Q[1]),'D',AMBER,65)
    d.annotate('right nose first',xy=(Q[2],Q[1]),xytext=(6.7,13.9),fontsize=9,arrowprops={'arrowstyle':'-','color':INK});target=np.array([1.68,0,13.4])@RT;mark(d,(target[2],target[1]),'o',TEAL,38)
    d.annotate('left target',xy=(target[2],target[1]),xytext=(3.2,-10.1),fontsize=9,arrowprops={'arrowstyle':'-','color':INK})
    d.set(xlim=(-1,27.5),ylim=(-12.1,18.7),yticks=[-10,0,10]);d.set_aspect('equal');fmt(d,'Distal Z from hinge (mm)','Hinge Y (mm)')
    f(.055,.073,'C  |  Teal: visual section. Ochre: proxy. Both rim contacts are incidental.',size=10)
    f(.531,.073,'D  |  ±25°, R = 2 mm. Dashed path lies after the first block.',size=10)
    f(.055,.030,'Diagnostic fixtures only. Multiple facets can meet at one point; a geometric candidate is not evidence of a bilateral grasp.',size=10,color='#466271')
    fig.savefig(path,dpi=165,facecolor='white',metadata={'Software':'Grasper offline probe verification'});plt.close(fig)
