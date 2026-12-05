using System;
using Nych.Tissue.Working;
using UnityEngine;
using NV=System.Numerics.Vector3;
namespace Nych.Tissue.Unity
{
    public enum BenchMode { SyntheticLocators, InitIsolatedStockHosts, ObserveExplicitRack }
    [DisallowMultipleComponent, DefaultExecutionOrder(200)]
    public sealed class TissueBench : MonoBehaviour
    {
        public BenchMode mode=BenchMode.SyntheticLocators;
        [Tooltip("Optional feel to clone on entry. No authored asset is modified during Play.")]public TissueFeel initialFeel;
        [Tooltip("Observe mode only. Supply the actual initialized SurgSim.Grasper L/R and SurgSim.Scissors host roots, not Aligned, proxies, or tip markers.")]
        public Transform leftHost,rightHost,scissorsHost;
        public TissueFeel LiveFeel {get;private set;} public TissueSurface Surface {get;private set;} public WorkingInteraction Interaction {get;private set;}
        LoadedRackPort[] ports;IsolatedStockTools stock;BenchView view; readonly NV[] aims=new NV[3];readonly bool[] closed=new bool[3];readonly float[] open={1,1,1};readonly bool[] resetAwaitOpen=new bool[3];readonly Frame[] shown=new Frame[3];readonly bool[] present=new bool[3];
        readonly int[] generations=new int[3]; bool tug; public bool IsReady {get{return ready;}} public bool IsReplaying {get{return tape>=0;}} public bool ToolPresent(int i){return i>=0&&i<3&&present[i];}
        public bool TryCommand(int id,Vector3 solverPoint,bool grip){if(!ready||stock==null||id<0||id>2||!present[id]||resetAwaitOpen[id])return false;aims[id]=RackApi.N(solverPoint);closed[id]=grip;return true;}
        bool ready;int active=2,station=4,tape=-1;float countdown,accumulator,cutGlow;string note,stopReason,latestTug,priorTug;float noteUntil;Vector3 mousePrev;int revision=-1;
        TissueSettings previousSettings;
        void Start(){try{
            if(!RackApi.IsRigid(transform)){Stop("Tissue frame must have positive unit scale through its ancestry.");return;}
            var argv=Environment.GetCommandLineArgs();for(int i=1;i<argv.Length;i++)if(string.Equals(argv[i-1],"-mode",StringComparison.OrdinalIgnoreCase)&&string.Equals(argv[i],"assessed",StringComparison.OrdinalIgnoreCase)){Stop("No assessed mode. Restart the separate training bench.");return;}
            if(RackApi.HostType("Bootstrap")!=null && mode!=BenchMode.ObserveExplicitRack && !RackApi.HasNoBootstrap){Stop("Repo bootstrap is enabled. Restart the Editor with -noBootstrap. No bench was armed.");return;}
            string why;if(!RackApi.SafeRack(out why)){Stop(why);return;}
            if(mode==BenchMode.InitIsolatedStockHosts && (Vector3.Dot(transform.up,Vector3.forward)<.9999f || Vector3.Dot(-transform.forward,Vector3.up)<.9999f)){Stop("Isolated stock fixture needs the menu's +90 degree X frame for the host's fixed world-up roll.");return;}
            var initial=initialFeel!=null?initialFeel:Resources.Load<TissueFeel>("WilliamBalanced");LiveFeel=initial!=null?Instantiate(initial):ScriptableObject.CreateInstance<TissueFeel>();if(initial==null)LiveFeel.Use(TissuePreset.Balanced);LiveFeel.name="William — LIVE feel (Play copy)";
            if(mode==BenchMode.InitIsolatedStockHosts){stock=new IsolatedStockTools(transform);ports=stock.Ports;}
            if(mode==BenchMode.ObserveExplicitRack){ports=new[]{new LoadedRackPort(0,leftHost),new LoadedRackPort(1,rightHost),new LoadedRackPort(2,scissorsHost)};}
            ready=true;Rewind();view=new BenchView(transform,Surface);
        }catch(Exception e){Stop("Bench not armed: "+e.GetBaseException().Message);}}
        void Stop(string why){ready=false;stopReason=why;Debug.LogWarning("[TissueBench] "+why,this);if(Interaction!=null)for(int i=0;i<3;i++)Interaction.Drop(i);}
        void OnDisable(){if(Interaction!=null)for(int i=0;i<3;i++)Interaction.Drop(i);}
        void OnDestroy(){if(view!=null)view.Dispose();if(LiveFeel!=null)Destroy(LiveFeel);}
        void Rewind(){previousSettings=LiveFeel.Settings();Surface=TissueSurface.CreateSheet(previousSettings);Interaction=new WorkingInteraction(Surface);station=4;active=2;tape=-1;tug=false;accumulator=0;cutGlow=0;revision=0;for(int i=0;i<3;i++){aims[i]=LocatorExercise.Home(i);closed[i]=false;open[i]=1;present[i]=false;resetAwaitOpen[i]=stock!=null;if(stock!=null)stock.Drive(i,RackApi.U(aims[i]),false);}Say("Reset: identical 36 × 16 mm sheet and initial poses");}
        public void Profile(TissuePreset p){if(!ready)return;LiveFeel.Use(p);Rewind();}
        public void Replay(){if(!ready||mode!=BenchMode.SyntheticLocators)return;Rewind();tape=0;Say("Fixed 120 Hz locator tape: closing finite lands, then retracting both banks");}
        public void ReplayTug(){if(!ready||mode!=BenchMode.SyntheticLocators)return;Rewind();tape=0;tug=true;Say("A/B tape: identical 10 mm out-of-plane tug on the intact sheet");}
        void Say(string msg){note=msg;noteUntil=Time.unscaledTime+3.5f;}
        static bool Down(KeyCode k){return BenchInput.Down(k);}static int Axis(KeyCode a,KeyCode b){return (BenchInput.Held(b)?1:0)-(BenchInput.Held(a)?1:0);}
        void Update(){if(!ready)return;
            if(RackApi.Recording()){Stop("Native session started; bench disarmed.");return;}
            countdown-=Time.unscaledDeltaTime;if(countdown<=0){countdown=.3f;string why;if(!RackApi.IsRigid(transform)||!RackApi.SafeRack(out why)){Stop("Unsafe scale or native target/task appeared. Restart the isolated bench.");return;}}
            if(Down(KeyCode.R)){Rewind();}if(Down(KeyCode.F1))Profile(TissuePreset.Firm);if(Down(KeyCode.F2))Profile(TissuePreset.Balanced);if(Down(KeyCode.F3))Profile(TissuePreset.Soft);if(Down(KeyCode.P))Replay();if(Down(KeyCode.T))ReplayTug();
            if(mode==BenchMode.ObserveExplicitRack||tape>=0)return;
            if(Down(KeyCode.Alpha1))active=0;if(Down(KeyCode.Alpha2))active=1;if(Down(KeyCode.Alpha3))active=2;
            if(Down(KeyCode.LeftBracket)||Down(KeyCode.RightBracket)){station=Mathf.Clamp(station+(Down(KeyCode.RightBracket)?1:-1),0,Surface.SeamSiteCount-1);aims[active]=Surface.SeamPosition(station);if(active<2)aims[active].X+=(active==0?-.003f:.003f);}
            float dt=Mathf.Min(.05f,Time.unscaledDeltaTime),speed=BenchInput.Held(KeyCode.LeftShift)?.025f:.006f;
            aims[active]+=new NV(Axis(KeyCode.LeftArrow,KeyCode.RightArrow),Axis(KeyCode.DownArrow,KeyCode.UpArrow),Axis(KeyCode.W,KeyCode.S))*speed*dt;
            var mp=BenchInput.Pointer;if(BenchInput.Mouse(1,true))mousePrev=mp;if(BenchInput.Mouse(1,false)){var d=mp-mousePrev;aims[active]+=new NV(d.x,d.y,0)*.000045f;}mousePrev=mp;
            aims[active].Z+=BenchInput.Wheel*.00015f;
            if(Down(KeyCode.Space)||BenchInput.Mouse(0,true)){if(mode==BenchMode.InitIsolatedStockHosts&&!present[active])Say("No verified loaded model — no action");else if(!resetAwaitOpen[active])closed[active]=!closed[active];}
            if(Down(KeyCode.O)){for(int i=0;i<3;i++)closed[i]=false;}
            if(stock!=null)for(int i=0;i<3;i++)stock.Drive(i,RackApi.U(aims[i]),closed[i]);
        }
        bool Changed(){return previousSettings.StretchCompliance!=LiveFeel.stretch||previousSettings.BendCompliance!=LiveFeel.bend||previousSettings.GripCompliance!=LiveFeel.grip||previousSettings.DampingPerSecond!=LiveFeel.damping||previousSettings.Iterations!=LiveFeel.iterations;}
        void LateUpdate(){if(!ready || RackApi.Recording())return;
            if(Changed()){previousSettings=LiveFeel.Settings();Surface.ApplySettings(previousSettings);}
            if(mode==BenchMode.SyntheticLocators){const float h=1f/120;accumulator+=Mathf.Min(Time.unscaledDeltaTime,.067f);int n=0;
                while(accumulator>=h && n++<8){bool finishTug=false;if(tape>=0){if(tug)LocatorExercise.Tug(tape,ref aims[0],ref aims[1],ref aims[2],closed);else LocatorExercise.Cue(tape,ref aims[0],ref aims[1],ref aims[2],closed);active=!tug&&tape<9*LocatorExercise.BiteTicks?2:1;if(++tape>=(tug?LocatorExercise.TugTicks:LocatorExercise.TotalTicks)){tape=-1;finishTug=tug;Say(tug?"Tug held — read the middle marker excursion. F1/F3 + T compares the same load.":"Replay complete — both grips remain live. 1 / 2 then move; O releases.");}}
                    for(int i=0;i<3;i++){open[i]=LocatorExercise.Towards(open[i],closed[i],h);shown[i]=LocatorExercise.At(i,aims[i],open[i],closed[i]);present[i]=true;Interaction.Sample(i,shown[i]);}Surface.Step(h);if(finishTug){priorTug=latestTug;latestTug=LiveFeel.label.Replace("William / ","")+" "+(Surface.SeamPosition(4).Length()*1000).ToString("0.00")+" mm";}accumulator-=h;}
            }else{for(int i=0;i<3;i++){present[i]=ports[i].Read(transform,out shown[i]);if(present[i]){if(resetAwaitOpen[i]){if(shown[i].Open<.999f||shown[i].WantsClosed){Interaction.Drop(i);continue;}resetAwaitOpen[i]=false;}if(generations[i]!=ports[i].Generation){Interaction.Drop(i);generations[i]=ports[i].Generation;}Interaction.Sample(i,shown[i]);}else Interaction.Drop(i);}Surface.Step(Time.unscaledDeltaTime);}
            if(Surface.CutSiteCount!=revision){cutGlow=Time.unscaledTime+.6f;revision=Surface.CutSiteCount;}
            view.Render(Surface);for(int i=0;i<3;i++)view.Tool(i,present[i],shown[i],i==active,i<2&&Interaction.GripVertex(i)>=0,i==2&&Time.unscaledTime<cutGlow);
        }
        void OnGUI(){if(!ready){if(stopReason!=null)GUI.Box(new Rect(10,10,Mathf.Min(620,Screen.width-20),78),"TISSUE BENCH  /  NOT ARMED\n"+stopReason);return;}
            float w=Mathf.Min(700,Screen.width-20);bool narrow=w<540;float top=latestTug==null?104:124;GUI.Box(new Rect(10,10,w,top),GUIContent.none);
            string kind=mode==BenchMode.SyntheticLocators?"SYNTHETIC LOCATORS":mode==BenchMode.InitIsolatedStockHosts?"LOADED-MODEL HOSTS":"READ-ONLY TOOL RACK";
            GUILayout.BeginArea(new Rect(20,14,w-18,top-4));GUILayout.Label(narrow?kind+"   /   UNSCORED TRAINING":"TISSUE TUNING BENCH   /   "+kind+"   •   TRAINING ONLY / UNSCORED");GUILayout.Label(LiveFeel.label+"    |    centre bank gap "+(1000f*NV.Distance(Surface.Position(Surface.BankVertex(4,true)),Surface.Position(Surface.BankVertex(4,false)))).ToString("0.00")+" mm   |   centre travel "+(1000f*NV.Distance(Surface.SeamPosition(4),NV.Zero)).ToString("0.00")+" mm   |   split "+Surface.CutSiteCount+" / "+Surface.SeamSiteCount+" sites");
            GUILayout.Label("L: "+Label(0)+"       R: "+Label(1)+"       scissors: "+Label(2));GUILayout.Label("Paired-edge contact samples: "+Interaction.PairedObservations+"     Accepted topology changes: "+Interaction.AcceptedSites+"     Active: "+RackApi.Names[active]);if(latestTug!=null)GUILayout.Label("Intact tug at same tick — "+(priorTug==null?"":priorTug+"   vs   ")+latestTug);GUILayout.EndArea();
            float h=mode==BenchMode.ObserveExplicitRack?62:98;GUI.Box(new Rect(10,Screen.height-h-10,w,h),GUIContent.none);GUILayout.BeginArea(new Rect(20,Screen.height-h-6,w-20,h-4));
            if(mode==BenchMode.ObserveExplicitRack)GUILayout.Label("Observer only: rack drives tools. Bench never controls or scores the native task.");else{GUILayout.Label(narrow?"1–3 tool  •  arrows / RMB move  •  W/S depth  •  Space jaws":"1 / 2 / 3  tool     Arrows or RMB-drag  move     W / S or wheel  depth     Space / LMB  jaws");GUILayout.Label("[ / ]  snap to seam site ("+station+")      O  open both hands and scissors      Shift  faster");}
            GUILayout.Label("F1  Firm      F2  Balanced / default      F3  Soft      R  same fixture"+(mode==BenchMode.SyntheticLocators?"      P  cut / retract     T  intact tug":""));if(ports!=null&&!present[active])GUILayout.Label(RackApi.Names[active]+": "+ports[active].Reason);else if(Time.unscaledTime<noteUntil)GUILayout.Label(note);GUILayout.EndArea();
        }
        string Label(int i){if(!present[i])return "unbound";if(i==2&&Time.unscaledTime<cutGlow)return "CUT ACCEPTED";return Interaction.Status[i].ToString();}
    }
}
