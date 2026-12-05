using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using GLTFast;
using Nych.Tissue.Working;
using SurgSim;
using UnityEngine;

namespace Nych.Tissue.Unity
{
    // Scratch project only. No native ToolModelLoader, rack, bootstrap, clinical target or session.
    // Input cues move a rigid host. All returned frames come from GLB jaw Transforms, never cue math.
    internal sealed class PracticeRig : IDisposable
    {
        internal static readonly string[] Ids = {"grasper_L", "grasper_R", "scissors", "hook", "clip_applier"};
        static readonly string[] Families = {"grasper", "scissors", "hook", "clip_applier"};
        readonly List<GltfImport> imports = new List<GltfImport>();
        readonly Transform parent;
        readonly Transform[] hosts = new Transform[5], left = new Transform[3], right = new Transform[3];
        readonly ToolModel[] models = new ToolModel[5];
        readonly ToolSpec[] certifiedSpec=new ToolSpec[3]; readonly string[] certifiedPath=new string[3];
        readonly Transform[] modelRoots=new Transform[3]; readonly Renderer[][] jawRenderers=new Renderer[6][];
        readonly Vector3[] closedWorkOffset = new Vector3[3];
        static readonly Quaternion Shaft = Quaternion.Euler(-90,0,0);
        GameObject staging;
        public PracticeRig(Transform frame) { parent=frame; }

        public async Task Load(string root,CancellationToken stop)
        {
            staging=new GameObject("Hydrated instrument mounts");staging.transform.SetParent(parent,false);staging.SetActive(false);
            // Verify the entire bounded runtime selection, including declared frame/reference sidecars, before any import.
            var approved=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            foreach(var f in ModelPins.Files) approved[f.Key]=DataGate.Verified(Path.Combine(root,f.Key),f.Value);
            foreach(string family in Families)
            {
                stop.ThrowIfCancellationRequested();
                var spec=ToolSpec.Load(Path.Combine(root,family,"tool.json"),new List<string>(),out string error);
                if(spec==null || error!=null) throw new InvalidDataException(error??"No tool spec");
                string key=family+"/"+Path.GetFileName(spec.VisualPath);
                if(!approved.TryGetValue(key,out var bytes)) throw new InvalidDataException("Unpinned model: "+key);
                var import=new GltfImport(); imports.Add(import);
                if(!await import.Load(bytes,cancellationToken:stop)) throw new InvalidDataException("GLB import failed: "+key);
                foreach(string id in spec.ToolIds)
                {
                    stop.ThrowIfCancellationRequested();int i=Array.IndexOf(Ids,id);
                    if(i<0||hosts[i]!=null) throw new InvalidDataException("Unknown/duplicate host: "+id);
                    var host=Child(id,staging.transform);hosts[i]=host;var node=Child("Model_"+id,host);
                    var aligned=Child(ToolModel.ContentName,node);var model=node.gameObject.AddComponent<ToolModel>();models[i]=model;
                    if(!await import.InstantiateMainSceneAsync(aligned,cancellationToken:stop)) throw new InvalidDataException("GLB instantiation failed: "+id);
                    stop.ThrowIfCancellationRequested();var warnings=new List<string>();error=model.Build(spec,id,aligned,warnings);
                    if(error!=null || warnings.Count!=0) throw new InvalidDataException(id+": "+(error??string.Join("; ",warnings)));
                    model.AttachTo(host);model.SetJaw(0);
                    if(!RackApi.IsRigid(model.TipNode)||model.TipNode==null||model.TipLocal.sqrMagnitude>4e-10f||model.Triangles<=0) throw new InvalidDataException("Tip/mesh check: "+id);
                    if(i<3) BindWorking(i,family,host,model);
                    else {host.localRotation=Shaft;host.localPosition=new Vector3(i==3?-.008f:.008f,.002f,0);host.gameObject.SetActive(false);}
                }
            }
            for(int i=0;i<5;i++)if(hosts[i]==null)throw new InvalidDataException("Missing host: "+Ids[i]);
            staging.SetActive(true);
        }
        static Transform Child(string name,Transform p){var t=new GameObject(name).transform;t.SetParent(p,false);return t;}
        void BindWorking(int i,string family,Transform host,ToolModel m)
        {
            var l=left[i]=m.FindNode(family+"_jaw_left",out _);var r=right[i]=m.FindNode(family+"_jaw_right",out _);
            var root=m.FindNode(family+"_root",out _);bool cut=i==2;var hinge=new Vector3(0,0,.330f);
            float angle=cut?-22f:25f;
            if(l==null || r==null || root==null || m.JawCount!=2 || m.JawNode(0)!=l || m.JawNode(1)!=r || l.parent!=root || r.parent!=root || m.TipNode.parent!=root ||
                !RackApi.IsRigid(l)||!RackApi.IsRigid(r)||(l.localPosition-hinge).sqrMagnitude>1e-10f||(r.localPosition-hinge).sqrMagnitude>1e-10f ||
                (m.TipNode.localPosition-new Vector3(0,0,.3532f)).sqrMagnitude>1e-10f || Quaternion.Angle(host.rotation,root.rotation)>.03f ||
                Mathf.Abs(m.JawAngleDeg(0,1)-angle)>.01f || Mathf.Abs(m.JawAngleDeg(1,1)+angle)>.01f)
                throw new InvalidDataException("Incompatible live jaw or fixed mount: "+Ids[i]);
            var lm=l.Find(cut?"scissors_cutting_point":"left_contact_ref");var rm=r.Find(cut?"scissors_opposing_edge_point":"right_contact_ref");
            var nose=new Vector3(0,0,.0224f);
            if(lm==null||rm==null||(lm.localPosition-(cut?RackApi.U(Lands.LeftMarker):nose)).sqrMagnitude>1e-12f||(rm.localPosition-(cut?RackApi.U(Lands.RightMarker):nose)).sqrMagnitude>1e-12f)
                throw new InvalidDataException("Moving working markers not calibrated: "+Ids[i]);
            certifiedSpec[i]=m.Spec;certifiedPath[i]=m.Spec.VisualPath;modelRoots[i]=root;
            jawRenderers[i*2]=l.GetComponentsInChildren<Renderer>(true);jawRenderers[i*2+1]=r.GetComponentsInChildren<Renderer>(true);
            closedWorkOffset[i]=host.InverseTransformPoint((lm.position+rm.position)*.5f);
        }
        public void SetGallery(bool show){for(int i=0;i<hosts.Length;i++)hosts[i].gameObject.SetActive(i<3?!show:show);}
        public void DisplayClip(float amount){models[4].SetJaw(amount);}
        static bool Visible(Renderer[] set){foreach(var r in set)if(r!=null&&r.enabled&&r.gameObject.activeInHierarchy)return true;return false;}
        public Frame Place(int i,System.Numerics.Vector3 aim,float open,bool close)
        {
            var h=hosts[i];var m=models[i];if(h==null||!h.gameObject.activeInHierarchy||m==null||!m.isActiveAndEnabled||m.transform.parent!=h||!ReferenceEquals(m.Spec,certifiedSpec[i])||m.Spec.VisualPath!=certifiedPath[i]||left[i]==null||right[i]==null||modelRoots[i]==null||!modelRoots[i].IsChildOf(m.Content)||m.Content.parent!=m.transform||m.TipNode==null||m.TipNode.parent!=modelRoots[i]||m.TipLocal.sqrMagnitude>4e-10f||left[i].parent!=modelRoots[i]||right[i].parent!=modelRoots[i]||!Visible(jawRenderers[2*i])||!Visible(jawRenderers[2*i+1])||!RackApi.IsRigid(left[i])||!RackApi.IsRigid(right[i]))throw new InvalidOperationException("Working model detached");
            h.localRotation=Shaft;h.localPosition=RackApi.U(aim)-Shaft*closedWorkOffset[i];m.SetJaw(open);
            return new Frame(RackApi.Pose(parent,left[i]),RackApi.Pose(parent,right[i]),m.JawOpen,close);
        }
        public void Dispose(){if(staging!=null){staging.SetActive(false);UnityEngine.Object.Destroy(staging);}foreach(var e in imports)e.Dispose();imports.Clear();}
    }
}
