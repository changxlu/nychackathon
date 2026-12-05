using System;
using System.Numerics;
using System.Collections.Generic;

namespace Nych.ContactCompare
{
    // Immutable local triangle soup. Build once on mesh/scale/topology change, not per pose.
    public sealed class ObstacleMesh
    {
        struct Node {public Bounds3 Box; public int Left,Right,Start,Count;}
        readonly Triangle[] _tri; readonly Node[] _nodes; int _used;
        public readonly bool ClosedSolid; public int TriangleCount {get{return _tri.Length;}}
        sealed class ByCenter : IComparer<Triangle> {readonly int k;public ByCenter(int axis){k=axis;}public int Compare(Triangle a,Triangle b){return a.Center(k).CompareTo(b.Center(k));}}
        static readonly ByCenter[] Order={new ByCenter(0),new ByCenter(1),new ByCenter(2)};
        public ObstacleMesh(Vector3[] vertices,int[] indices,bool closedSolid)
        {
            if(vertices==null||indices==null||indices.Length<3||indices.Length%3!=0)throw new ArgumentException("Invalid obstacle triangles.");
            ClosedSolid=closedSolid; var list=new List<Triangle>(indices.Length/3);
            Dictionary<long,int> edges=closedSolid?new Dictionary<long,int>():null;
            int[] weld=closedSolid?new int[vertices.Length]:null;
            var ids=closedSolid?new Dictionary<Vector3,int>():null;
            for(int i=0;i<vertices.Length;i++){
                if(!Mathx.Spatial(vertices[i]))throw new ArgumentException("Nonfinite obstacle vertex.");
                if(closedSolid){int id;if(!ids.TryGetValue(vertices[i],out id)){id=ids.Count;ids.Add(vertices[i],id);}weld[i]=id;}
            }
            for(int i=0;i<indices.Length;i+=3){int a=indices[i],b=indices[i+1],c=indices[i+2];
                if((uint)a>=vertices.Length||(uint)b>=vertices.Length||(uint)c>=vertices.Length)throw new ArgumentException("Obstacle vertex index out of range.");
                var t=new Triangle(new D(vertices[a]),new D(vertices[b]),new D(vertices[c]));
                if(t.N.Sq==0)continue; // zero-area primitives do not define a surface
                list.Add(t);if(closedSolid){AddEdge(edges,weld[a],weld[b]);AddEdge(edges,weld[b],weld[c]);AddEdge(edges,weld[c],weld[a]);}
            }
            if(list.Count==0)throw new ArgumentException("Empty obstacle surface.");
            if(closedSolid) foreach(int n in edges.Values) if(n!=2)throw new ArgumentException("closedSolid requires exactly two faces per welded edge. Repair mesh or explicitly label it as a two-sided sheet.");
            _tri=list.ToArray();_nodes=new Node[2*_tri.Length];Build(0,_tri.Length);
        }
        static void AddEdge(Dictionary<long,int> edges,int a,int b){long key=((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);int n;edges.TryGetValue(key,out n);edges[key]=n+1;}
        int Build(int start,int count)
        {
            int index=_used++;Bounds3 box=_tri[start].Box;for(int i=start+1;i<start+count;i++){box.Add(_tri[i].Box.Min);box.Add(_tri[i].Box.Max);}
            Node n=new Node{Box=box,Start=start,Count=count};
            if(count>6){D e=box.Max-box.Min;int axis=e.X>=e.Y&&e.X>=e.Z?0:e.Y>=e.Z?1:2; Array.Sort(_tri,start,count,Order[axis]);int l=count/2;n.Left=Build(start,l);n.Right=Build(start+l,count-l);n.Count=0;}
            _nodes[index]=n;return index;
        }
        internal bool Hit(SweepHull hull,int node,ref Budget budget,out Witness w)
        {
            w=default(Witness); if(!budget.Use())return true;
            Node n=_nodes[node]; if(!hull.TouchesBox(n.Box))return false;
            if(n.Count==0)return Hit(hull,n.Left,ref budget,out w)||Hit(hull,n.Right,ref budget,out w);
            for(int i=n.Start;i<n.Start+n.Count;i++) {if(!budget.Use())return true;if(hull.MayTouch(_tri[i],out w))return true;}return false;
        }
        internal bool Inside(Vector3 local,ref Budget budget)
        { D p=new D(local);return ClosedSolid&&_nodes[0].Box.Contains(p)&&(Ray(p,0,ref budget)&1)!=0; }
        int Ray(D p,int node,ref Budget budget)
        {
            if(!budget.Use())return 0;Node n=_nodes[node];Bounds3 b=n.Box;
            if(p.X>b.Max.X||p.Y<b.Min.Y||p.Y>b.Max.Y||p.Z<b.Min.Z||p.Z>b.Max.Z)return 0;
            if(n.Count==0)return Ray(p,n.Left,ref budget)+Ray(p,n.Right,ref budget);
            int hits=0;for(int i=n.Start;i<n.Start+n.Count;i++){if(!budget.Use())break;if(Geo.Ray(p,_tri[i]))hits++;}return hits;
        }
    }
    internal struct Budget {public int Used, Max;public bool Overflow;public bool Use(){if(Used>=Max){Overflow=true;return false;}Used++;return true;}}
}
