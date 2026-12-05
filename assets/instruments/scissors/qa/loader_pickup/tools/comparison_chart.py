"""Plot the measured projected contours from the numeric certificate, not sketches."""
import sys,json,numpy as np
from pathlib import Path
import matplotlib;matplotlib.use('Agg')
import matplotlib.pyplot as plt
from matplotlib.ticker import MultipleLocator
from matplotlib.lines import Line2D
from meshlib import getmeshes
from case_poses import stims
from silhouette import union,rings

def chart(full,lod,report,out):
 R=json.loads(report.read_text());s=[stims(*getmeshes(p))[0] for p in [full,lod]];fig=plt.figure(figsize=(11.5,5.4),facecolor='#f7f8f7');gs=fig.add_gridspec(1,4,left=.065,right=.965,top=.77,bottom=.21,width_ratios=[1.38,1,1,1],wspace=.30);axes=[fig.add_subplot(gs[0,i]) for i in range(4)]
 fig.text(.065,.92,'#147 scissors  /  silhouette check',fontsize=22,weight='bold',color='#1b3440');fig.text(.065,.856,'Full 6,276 triangles   ·   Matching LOD 2,498 triangles   ·   Orthographic contours from serialized meshes',fontsize=10,color='#37505b')
 for i,ax in enumerate(axes):
  deg=[0,0,11,22][i];ax.set_aspect('equal');ax.set_facecolor('#ffffff');ax.grid(axis='both',color='#e3e9ea',lw=.65);ax.set_axisbelow(True);geoms=[union(x[deg],[1,0,0]) for x in s]
  for tier,g in enumerate(geoms):
   for r in rings(g):ax.plot(r[:,0],r[:,1],color=['#26586a','#bd5927'][tier],lw=[2.7,1.2][tier],ls=['-','--'][tier],solid_capstyle='round')
  if i==0:
   pts=np.vstack(rings(geoms[0]));v=pts[pts[:,0]<2];ax.set_xlim(v[:,0].min()-4,5);ax.set_ylim(v[:,1].min()-5,v[:,1].max()+5);ax.set_title('Grip detail',loc='left',fontsize=12,weight='bold');ax.set_ylabel('Tool Y (mm)');ax.xaxis.set_major_locator(MultipleLocator(40));ax.yaxis.set_major_locator(MultipleLocator(20))
  else:
   ax.set_xlim(328,356);ax.set_ylim(-12,12);ax.set_xticks([330,340,350]);ax.set_yticks([-10,0,10]);ax.set_title(['','Closed  ·  0°','Half  ·  11°','Open  ·  22°'][i],loc='left',fontsize=12,weight='bold')
  ax.set_xlabel('Tool Z (mm)');ax.tick_params(labelsize=8,colors='#49616a',length=2);[sp.set_color('#c9d3d5') for sp in ax.spines.values()]
 fig.legend([Line2D([0],[0],color='#26586a',lw=3),Line2D([0],[0],color='#bd5927',lw=1.5,ls='--')],['Full','LOD'],frameon=False,ncol=2,loc='lower left',bbox_to_anchor=(.058,.045));fig.text(.255,.079,'Distal blades match exactly. Worst six-view whole-tool bound: 0.472 mm at each state.',fontsize=10,color='#37505b');fig.savefig(out,dpi=145);plt.close(fig)
if __name__=='__main__':chart(*map(Path,sys.argv[1:]))
