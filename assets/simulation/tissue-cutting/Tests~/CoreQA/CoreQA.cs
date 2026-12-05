using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Nych.Tissue;

partial class CoreQA
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly List<string> Notes = new List<string>();
    static int gates;
    static void A(bool ok, string name) { if(!ok) throw new Exception(name); ++gates; }
    static void Throws(Action fn, string name) { try { fn(); } catch(ArgumentException) { ++gates; return; } throw new Exception(name); }
    static void Log(string format, params object[] args) { string line=string.Format(Inv,format,args); Notes.Add(line); Console.WriteLine(line); }
    static int Main(string[] args)
    {
        try {
            CultureInfo.CurrentCulture=Inv;
            Oracle(args[0],args.Length>1?args[1]:""); Import(); Contact(); GripAndTime(); Fracture(false); Fracture(true); Bench(args.Length>1?args[1]:""); Performance();
            Log("PASS: {0} assertions including public surface and isolated upstream-reference checks; CPU only, no Unity Play Mode.", gates);
            if(args.Length>1 && args[1].Length>0) File.WriteAllLines(Path.Combine(args[1],"core-qa.txt"),Notes);
            return 0;
        } catch(Exception e) { Console.Error.WriteLine("FAIL: "+e); return 1; }
    }
    static void Frames(TissueSurface s,int frames) { for(int i=0;i<frames;++i)s.Step(1f/60); }
    static Vector3[] Positions(TissueSurface s) { return Enumerable.Range(0,s.VertexCount).Select(s.Position).ToArray(); }
    static int[] Indices(TissueSurface s) { return Enumerable.Range(0,3*s.TriangleCount).Select(s.Index).ToArray(); }
    static void Finite(TissueSurface s)
    {
        for(int i=0;i<s.VertexCount;++i){var p=s.Position(i); A(float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)&&p.Length()<4,"finite bounded particle");}
    }
    // Independent index-buffer connectivity/edges/area: no use of solver-internal data.
    static int Root(int[] p,int n){while(p[n]!=n){p[n]=p[p[n]];n=p[n];}return n;}
    static int Components(TissueSurface s)
    {
        var p=Enumerable.Range(0,s.VertexCount).ToArray();
        for(int c=0;c<3*s.TriangleCount;c+=3){int a=s.Index(c);p[Root(p,a)]=Root(p,s.Index(c+1));p[Root(p,a)]=Root(p,s.Index(c+2));}
        return Enumerable.Range(0,s.VertexCount).Select(i=>Root(p,i)).Distinct().Count();
    }
    static Dictionary<long,int> Edges(TissueSurface s)
    {
        var result=new Dictionary<long,int>();
        for(int t=0;t<s.TriangleCount;t++) for(int j=0;j<3;j++){
            int a=s.Index(3*t+j),b=s.Index(3*t+(j+1)%3);long key=((long)Math.Min(a,b)<<32)|(uint)Math.Max(a,b);int n;result.TryGetValue(key,out n);result[key]=n+1;
        }return result;
    }
    static double Area(TissueSurface s)
    {
        double total=0; for(int c=0;c<s.TriangleCount*3;c+=3) {
            Vector3 a=s.Position(s.Index(c)), b=s.Position(s.Index(c+1)), d=s.Position(s.Index(c+2)); total+=.5*Vector3.Cross(b-a,d-a).Length();}
        return total;
    }
    static double Mass(TissueSurface s){return Enumerable.Range(0,s.VertexCount).Sum(i=>(double)s.MassKg(i));}
    static double MaxDrift(TissueSurface s,IEnumerable<int> ids) {return ids.Max(i=>(double)Vector3.Distance(s.Position(i),s.RestPosition(i)));}
    static bool Cut(TissueSurface s,int site)
    {
        Vector3 p=s.SeamPosition(site), prev=new Vector3(.00012f,.0009f,0), now=new Vector3(.00012f,.00015f,0);
        return s.TryCut(site,.25f,.02f,p-prev,p+prev,p-now,p+now,.0007f);
    }
    static void Import()
    {
        Vector3[] p={Vector3.Zero,new Vector3(.01f,0,0),new Vector3(0,.01f,0),new Vector3(.01f,.01f,0)};int[] tris={0,1,2,2,1,3};
        var raw=TissueSurface.FromTriangles(p,tris,new[]{0});A(raw.SeamSiteCount==0&&raw.TriangleCount==2&&raw.IsPinned(0)&&raw.StretchConstraintCount==5&&raw.BendConstraintCount==1,"raw import counts");
        var bank=TissueSurface.FromBankedTriangles(p,tris,null,new[]{false,true},new[]{1,2});
        p[0]=Vector3.One;tris[0]=3; A(raw.Position(0)==Vector3.Zero&&raw.Index(0)==0,"defensive copy"); p[0]=Vector3.Zero;tris[0]=0;
        A(Cut(bank,1)&&Components(bank)==1&&Cut(bank,0)&&Components(bank)==2,"explicit custom seam behaves exactly as fixture");
        Throws(()=>TissueSurface.FromTriangles(p,new[]{0,1,1},null),"degenerate");
        Throws(()=>TissueSurface.FromTriangles(p,new[]{0,1,8},null),"index overrun");
        Throws(()=>TissueSurface.FromTriangles(p,new[]{0,1,2},null),"unused vertex");
        Throws(()=>TissueSurface.FromTriangles(p,new[]{0,1,2,1,2,3},null),"inconsistent winding");
        Throws(()=>TissueSurface.FromTriangles(p,new[]{0,1,2,2,1,0},null),"duplicate reversed face");
        Throws(()=>TissueSurface.FromTriangles(new[]{p[0],p[1],p[2],new Vector3(-.01f,0,0),new Vector3(0,-.01f,0)},new[]{0,1,2,0,3,4},null),"nonmanifold bow tie");
        Throws(()=>TissueSurface.FromTriangles(new[]{p[0],p[1],p[2],p[3],new Vector3(0,0,.01f)},new[]{0,1,2,1,0,3,0,1,4},null),"nonmanifold edge");
        Throws(()=>TissueSurface.FromTriangles(new[]{p[0],p[1],new Vector3(float.NaN,0,0)},new[]{0,1,2},null),"nonfinite input");
        Throws(()=>TissueSurface.FromTriangles(new[]{p[0],p[1],new Vector3(3,0,.01f)},new[]{0,1,2},null),"meter bounds");
        Throws(()=>TissueSurface.FromTriangles(new[]{p[0],p[1],new Vector3(.003f,1e-9f,0)},new[]{0,1,2},null),"ill-conditioned triangle");
        Throws(()=>TissueSurface.FromTriangles(p,tris,new[]{-1}),"pin index");
        Throws(()=>TissueSurface.FromBankedTriangles(p,tris,null,new[]{false,true},new[]{1}),"incomplete seam");
        Throws(()=>TissueSurface.FromBankedTriangles(p,tris,new[]{1},new[]{false,true},new[]{1,2}),"seam pin");
        Throws(()=>TissueSurface.FromBankedTriangles(p,tris,null,new[]{false,true},new[]{1,1}),"duplicate site");
        Throws(()=>raw.Position(raw.VertexCount),"inactive vertex bounds");Throws(()=>raw.Index(-1),"read bounds");
        Throws(()=>raw.ApplySettings(new TissueSettings{DampingPerSecond=float.NaN}),"bad tuning");Throws(()=>raw.ApplySettings(new TissueSettings{Iterations=17}),"invalid iteration budget");
        Throws(()=>raw.ApplySettings(new TissueSettings{GripCompliance=2.01f}),"out of range grip");Throws(()=>raw.ApplySettings(null),"null settings");
        Log("import: cloned indexed surface and custom authored bank seam; invalid inputs rejected, no Unity dependencies");
    }
    static void Contact()
    {
        var s=TissueSurface.CreateTube();var p=s.SeamPosition(3);Vector3 d=new Vector3(.00013f,0,0),e=d*5,far=new Vector3(0,0,.006f);int[] before=Indices(s);
        A(!s.TryCut(3,1,.9f,p-e,p+e,p-d,p+d,.0007f),"open gate");
        A(!s.TryCut(3,.1f,.2f,p-e,p+e,p-d,p+d,.0007f),"opening gate");
        A(!s.TryCut(3,.1f,.1f,p-e,p+e,p-d,p+d,.0007f),"idle jaw gate");
        A(!s.TryCut(3,.2f,.1f,p-d,p+d,p-d,p+d,.0007f),"stationary lands");
        A(!s.TryCut(3,.2f,.1f,p-d+far,p+d+far,p-d,p+d,.0007f),"rigid translation not closing");
        A(!s.TryCut(3,.2f,.1f,p-d,p+d,p-e,p+e,.0007f),"separating geometry despite signal");
        A(!s.TryCut(3,.2f,.1f,p-e+far,p+e+far,p-d+far,p+d+far,.0007f),"both far");
        A(!s.TryCut(3,.2f,.1f,p-e,p+e+far,p-d,p+d+far,.0007f),"one-land or tip-only hit");
        A(!s.TryCut(3,.2f,.1f,p-e,p+e,p+d,p+2*d,.0007f),"same-side apparent contacts");
        A(!s.TryCut(3,.2f,.1f,p-e,p+e,p-d,p+d,.01f),"unbounded contact tolerance");
        A(!s.TryCut(3,.2f,.1f,p-e,p+e,p-d,p+d,float.NaN),"nonfinite tolerance");
        A(!s.TryCut(3,.2f,float.NaN,p-e,p+e,p-d,p+d,.0007f),"nonfinite jaw");
        A(!s.TryCut(3,.2f,.1f,new Vector3(float.PositiveInfinity,0,0),p+e,p-d,p+d,.0007f),"nonfinite witness");
        A(!s.TryCut(-1,.2f,.1f,p-e,p+e,p-d,p+d,.0007f),"bad site");
        A(s.TopologyVersion==0 && s.CutSiteCount==0 && before.SequenceEqual(Indices(s)),"rejected contacts never change topology");
        A(Cut(s,3)&&!Cut(s,3)&&s.TopologyVersion==1,"positive contact accepted once");
        Log("contact: 14 negative controls preserve the original indices; valid paired closing site accepted once");
    }
    static void GripAndTime()
    {
        var s=TissueSurface.CreateSheet();int id=s.VertexCount-1,near=id-1;var p=s.Position(id);
        A(!s.TryAttach(2,id,p)&&!s.TryAttach(0,0,s.Position(0))&&!s.TryAttach(0,9999,p),"invalid hand/pin/id");
        A(!s.TryAttach(0,id,p+Vector3.One),"remote grip");
        A(s.TryAttach(0,id,p+new Vector3(.0003f,0,0))&&!s.TryAttach(1,id,p)&&!s.TryAttach(0,id,p),"capture/owner exclusivity");
        A(s.TryAttach(1,near,s.Position(near))&&s.GripCount==2,"two independent hands");
        Frames(s,5);A(MaxDrift(s,Enumerable.Range(0,s.VertexCount))<1e-7,"offset capture has no snap");
        s.MoveGrip(0,new Vector3(float.NaN,0,0));s.MoveGrip(-2,Vector3.One);s.Release(20);s.Release(1);s.Release(1);A(s.GripCount==1,"safe moves/releases");
        s.ApplySettings(TissueSettings.FromPreset(TissuePreset.Balanced));A(s.GripCount==1&&s.TopologyVersion==0,"live tuning keeps active binding");
        s.MoveGrip(0,p+new Vector3(.004f,0,.003f));Frames(s,24);A(Vector3.Distance(s.Position(near),s.RestPosition(near))>.0003,"neighbours retract under pull");s.Release(0);
        s.Step(0);s.Step(float.NaN);s.Step(-1);s.Step(float.PositiveInfinity);A(s.LastSubsteps==0,"invalid dt no-op");
        s.Step(1);A(s.LastSubsteps==TissueSurface.MaxSubstepsPerCall && s.DroppedSeconds>.96,"hitch discarded");Finite(s);
        var a=TissueSurface.CreateTube();var b=TissueSurface.CreateTube();id=a.VertexCount-1;var t=a.Position(id);
        foreach(var x in new[]{a,b}){x.TryAttach(0,id,t);x.MoveGrip(0,t+new Vector3(.003f,0,0));}
        for(int i=0;i<60;++i)a.Step(1f/60);for(int i=0;i<120;++i)b.Step(1f/120);
        double diff=Enumerable.Range(0,a.VertexCount).Max(i=>(double)Vector3.Distance(a.Position(i),b.Position(i)));
        A(a.TotalSubsteps==240&&b.TotalSubsteps==240&&diff<1e-7,"fixed step frame partition invariant");
        var h=TissueSurface.CreateSheet();for(int i=0;i<3;++i)h.Step(1f/960);A(h.TotalSubsteps==0,"fractional accumulator waits");h.Step(1f/960);A(h.TotalSubsteps==1,"fractional accumulator advances");
        // Worst allowed synthetic controls: repeated large handle jumps, bursty frame times, releases/rebinds.
        a.ApplySettings(new TissueSettings {StretchCompliance=0,BendCompliance=0,GripCompliance=0,DampingPerSecond=0,Iterations=16});
        for(int i=0;i<150;++i){a.MoveGrip(0,t+new Vector3(0,(i%2==0?1:-1)*.2f,.05f));a.Step(i%3==0?.8f:1f/700);A(a.LastSubsteps<=8,"bounded hitch budget");}Finite(a);A(Enumerable.Range(0,a.VertexCount).Where(a.IsPinned).All(i=>a.Position(i)==a.RestPosition(i)),"pins exactly stationary under stress");
        Log("time/handles: 60 vs 120 Hz = {0} fixed steps, max coordinate difference {1:E3} m; 1s hitch accepted {2} steps, dropped {3:F6} s",b.TotalSubsteps,diff,s.LastSubsteps,s.DroppedSeconds);
    }
    static void Fracture(bool tube)
    {
        var s=tube?TissueSurface.CreateTube():TissueSurface.CreateSheet();string fixture=tube?"tube":"sheet";int n=s.VertexCount,f=s.TriangleCount,sites=s.SeamSiteCount;
        var initial=Positions(s);var tris=Indices(s);double mass=Mass(s),area=Area(s);int oldEdges=s.StretchConstraintCount,oldHinges=s.BendConstraintCount;
        A(n==(tube?208:117)&&f==(tube?384:192)&&sites==(tube?16:9),"fixture dimensions");
        A(Components(s)==1,"welded before contact");Frames(s,30);A(MaxDrift(s,Enumerable.Range(0,n))<1e-7,"unloaded rest");
        for(int i=0;i<sites;++i)A(s.BankVertex(i,false)==s.BankVertex(i,true),"seam shared before contact");
        // Contiguous local incision, not a cut-everything trigger.
        for(int i=0;i<3;++i)A(Cut(s,i),"partial qualified site");
        A(s.CutSiteCount==3 && s.VertexCount==n+3 && Components(s)==1 && s.TriangleCount==f,"partial incision connected");
        A(Math.Abs(Area(s)-area)<1e-10&&Math.Abs(Mass(s)-mass)<1e-9,"unloaded split conserves area/mass");
        for(int i=0;i<sites;++i)A((s.BankVertex(i,false)!=s.BankVertex(i,true))==(i<3),"only requested sites split");
        int lip=s.BankVertex(1,true),other=s.BankVertex(1,false);var at=s.Position(lip);A(s.TryAttach(0,lip,at),"grasp incised bank");
        s.MoveGrip(0,at+new Vector3(.004f,.0003f,.0003f));Frames(s,36);
        float partialGap=Vector3.Distance(s.Position(lip),s.Position(other));A(partialGap>.0002f&&Components(s)==1,"partial incision actually opens");s.Release(0);
        // Complete at the currently deformed site. Continuity: no jump on fracture, no rest resetting.
        for(int i=3;i<sites;++i){var old=Positions(s);int oldCount=s.VertexCount;var q=s.SeamPosition(i);A(Cut(s,i),"full qualified site");
            A(Enumerable.Range(0,oldCount).All(j=>s.Position(j)==old[j])&&s.Position(oldCount)==q,"fracture zero instantaneous impulse/displacement");}
        A(s.VertexCount==n+sites&&s.TriangleCount==f&&s.CutSiteCount==sites&&Components(s)==2,"full split gives two physical mesh components");
        A(Enumerable.Range(0,tris.Length).All(c=>s.RestPosition(s.Index(c))==initial[tris[c]]),"unchanged rest triangle geometry and winding");
        var edges=Edges(s);A(s.StretchConstraintCount==edges.Count&&s.BendConstraintCount==edges.Count(k=>k.Value==2),"all force terms accounted for by bank-local adjacency");
        A(Math.Abs(Mass(s)-mass)<1e-9,"conserved total lumped mass after full cut");
        // Fresh cut at rest: pull right component hard. On the other bank no force source, including a residual tether or weld, may respond.
        var z=tube?TissueSurface.CreateTube():TissueSurface.CreateSheet();for(int i=0;i<sites;++i)Cut(z,i);Frames(z,10);
        A(MaxDrift(z,Enumerable.Range(0,z.VertexCount))<1e-7,"cut at rest never creates artificial gap");
        int[] fixedSide=Enumerable.Range(0,n).Where(i=>z.RestPosition(i).X<=1e-7f).ToArray();
        int[] freeSide=Enumerable.Range(0,z.VertexCount).Except(fixedSide).ToArray();
        int subject=z.BankVertex(sites/2,true);at=z.Position(subject);z.TryAttach(0,subject,at);z.MoveGrip(0,at+Vector3.UnitX*.005f);Frames(z,90);
        double quiet=MaxDrift(z,fixedSide);double shift=freeSide.Average(i=>(double)(z.Position(i).X-z.RestPosition(i).X));
        A(quiet<1e-7&&shift>.0025,"detached bank moves independently; retained bank does not twitch");
        z.Release(0);Frames(z,60);double freeAfterRelease=freeSide.Average(i=>(double)(z.Position(i).X-z.RestPosition(i).X));
        A(freeAfterRelease>.0025 && MaxDrift(z,fixedSide)<1e-7,"released free piece not tethered to original global pose");
        // Existing grip at a future seam won't silently migrate or become two grips when cut.
        var held=tube?TissueSurface.CreateTube():TissueSurface.CreateSheet();int oldId=held.BankVertex(0,false);held.TryAttach(0,oldId,held.Position(oldId));for(int i=0;i<sites;++i)Cut(held,i);
        A(held.GripCount==1&&!held.TryAttach(1,oldId,held.Position(oldId))&&held.TryAttach(1,held.BankVertex(0,true),held.Position(oldId)),"seam ownership not copied across cut");
        Log("{0}: V {1}->{2}, F {3}->{3}; stretch {4}->{5}, bend {6}->{7}; components 1/1/2 (intact/partial/full). Partial lip gap {8:F4} mm; free bank mean dx {9:F4} mm, other max drift {10:E3} m; mass {11:F8} kg",fixture,n,s.VertexCount,f,oldEdges,s.StretchConstraintCount,oldHinges,s.BendConstraintCount,partialGap*1000,shift*1000,quiet,mass);
    }
}
