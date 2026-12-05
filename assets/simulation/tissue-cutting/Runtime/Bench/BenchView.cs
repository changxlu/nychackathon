using System.Collections.Generic;
using Nych.Tissue.Working;
using UnityEngine;
namespace Nych.Tissue.Unity
{
    // One dynamic two-sided surface mesh; locator ribbons display the same finite loops/edges used by the kernel.
    internal sealed class BenchView
    {
        readonly Transform parent; readonly Mesh mesh; readonly Material surface,ink; readonly Transform visuals; readonly List<LineRenderer>[] toolLines={new List<LineRenderer>(),new List<LineRenderer>(),new List<LineRenderer>()};
        readonly List<Transform> sites=new List<Transform>(); Material siteIdle,siteCut;int version=-1;Vector3[] vertices;
        public BenchView(Transform parent,TissueSurface s)
        {
            this.parent=parent;var mr=Child("Dynamic training sheet",parent);var mf=mr.AddComponent<MeshFilter>();mesh=new Mesh{name="Unscored tissue (instance)"};mesh.MarkDynamic();mf.sharedMesh=mesh;
            surface=Mat(new Color(.74f,.31f,.32f));var render=mr.AddComponent<MeshRenderer>();render.sharedMaterial=surface;
            ink=Mat(Color.white);siteIdle=Mat(new Color(.97f,.75f,.30f));siteCut=Mat(new Color(.25f,.9f,.63f));visuals=Child("Working locators (query geometry only)",parent).transform;
            for(int hand=0;hand<3;hand++) {int n=hand==2?2:8;for(int j=0;j<n;j++)toolLines[hand].Add(Line(visuals,hand==2?.00015f:.00012f));}
            for(int i=0;i<s.SeamSiteCount;i++){var go=Child("Seam site "+i,parent);var dot=go.AddComponent<MeshFilter>();dot.sharedMesh=DotMesh;go.AddComponent<MeshRenderer>().sharedMaterial=siteIdle;go.transform.localScale=Vector3.one*.00030f;sites.Add(go.transform);}
            Render(s);
        }
        Mesh dotMesh;
        Mesh DotMesh { get {if(dotMesh!=null)return dotMesh;dotMesh=new Mesh{name="Bench site octahedron"};dotMesh.vertices=new[]{Vector3.right,Vector3.left,Vector3.up,Vector3.down,Vector3.forward,Vector3.back};dotMesh.triangles=new[]{0,2,4,2,1,4,1,3,4,3,0,4,2,0,5,1,2,5,3,1,5,0,3,5};dotMesh.colors=new[]{Color.white,Color.white,Color.white,Color.white,Color.white,Color.white};dotMesh.RecalculateNormals();return dotMesh;}}
        static GameObject Child(string n,Transform t){var g=new GameObject(n);g.transform.SetParent(t,false);return g;}
        static Material Mat(Color c){var shader=Shader.Find("NYCH/TissueBenchSurface");if(shader==null)shader=Shader.Find("Sprites/Default");var m=new Material(shader);m.color=c;return m;}
        LineRenderer Line(Transform t,float width){var go=Child("Working region",t);var lr=go.AddComponent<LineRenderer>();lr.useWorldSpace=false;lr.sharedMaterial=ink;lr.widthMultiplier=width;lr.numCapVertices=2;lr.enabled=false;return lr;}
        public void Tool(int id,bool present,Frame f,bool selected,bool held,bool accepted)
        {
            var ls=toolLines[id];for(int i=0;i<ls.Count;i++) {var ln=ls[i];ln.enabled=present;if(!present)continue;
                Color color=accepted||held?new Color(.24f,1f,.65f):id==2?new Color(1f,.82f,.24f):id==0?new Color(.30f,.79f,1f):new Color(.92f,.50f,1f);if(!selected&&!held)color=Color.Lerp(color,Color.gray,.48f);ln.startColor=ln.endColor=color;
                if(id==2){ln.positionCount=2;var jaw=i==0?f.L:f.R;ln.SetPosition(0,RackApi.U(jaw.At(i==0?Lands.LeftA:Lands.RightA)));ln.SetPosition(1,RackApi.U(jaw.At(i==0?Lands.LeftB:Lands.RightB)));}
                else{bool left=i<4;var jaw=left?f.L:f.R;var loop=(left?Lands.LeftGrip:Lands.RightGrip)[i%4];ln.loop=true;ln.positionCount=loop.Length;for(int j=0;j<loop.Length;j++)ln.SetPosition(j,RackApi.U(jaw.At(loop[j])));}
            }
        }
        public void Render(TissueSurface s){bool change=s.TopologyVersion!=version || vertices==null||vertices.Length!=s.VertexCount;
            if(change){version=s.TopologyVersion;vertices=new Vector3[s.VertexCount];mesh.Clear();}
            for(int i=0;i<vertices.Length;i++)vertices[i]=RackApi.U(s.Position(i));mesh.vertices=vertices;
            if(change){var tint=new Color[vertices.Length];for(int i=0;i<tint.Length;i++)tint[i]=i>=117||vertices[i].x>0?new Color(1f,.91f,.87f):Color.white;mesh.colors=tint;var idx=new int[s.TriangleCount*3];for(int i=0;i<idx.Length;i++)idx[i]=s.Index(i);mesh.triangles=idx;}
            mesh.RecalculateNormals();mesh.RecalculateBounds();for(int i=0;i<sites.Count;i++){sites[i].localPosition=RackApi.U(s.SeamPosition(i))+new Vector3(0,0,-.00012f);sites[i].GetComponent<Renderer>().sharedMaterial=s.IsCut(i)?siteCut:siteIdle;}
        }
        public void Dispose(){Object.Destroy(mesh);Object.Destroy(dotMesh);Object.Destroy(surface);Object.Destroy(ink);Object.Destroy(siteIdle);Object.Destroy(siteCut);}
    }
}
