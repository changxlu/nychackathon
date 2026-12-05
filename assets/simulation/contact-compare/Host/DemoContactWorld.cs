using System;
using System.Collections.Generic;
using UnityEngine;
using Nych.ContactCompare;
using Nych.ContactCompare.Demo;
using NV=System.Numerics.Vector3;
using NQ=System.Numerics.Quaternion;

namespace SurgSim
{
    // Uses actual rendered case triangles, not analytic bounds, decimated substitute meshes or
    // Physics.ClosestPoint (undefined for many nonconvex mesh colliders). No new scene colliders.
    internal sealed class DemoContactWorld
    {
        internal static NV N(Vector3 v) { return new NV(v.x,v.y,v.z); }
        internal static NQ N(Quaternion q) { return new NQ(q.x,q.y,q.z,q.w); }
        internal static Vector3 U(NV v) { return new Vector3(v.X,v.Y,v.Z); }
        internal static Quaternion U(NQ q) { return new Quaternion(q.X,q.Y,q.Z,q.W); }
        internal static RigidPose Pose(Transform t) { return new RigidPose(N(t.position),N(t.rotation)); }
        sealed class Row {public string role; public Collider[] evidence; public int expected; public Transform root;}
        sealed class Surface {public MeshFilter mf; public Mesh mesh; public Renderer renderer; public string role; public Vector3 scale; public int id; public ObstacleMesh field; public DemoActionSurface action; public RigidPose previous;}
        readonly List<Row> rows=new List<Row>();
        readonly List<Surface> surfaces=new List<Surface>();
        Obstacle[] snapshot; readonly Vector3 neck; readonly Transform specimen; public bool Retracting;
        readonly Dictionary<string,int> permits=new Dictionary<string,int>();
        readonly HashSet<string> hidden=new HashSet<string>(); readonly List<Renderer> hiddenRenderers=new List<Renderer>();
        public DemoContactWorld(CholeCvsTask task)
        {
            var sc=task.Scene;
            if(sc==null||sc.Case==null||!sc.Case.Loaded||sc.Case.CaseId!="case_001") throw new InvalidOperationException("not the loaded pinned case_001");
            neck=sc.NeckPivot;specimen=sc.GallbladderBody;
            foreach(var part in task.Parts) if(part is ContextOrganClearance cc) foreach(string id in cc.HiddenIds) hidden.Add(id);
            string[] required={"liver","gallbladder","stomach","colon","duodenum","pancreas","portal_vein_and_splenic_vein","cystic_duct","cystic_artery","common_bile_duct","common_hepatic_duct","right_hepatic_artery"};
            foreach(string id in required) if(sc.Case.Find(id)==null) throw new InvalidOperationException("missing case structure: "+id);
            foreach(var s in sc.Case.Structures){
                if(s==null)throw new InvalidOperationException("missing anatomy root");
                if(hidden.Contains(s.Id)){
                    if(s.Critical||Array.IndexOf(ContextOrganClearance.Keep,s.Id)>=0)throw new InvalidOperationException("unexpected hidden protected structure "+s.Id);
                    foreach(var r in s.GetComponentsInChildren<Renderer>(true)){if(r.enabled && r.gameObject.activeInHierarchy)throw new InvalidOperationException("inconsistent hidden context "+s.Id);hiddenRenderers.Add(r); }
                    continue;
                }
                var evidence=new List<Collider>();bool chain=s.IsTube||s==sc.Gallbladder;
                foreach(var c in s.GetComponentsInChildren<Collider>(true)){
                    if(c==null||!c.enabled||c.isTrigger||!c.gameObject.activeInHierarchy)continue;
                    if(chain?c is CapsuleCollider:c is MeshCollider m && m.sharedMesh!=null)evidence.Add(c);
                }
                int expected=chain?(s.IsTube?sc.Config.TubeCapsules:sc.Config.GallbladderCapsules):1;
                if(evidence.Count<expected)throw new InvalidOperationException("missing active #188 colliders: "+s.Id+" ("+evidence.Count+"/"+expected+")");
                rows.Add(new Row{role=s.Id,root=s.transform,evidence=evidence.ToArray(),expected=expected});
                int n=0;
                foreach(var f in s.GetComponentsInChildren<MeshFilter>(true)){
                    // Originals bear CaseLoader's MeshCollider even where CholeScene disabled it in favour of capsules.
                    var c=f.GetComponent<MeshCollider>();if(c==null || c.sharedMesh==null)continue;
                    if(!chain && (!c.enabled||c.isTrigger||c.sharedMesh!=f.sharedMesh))throw new InvalidOperationException("missing matching collider: "+s.Id);
                    Add(f,s.Id,false); n++;
                }
                if(n!=1)throw new InvalidOperationException("#188 expected one original mesh surface per structure: "+s.Id+" found "+n);
                permits.Add(s.Id,surfaces[surfaces.Count-1].id);
            }
            Debug.Log("[ContactCompare] world: "+surfaces.Count+" native visible structure meshes, stock hidden context=["+string.Join(",",hidden)+"], metres. No body/room/patch-trigger/tool-proxy obstacles.");
        }
        public int Id(string role){int id;return role!=null&&permits.TryGetValue(role,out id)?id:-1;}
        public string Role(int id){for(int i=0;i<surfaces.Count;i++)if(surfaces[i].id==id)return surfaces[i].role;return "none";}
        int nextSurfaceId=1; // scene-local, positive; runtime Unity instance IDs may be negative
        void Add(MeshFilter f,string role,bool cut,int retainId=0){
            if(f==null||f.sharedMesh==null||!f.sharedMesh.isReadable)throw new InvalidOperationException("unreadable real mesh: "+role);
            var r=f.GetComponent<Renderer>();if(r==null||!r.enabled||!r.gameObject.activeInHierarchy)throw new InvalidOperationException("no drawn structure surface: "+role);
            var t=f.transform; var scale=t.lossyScale;
            if((scale-Vector3.one).sqrMagnitude>1e-9f)throw new InvalidOperationException("unexpected non-unit world mesh scale: "+role);
            var ss=new Surface{mf=f,mesh=f.sharedMesh,renderer=r,role=role,id=retainId!=0?retainId:nextSurfaceId++,scale=scale,previous=Pose(t)};
            ss.field=Build(f.sharedMesh,scale,cut,role,out ss.action); surfaces.Add(ss);snapshot=null;
        }
        static ObstacleMesh Build(Mesh m,Vector3 scale,bool cut,string role,out DemoActionSurface action){
            var vs=m.vertices;var v=new List<NV>(vs.Length);foreach(var x in vs)v.Add(N(Vector3.Scale(x,scale)));
            var tri=new List<int>(m.triangles);
            // Displayed cut meshes consist of the original selected triangles. Close their boundary
            // loops for collision only, so neither the staying tube nor the moving specimen becomes hollow.
            action=role=="gallbladder"||role=="cystic_duct"||role=="cystic_artery" ? new DemoActionSurface(v.ToArray(),tri.ToArray()) : null;
            if(cut)CapLoops(v,tri);
            return new ObstacleMesh(v.ToArray(),tri.ToArray(),true); // explicit fail on invalid/empty topology
        }
        static void CapLoops(List<NV> v,List<int> tri){
            var weld=new Dictionary<NV,int>();var rep=new int[v.Count];for(int i=0;i<v.Count;i++){int j;if(!weld.TryGetValue(v[i],out j)){j=i;weld.Add(v[i],i);}rep[i]=j;}
            var edges=new Dictionary<(int,int),int>();
            for(int i=0;i<tri.Count;i+=3){int a=rep[tri[i]],b=rep[tri[i+1]],c=rep[tri[i+2]];if(a==b||b==c||a==c)continue;Edge(a,b);Edge(b,c);Edge(c,a);}
            void Edge(int a,int b){var k=a<b?(a,b):(b,a);int n;edges.TryGetValue(k,out n);edges[k]=n+1;}
            var adj=new Dictionary<int,List<int>>();void Arc(int a,int b){List<int> n;if(!adj.TryGetValue(a,out n)){n=new List<int>();adj.Add(a,n);}n.Add(b);}
            foreach(var e in edges){if(e.Value==2)continue;if(e.Value!=1)throw new InvalidOperationException("cut mesh has a nonmanifold edge");Arc(e.Key.Item1,e.Key.Item2);Arc(e.Key.Item2,e.Key.Item1);}
            var visited=new HashSet<int>();foreach(int first in adj.Keys){if(visited.Contains(first))continue;var loop=new List<int>();int node=first,prev=-1;do{var nei=adj[node];if(nei.Count!=2||!visited.Add(node))throw new InvalidOperationException("cut boundary is not a simple cycle");loop.Add(node);int next=nei[0]!=prev?nei[0]:nei[1];prev=node;node=next;}while(node!=first);
                if(loop.Count<3)throw new InvalidOperationException("empty cut boundary");NV center=NV.Zero;foreach(int i in loop)center+=v[i];int cap=v.Count;v.Add(center/loop.Count);for(int j=0;j<loop.Count;j++){tri.Add(loop[j]);tri.Add(loop[(j+1)%loop.Count]);tri.Add(cap);}
            }
        }
        // Both halves are registered at their actual current transforms before the next pose solve.
        public void Split(MeshFilter old, MeshFilter stump,string role){
            int i=surfaces.FindIndex(s=>s.mf==old);if(i<0)throw new InvalidOperationException("unrecognized cut mesh: "+role);
            int stayId=surfaces[i].id;surfaces.RemoveAt(i);Add(old,role,true,stayId);Add(stump,role,true);
        }
        public bool Paired(ToolShape shape,ToolPose pose,Permit used,Vector3 mark,out DemoActionSurface.Evidence evidence){
            evidence=new DemoActionSurface.Evidence{Reason="no current permit/visible target"};if(used.PatchRadius<=0||NV.Distance(used.Center,N(mark))>.00005f)return false;
            foreach(var s in surfaces)if(s.id==used.ObstacleId && s.action!=null && s.mf!=null && s.mf.gameObject.activeInHierarchy && s.renderer.enabled && s.mf.sharedMesh==s.mesh)
                return s.action.Paired(shape,pose,Pose(s.mf.transform),N(mark),out evidence);
            return false;
        }
        public bool OwnsMesh(MeshFilter f,string role){foreach(var s in surfaces)if(s.mf==f && s.role==role)return true;return false;}
        public bool SpecimenRemoved;
        public Obstacle[] Snapshot(){
            foreach(var r in hiddenRenderers)if(r!=null && r.enabled && r.gameObject.activeInHierarchy)throw new InvalidOperationException("previously hidden #188 context became visible; restart required");
            foreach(var r in rows){if(r.role=="gallbladder" && SpecimenRemoved)continue;if(r.root==null||!r.root.gameObject.activeInHierarchy)throw new InvalidOperationException("missing anatomy: "+r.role);
                int valid=0;foreach(var c in r.evidence)if(c!=null&&c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy && (!(c is MeshCollider mc)||mc.sharedMesh!=null))valid++;
                if(valid<r.expected)throw new InvalidOperationException("collider unavailable: "+r.role);
            }
            int count=0;for(int i=0;i<surfaces.Count;i++){var s=surfaces[i];if(!Omitted(s))count++;}
            if(count==0)throw new InvalidOperationException("empty obstacle set");
            if(snapshot==null||snapshot.Length!=count)snapshot=new Obstacle[count];int k=0;
            foreach(var s in surfaces){if(Omitted(s))continue;
                if(s.mf==null||s.renderer==null||!s.renderer.enabled||!s.mf.gameObject.activeInHierarchy||s.mf.sharedMesh!=s.mesh||(s.mf.transform.lossyScale-s.scale).sqrMagnitude>1e-10f)throw new InvalidOperationException("visible mesh changed without a registered revision: "+s.role);
                var now=Pose(s.mf.transform); // true rigid arc about the source neck during Turn, translation on extraction
                snapshot[k++]=Retracting && s.mf.transform.IsChildOf(specimen) ? new Obstacle(s.id,s.field,s.previous,now,N(neck)) : new Obstacle(s.id,s.field,s.previous,now);
            }return snapshot;
        }
        bool Omitted(Surface s){return SpecimenRemoved && s.mf!=null && !s.mf.gameObject.activeInHierarchy && (s.role=="gallbladder" || s.mf.name.StartsWith("DemoStump_",StringComparison.Ordinal));}
        public void Commit(){foreach(var s in surfaces)if(s.mf!=null&&!Omitted(s))s.previous=Pose(s.mf.transform);}
    }
}
