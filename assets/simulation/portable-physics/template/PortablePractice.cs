using System;
using System.IO;
using Nych.Tissue.Working;
using UnityEngine;
using NVec=System.Numerics.Vector3;

namespace Nych.Tissue.Unity
{
    [DisallowMultipleComponent]
    public sealed class PortablePractice : MonoBehaviour
    {
        public bool Ready {get;private set;}
        public string Failure {get;private set;}
        public TissueSurface Surface {get;private set;}
        public WorkingInteraction Contact {get;private set;}
        public bool Replaying {get{return cue>=0;}}
        public float GapMm {get{return 1000*NVec.Distance(Surface.Position(Surface.BankVertex(4,true)),Surface.Position(Surface.BankVertex(4,false)));}}
        public bool ManualClock {get;set;} // Local Test Runner drives the exact same contact ticks, not a second simulator.
        const float H=1f/120;
        readonly NVec[] aim=new NVec[3];readonly bool[] close=new bool[3];readonly float[] open=new float[3];readonly Frame[] frames=new Frame[3];
        PracticeRig rig; BenchView view; Camera lens; TissueFeel preset; TissuePreset profile=TissuePreset.Balanced;
        int active=2,site=4,cue=-1;bool tug,gallery,overlay;float debt;string notice="Checking instrument hashes and importing four full GLBs…";
        async void Start()
        {
            var stop=destroyCancellationToken;PracticeRig loading=null;
            try {
                if(Application.unityVersion!="6000.3.30f1")throw new InvalidOperationException("Use Unity 6000.3.30f1 for this release.");
                if(!RackApi.IsRigid(transform)||FindObjectsByType<PortablePractice>(FindObjectsInactive.Include,FindObjectsSortMode.None).Length!=1)throw new InvalidOperationException("Expected exactly one unit-scale scratch host.");
                foreach(var arg in Environment.GetCommandLineArgs())if(string.Equals(arg,"assessed",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Practice only; assessed mode is refused.");
                MakeView();loading=new PracticeRig(transform);
                string root=Path.GetFullPath(Path.Combine(Application.dataPath,"../PracticeData/instruments"));
                await loading.Load(root,stop);stop.ThrowIfCancellationRequested();rig=loading;loading=null;
                preset=Resources.Load<TissueFeel>("WilliamBalanced");if(preset==null)throw new InvalidDataException("Missing WilliamBalanced preset.");
                ResetSheet();view=new BenchView(transform,Surface);Ready=true;SyncView();notice="Ready. G = grasp and tug; O = release; P = nine bites and retract.";
            }catch(OperationCanceledException)when(stop.IsCancellationRequested){}catch(Exception ex){if(this!=null)Fail(ex.GetBaseException().Message);}finally{if(loading!=null)loading.Dispose();}
        }
        void MakeView()
        {
            var c=new GameObject("Practice inspection camera");c.transform.SetParent(transform,false);c.tag="MainCamera";lens=c.AddComponent<Camera>();
            lens.orthographic=true;lens.nearClipPlane=.0004f;lens.farClipPlane=1.2f;lens.clearFlags=CameraClearFlags.SolidColor;lens.backgroundColor=new Color(.045f,.063f,.082f);CameraPose();
            var l=new GameObject("Practice key light");l.transform.SetParent(transform,false);l.transform.localRotation=Quaternion.Euler(26,-25,0);var light=l.AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.05f;
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.63f,.65f,.67f);
        }
        void CameraPose(){lens.orthographicSize=gallery?.038f:.025f;lens.transform.localPosition=gallery?new Vector3(.004f,-.012f,-.09f):new Vector3(.005f,.008f,-.064f);var target=gallery?new Vector3(0,-.02f,0):Vector3.zero;lens.transform.localRotation=Quaternion.LookRotation(target-lens.transform.localPosition,Vector3.up);}
        void Fail(string s){Ready=false;Failure=s;notice="NOT ARMED — "+s;if(Contact!=null)for(int i=0;i<3;i++)Contact.Drop(i);if(rig!=null){rig.Dispose();rig=null;}Debug.LogError("[Dextra practice] "+notice,this);}
        void OnDestroy(){if(view!=null)view.Dispose();if(rig!=null)rig.Dispose();}
        void OnDisable(){if(Contact!=null)for(int i=0;i<3;i++)Contact.Drop(i);for(int i=0;i<3;i++)close[i]=false;cue=-1;}
        public void ResetSheet(){if(rig==null)return;if(gallery)ToggleGallery();Surface=TissueSurface.CreateSheet(profile==TissuePreset.Balanced?preset.Settings():TissueSettings.FromPreset(profile));Contact=new WorkingInteraction(Surface);site=4;active=2;cue=-1;debt=0;
            for(int i=0;i<3;i++){aim[i]=LocatorExercise.Home(i);open[i]=1;close[i]=false;frames[i]=rig.Place(i,aim[i],1,false);Contact.Sample(i,frames[i]);}
            notice="Intact fixture restored.";}
        public void BeginDemo(bool intactTug){if(!Ready)return;ResetSheet();tug=intactTug;cue=0;notice=tug?"Grasper closes on the intact sheet and pulls it out of plane.":"Nine real closing-blade bites, then two hands retract opposite banks.";}
        public void ReleaseAll(){cue=-1;for(int i=0;i<3;i++)close[i]=false;notice="Hands opening. A cut persists until R.";}
        public void Command(int tool,Vector3 target,bool closing){if(!Ready||gallery||tool<0||tool>2)return;cue=-1;aim[tool]=RackApi.N(target);close[tool]=closing;}
        void ToggleGallery(){ReleaseAll();gallery=!gallery;rig.SetGallery(gallery);if(Contact!=null)for(int i=0;i<3;i++)Contact.Drop(i);CameraPose();notice=gallery?"Left: rigid hook. Right: clip applier. Visual inspection only; V returns to practice.":"Back at practice; hands open.";}
        public void Tick(){if(!Ready||gallery)return;
            if(cue>=0){if(tug)LocatorExercise.Tug(cue,ref aim[0],ref aim[1],ref aim[2],close);else LocatorExercise.Cue(cue,ref aim[0],ref aim[1],ref aim[2],close);active=tug||cue>=9*LocatorExercise.BiteTicks?1:2;if(++cue>=(tug?LocatorExercise.TugTicks:LocatorExercise.TotalTicks)){cue=-1;notice="Input sequence complete. Inspect grips and split count; press O to release.";}}
            for(int i=0;i<3;i++){open[i]=Mathf.MoveTowards(open[i],close[i]?0:1,8*H);frames[i]=rig.Place(i,aim[i],open[i],close[i]);Contact.Sample(i,frames[i]);}Surface.Step(H);
        }
        static bool Key(KeyCode k){return BenchInput.Down(k);}static int Axis(KeyCode a,KeyCode b){return (BenchInput.Held(b)?1:0)-(BenchInput.Held(a)?1:0);}
        void Update(){if(!Ready||ManualClock)return;try{
            if(Key(KeyCode.V))ToggleGallery();if(gallery){rig.DisplayClip(.5f+.5f*Mathf.Sin(Time.unscaledTime*2));return;}
            if(Key(KeyCode.P))BeginDemo(false);if(Key(KeyCode.G))BeginDemo(true);if(Key(KeyCode.R))ResetSheet();if(Key(KeyCode.O))ReleaseAll();if(Key(KeyCode.H))overlay=!overlay;
            if(Key(KeyCode.F1)||Key(KeyCode.F2)||Key(KeyCode.F3)){profile=Key(KeyCode.F1)?TissuePreset.Firm:Key(KeyCode.F3)?TissuePreset.Soft:TissuePreset.Balanced;ResetSheet();}
            if(cue<0){if(Key(KeyCode.Alpha1))active=0;if(Key(KeyCode.Alpha2))active=1;if(Key(KeyCode.Alpha3))active=2;
                if(Key(KeyCode.LeftBracket)||Key(KeyCode.RightBracket)){site=Mathf.Clamp(site+(Key(KeyCode.RightBracket)?1:-1),0,8);aim[active]=Surface.SeamPosition(site);if(active<2)aim[active].X+=active==0?-.003f:.003f;}
                float d=Mathf.Min(.05f,Time.unscaledDeltaTime)*(BenchInput.Held(KeyCode.LeftShift)?.025f:.006f);
                aim[active]+=new NVec(Axis(KeyCode.LeftArrow,KeyCode.RightArrow),Axis(KeyCode.DownArrow,KeyCode.UpArrow),Axis(KeyCode.W,KeyCode.S))*d;
                if(Key(KeyCode.Space))close[active]=!close[active];}
            debt=Mathf.Min(debt+Time.unscaledDeltaTime,H*8);while(debt+1e-8f>=H){Tick();debt=Mathf.Max(0,debt-H);}SyncView();
        }catch(Exception e){Fail(e.GetBaseException().Message);}}
        void SyncView(){if(view==null)return;view.Render(Surface);for(int i=0;i<3;i++)view.Tool(i,overlay,frames[i],i==active,i<2&&Contact.GripVertex(i)>=0,i==2&&Contact.Status[i]==ContactReadout.CutAccepted);}
        void OnGUI(){float w=Mathf.Min(780,Screen.width-16);GUILayout.BeginArea(new Rect(8,8,w,105),GUI.skin.box);GUILayout.Label("DEXTRA  /  SYNTHETIC PRACTICE   •   UNSCORED");
            if(Ready)GUILayout.Label(gallery?"INSPECTION  /  hook + clip applier (tissue input paused)":"FULL MODELS   |   grips "+Surface.GripCount+"/2   |   split "+Surface.CutSiteCount+"/9   |   centre gap "+GapMm.ToString("0.00")+" mm   |   "+profile);
            GUILayout.Label(notice);GUILayout.EndArea();if(!Ready)return;
            GUILayout.BeginArea(new Rect(8,Screen.height-64,w,56),GUI.skin.box);GUILayout.Label(gallery?"V  back to working instruments":"G  grasp + tug     O  release     P  cut + retract     R  reset     H  contact outlines     V  inspect");if(!gallery)GUILayout.Label("1 / 2 / 3  select     Arrows  move     W / S  depth     Space  jaws     [ / ]  seam site     Active: "+PracticeRig.Ids[active]);GUILayout.EndArea();}
    }
}
