using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Numerics;
using Nych.ContactCompare;

static class Micro
{
    static readonly Vector3 X=Vector3.UnitX,Y=Vector3.UnitY,Z=Vector3.UnitZ,V0=Vector3.Zero;
    static readonly Quaternion I=Quaternion.Identity;
    static readonly RigidPose Id=RigidPose.Identity;
    static readonly Permit No=Permit.None;
    static readonly ContactSolver S=new ContactSolver();
    static readonly Obstacle[] Empty=new Obstacle[0];
    static int checks,errors;
    static void Check(bool ok,string what){checks++; if(!ok)errors++; Console.WriteLine((ok?"PASS ":"FAIL ")+what);}
    static ToolPose P(float d,float y=0,float jaw=0){return new ToolPose(V0,Quaternion.CreateFromAxisAngle(Y,y),d,jaw);}
    static ToolPose Aim(float x,float z,float j=0){return P((float)Math.Sqrt(x*x+z*z),(float)Math.Atan2(x,z),j);}
    static ToolShape Shape(params Part[] parts){return new ToolShape(parts);}
    static ToolShape Ball(float r=0.001f,bool land=false){return Shape(new Part(V0,V0,r,21,land));}
    static ObstacleMesh Quad(Vector3 c,Vector3 spanA,Vector3 spanB){return new ObstacleMesh(new[]{c-spanA-spanB,c+spanA-spanB,c+spanA+spanB,c-spanA+spanB},new[]{0,1,2,0,2,3},false);}
    static Obstacle[] Static(ObstacleMesh m,int id=7){return new[]{new Obstacle(id,m,Id,Id)};}
    static ObstacleMesh Cube(Vector3 c,float r){var v=new Vector3[8];for(int i=0;i<8;i++)v[i]=c+r*new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1);return new ObstacleMesh(v,new[]{0,2,3,0,3,1,4,5,7,4,7,6,0,1,5,0,5,4,2,6,7,2,7,3,0,4,6,0,6,2,1,3,7,1,7,5},true);}
    static string R(Result r){return string.Format("{0} safe={1} first={2:F5} tip=({3:F2},{4:F2},{5:F2})mm queries={6}",r.Status,r.Safe,r.Fraction,r.Pose.Tip.X*1000,r.Pose.Tip.Y*1000,r.Pose.Tip.Z*1000,r.Queries);}
    static bool Blocks(Result r){return r.Safe && r.Fraction<1;}
    static void Sweeps()
    {
        var ball=Ball();var plate=Static(Quad(.040f*Z,.1f*X,.1f*Y));var a=P(.01f);var b=P(.085f);
        var r=S.Step(ball,a,b,plate,No,.06f);Check(Blocks(r)&&r.Pose.Tip.Z<=.03870f&&r.Pose.Tip.Z>.03860f,"zero-thickness membrane TOI; "+R(r));
        var hole=Hole(.004f,.04f); r=S.Step(ball,a,b,Static(hole),No,.06f);Check(r.Safe&&r.Fraction==1,"actual 8 mm aperture admits 2 mm body; "+R(r));
        r=S.Step(Ball(.0042f),a,b,Static(hole),No,.06f);Check(Blocks(r),"oversized finite radius cannot squeeze through aperture; "+R(r));
        var shaft=Shape(new Part(-.095f*Z,-.02f*Z,.0015f,1),new Part(V0,V0,.0015f,2));
        var shaftFence=Static(Quad(.062f*Z,.004f*Z,.010f*Y));a=P(.11f,-.48f);b=P(.11f,.48f);
        Check(S.Step(shaft,b,b,shaftFence,No,.06f).Safe,"shaft rotation endpoint clear");r=S.Step(shaft,a,b,shaftFence,No,.06f);
        Check(Blocks(r)&&r.PartId==1&&Math.Abs(r.Pose.Insertion-a.Insertion)<.000001f,"pure pivot rotation swept shaft, distal tip misses; "+R(r));
        var jaw=Shape(new Part(.015f*X-.003f*Z,.015f*X+.003f*Z,.0008f,11));var rollFence=Static(Quad(.015f*X+.08f*Z,.002f*X,.004f*Z));
        a=new ToolPose(V0,Quaternion.CreateFromAxisAngle(Z,-.55f),.08f,0);b=new ToolPose(V0,Quaternion.CreateFromAxisAngle(Z,.55f),.08f,0);
        Check(S.Step(jaw,b,b,rollFence,No,.06f).Safe,"pure-roll endpoint clear");r=S.Step(jaw,a,b,rollFence,No,.06f);Check(Blocks(r)&&r.PartId==11&&Vector3.Distance(r.Pose.Tip,a.Tip)<.000001f,"pure axial roll swept eccentric distal land; "+R(r));
        jaw=Shape(new Part(.012f*Z,.016f*Z,.0005f,3,true,V0,Y,1.2f));var jawFence=Static(Quad(.0076f*X+.067f*Z,.002f*Z,.002f*Y));a=P(.056f,0,0);b=P(.056f,0,1);
        Check(S.Step(jaw,b,b,jawFence,No,.065f).Safe,"jaw-open endpoint clear");r=S.Step(jaw,a,b,jawFence,No,.065f);Check(Blocks(r)&&r.Pose.Jaw>0&&r.Pose.Jaw<1,"articulation alone blocks an intervening tiny plate; "+R(r));
        var strip=Shape(new Part(-.08f*Z,V0,.0007f,4));var thin=Static(Quad(.04794f*Z,.00011f*X,.00013f*Y));r=S.Step(strip,P(.1f),P(.1f),thin,No,.016f);
        Check(!r.Safe&&r.Status==ContactStatus.InitialOverlap,"overlap between notional sphere stations caught; "+R(r));
    }
    static ObstacleMesh Hole(float w,float z){var v=new List<Vector3>();var tri=new List<int>();float o=.10f;Action<float,float,float,float> rect=(l,r,b,t)=>{int i=v.Count;v.Add(new Vector3(l,b,z));v.Add(new Vector3(r,b,z));v.Add(new Vector3(r,t,z));v.Add(new Vector3(l,t,z));tri.AddRange(new[]{i,i+1,i+2,i,i+2,i+3});};rect(-o,-w,-o,o);rect(w,o,-o,o);rect(-w,w,-o,-w);rect(-w,w,w,o);return new ObstacleMesh(v.ToArray(),tri.ToArray(),false);}
    static void InvalidAndMoving()
    {
        var s=Ball();var box=Static(Cube(.04f*Z,.012f));var a=P(.04f);var r=S.Step(s,a,P(.07f),box,No,.06f);
        Check(!r.Safe&&r.Status==ContactStatus.InitialInside,"fully embedded with all triangles far away (parity through shared diagonal); "+R(r));
        bool rejected=false;try{new ObstacleMesh(new[]{V0,X,Y},new[]{0,1,2},true);}catch(ArgumentException){rejected=true;}Check(rejected,"cannot silently mark an open mesh closed");
        var plate=Quad(.04f*Z,.03f*Y,.02f*Z);var move=new[]{new Obstacle(9,plate,new RigidPose(-.02f*X,I),new RigidPose(.02f*X,I))};
        r=S.Step(s,a,a,move,No,.016f);Check(!r.Safe&&r.Status==ContactStatus.MovingConflict,"moving thin surface crossed held pose with both endpoints clear; "+R(r));
        var orbital=Quad(.04f*X,.005f*X,.006f*Y);a=Aim(.04f,0);move=new[]{new Obstacle(9,orbital,new RigidPose(V0,Quaternion.CreateFromAxisAngle(Y,-.7f)),new RigidPose(V0,Quaternion.CreateFromAxisAngle(Y,.7f)))};
        r=S.Step(s,a,a,move,No,.016f);Check(!r.Safe&&r.Status==ContactStatus.MovingConflict,"rotating mesh sweeps stationary tool; "+R(r));
        var originPlate=Quad(V0,.002f*X,.004f*Y);
        Quaternion q0=Quaternion.CreateFromAxisAngle(Y,-.8f),q1=Quaternion.CreateFromAxisAngle(Y,.8f);
        var m0=new RigidPose(Vector3.Transform(.04f*X,q0),q0);var m1=new RigidPose(Vector3.Transform(.04f*X,q1),q1);
        move=new[]{new Obstacle(9,originPlate,m0,m1,V0)};
        r=S.Step(s,a,a,move,No,.016f);Check(!r.Safe&&r.Status==ContactStatus.MovingConflict,"external-pivot moving origin arc (straight chord misses); "+R(r));
        r=S.Step(s,a,a,new[]{new Obstacle(9,originPlate,m0,m1)},No,.016f);Check(r.Safe,"distinct linear-origin path is indeed clear");
        a=P(.02f); r=S.Step(s,a,new ToolPose(.001f*X,I,.026f,0),Empty,No,.016f);Check(!r.Safe&&r.Status==ContactStatus.InvalidInput,"moved port rejected instead of floated");
        var plane=Static(Quad(.04f*Z,.10f*Y,.10f*X));r=new ContactSolver(maxQueries:1).Step(s,a,P(.065f),plane,No,.06f);Check(!r.Safe&&r.Status==ContactStatus.QueryLimit,"query saturation explicit and unsafe");
        r=new ContactSolver(maxSplits:1).Step(s,a,P(.065f),plane,No,.06f);Check(!r.Safe&&r.Status==ContactStatus.IterationLimit,"refinement saturation explicit and unsafe");
        r=S.Step(s,a,P(.15f),Empty,No,.9f);Check(r.Safe&&r.RateLimited&&r.Pose.Insertion<.1201f&&r.Pose.Insertion>.119f,"0.9 s stall bounded to 66.67 ms of new motion; "+R(r));
    }
    static void Permissions()
    {
        var lay=Static(Quad(.08f*Z,.02f*X,.02f*Y));var land=Shape(new Part(.0012f*X,.0012f*X,.002f,21,true),new Part(-.0012f*X,-.0012f*X,.001f,22,true));var a=P(.060f);var b=P(.07842f);
        var patch=new Permit(7,.08f*Z,.012f,.0015f);var r=S.Step(land,a,b,lay,patch,.033f);Check(r.Safe&&r.Pose.Tip.Z>.07840f,"named land can use shallow target shell inside patch; "+R(r));
        var sameSide=Shape(new Part(.0012f*X,.0012f*X,.002f,21,true),new Part(.0036f*X,.0036f*X,.001f,22,true));
        r=S.Step(sameSide,a,b,lay,patch,.033f);Check(Blocks(r)&&r.Pose.Tip.Z<.07771f,"two marked lands on same side of target cannot waive shell");
        r=S.Step(Ball(.002f,true),a,b,lay,patch,.033f);Check(Blocks(r)&&r.Pose.Tip.Z<.07771f,"unpaired single land cannot claim target-shell allowance");
        r=S.Step(land,a,P(.093f),lay,patch,.041f);Check(Blocks(r)&&r.Pose.Tip.Z<.07851f,"land center cannot tunnel through permitted target; "+R(r));
        r=S.Step(Ball(.002f,false),a,b,lay,patch,.033f);Check(Blocks(r)&&r.Pose.Tip.Z<.07771f,"shaft remains solid on permitted target; "+R(r));
        r=S.Step(land,a,b,lay,new Permit(71,.08f*Z,.012f,.0015f),.033f);Check(Blocks(r)&&r.Pose.Tip.Z<.07771f,"non-target remains solid on lands");
        r=S.Step(land,a,b,lay,new Permit(7,.05f*X+.08f*Z,.012f,.0015f),.033f);Check(Blocks(r)&&r.Pose.Tip.Z<.07771f,"no global organ exemption outside patch");
        var gapTool=Shape(new Part(.004f*X-.003f*Z,.004f*X+.003f*Z,.00055f,31,true),new Part(-.004f*X-.003f*Z,-.004f*X+.003f*Z,.00055f,32,true));
        var tube=Static(Cube(.075f*Z,.001f));r=S.Step(gapTool,P(.064f),P(.082f),tube,No,.033f);Check(r.Safe&&r.Fraction==1,"opposed lands physically straddle a target in their real gap; "+R(r));
    }
    static void Glance(int hz)
    {
        var ball=Ball(.0015f);var plate=Static(Quad(.08f*Z,.16f*X,.15f*Y));var p=Aim(0,.065f);float peakZ=0,peakStep=0,minDx=1;int slides=0,unsafeCount=0;float endX=0,preReleaseZ=0;int firstRelease=0;
        for(int frame=1;frame<=2*hz;frame++){
            float t=(float)frame/hz,x=t<1? .048f*t :.048f, z=t<=1? .065f+.04f*t : .105f-.085f*(t-1);
            var r=S.Step(ball,p,Aim(x,z),plate,No,1f/hz);if(!r.Safe){unsafeCount++;continue;}
            float dx=r.Pose.Tip.X-p.Tip.X;if(t>.50f&&t<=1)minDx=Math.Min(dx,minDx);if(r.Slid)slides++;
            if(t>1&&r.Pose.Tip.Z<.0770f&&firstRelease==0)firstRelease=frame;
            peakZ=Math.Max(peakZ,r.Pose.Tip.Z);peakStep=Math.Max(peakStep,Vector3.Distance(r.Pose.Tip,p.Tip));p=r.Pose;
            if(frame==hz){endX=p.Tip.X;preReleaseZ=p.Tip.Z;}
        }
        Console.WriteLine("TRACE glance hz={0} max_z_mm={1:F4} end_press_x_mm={2:F3} end_press_z_mm={3:F3} min_dx_during_press_mm={4:F3} peak_step_mm={5:F3} slid_ticks={6} release_tick={7} unavailable={8}",hz,peakZ*1000,endX*1000,preReleaseZ*1000,minDx*1000,peakStep*1000,slides,firstRelease,unsafeCount);
        Check(unsafeCount==0&&peakZ<=.07821f&&endX>.036f&&slides>0&&minDx>0,"glancing contact advances along plate without sticky freeze at "+hz+" Hz");Check(Vector3.Distance(p.Tip,new Vector3(.048f,0,.020f))<.0001f&&firstRelease>0,"release immediately follows clear command and converges at "+hz+" Hz");
    }
    static void PlaybackAndProxy()
    {
        var path=new MotionPath();var shape=Ball(.0015f);var scene=Static(Quad(.08f*Z,.2f*X,.2f*Y));
        var a=P(.060f);var r=S.Step(shape,a,Aim(.028f,.093f),scene,No,.06f,path);bool clear=r.Safe&&path.SegmentCount>=2;ToolPose v;
        for(int i=0;i<=401;i++){clear &= path.TryEvaluate(i/401f,out v) && v.Port==a.Port && v.Tip.Z+.0018f<=.080001f;}
        Check(clear,"402 interpolated multi-leg presentation poses preserve clearance and port");
        r=S.Step(shape,P(.08f),P(.09f),scene,No,.02f,path);Check(!r.Safe&&!path.TryEvaluate(.1f,out v)&&path.SegmentCount==0,"failed tick invalidates previously replayable path");
        float bladeR=(float)Math.Sqrt(.0015*.0015+.0006*.0006);
        // Pinned primitive grasper blade is 3 x 1.2 mm across. Half-diagonal capsule is a real
        // enclosure, not the exact flat box nor a detailed fenestrated jaw. Probe its thin face.
        var blade=Shape(new Part(-.01f*Z,V0,bladeR,4));float y=.0014f;
        var face=Static(Quad(y*Y+.055f*Z,.004f*X,.02f*Z));r=S.Step(blade,P(.06f),P(.06f),face,No,.016f);
        Check(!r.Safe&&y-.0006f>S.Skin,"explicit proxy false block: solid box actually has 0.8 mm clearance, capsule refuses");
        Console.WriteLine("PROXY primitive_blade_mm=3x1.2 cross_section_circumradius_mm={0:F4} max_side_excess_mm={1:F4} axial_cap_excess_mm={0:F4} shaft4mm_axial_cap_excess_mm=2",bladeR*1000,(bladeR-.0006f)*1000);
    }
    static ObstacleMesh Grid(int n,float z)
    {
        var v=new Vector3[(n+1)*(n+1)];var tri=new int[6*n*n];for(int j=0;j<=n;j++)for(int i=0;i<=n;i++)v[j*(n+1)+i]=new Vector3((i/(float)n-.5f)*.16f,(j/(float)n-.5f)*.16f,z);
        for(int j=0;j<n;j++)for(int i=0;i<n;i++){int a=j*(n+1)+i,k=6*(j*n+i);tri[k]=a;tri[k+1]=a+1;tri[k+2]=a+n+2;tri[k+3]=a;tri[k+4]=a+n+2;tri[k+5]=a+n+1;}
        return new ObstacleMesh(v,tri,false);
    }
    static void Bench()
    {
        var mesh=Grid(72,.08f);var scene=Static(mesh);var s=Shape(new Part(-.18f*Z,-.009f*Z,.002f,0),new Part(-.009f*Z,V0,.001f,1,true,-.009f*Z,X,.49f),new Part(-.009f*Z,V0,.001f,2,true,-.009f*Z,X,-.49f));
        var a=P(.068f,0,.9f);var b=Aim(.0018f,.083f,.9f);int N=1000, queries=0,nok=0;
        for(int i=0;i<120;i++)S.Step(s,a,b,scene,No,.016f);
        var sw=new Stopwatch();long before=GC.GetAllocatedBytesForCurrentThread();sw.Start();for(int i=0;i<N;i++){var r=S.Step(s,a,b,scene,No,.016f);queries+=r.Queries;if(r.Safe)nok++;}sw.Stop();long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Console.WriteLine("BENCH managed_cpu_release triangles={0} parts={1} ticks={2} elapsed_ms={3:F1} mean_us={4:F1} mean_bvh_plus_triangle_visits={5:F1} allocations_bytes={6}",mesh.TriangleCount,s.Count,N,sw.Elapsed.TotalMilliseconds,sw.Elapsed.TotalMilliseconds*1000/N,(double)queries/N,bytes);
        Check(bytes==0&&nok==N,"steady-state solve allocation-free; all benchmark contact ticks validated");
    }
    static int Main(){Sweeps();InvalidAndMoving();Permissions();Glance(30);Glance(60);Glance(90);Glance(120);PlaybackAndProxy();Bench();Console.WriteLine("RESULT {0}/{1} checks passed",checks-errors,checks);return errors==0?0:1;}
}
