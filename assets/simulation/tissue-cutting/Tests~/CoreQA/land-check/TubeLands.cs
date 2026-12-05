using System;
using System.Collections.Generic;
using System.Numerics;
using Nych.Tissue;
using Nych.Tissue.Working;

// Optional cross-layer public replay. Uses the adapter's production finite landmarks/gate, not TryCut directly.
// This is synthetic registered pose input, not a loaded Unity GLB, candidate case or procedural route.
static class TubeLands
{
    static int Components(TissueSurface s)
    {
        var neighbours=new List<int>[s.VertexCount];for(int i=0;i<neighbours.Length;i++)neighbours[i]=new List<int>();
        for(int i=0;i<s.TriangleCount*3;i+=3)for(int j=0;j<3;j++){int a=s.Index(i+j),b=s.Index(i+(j+1)%3);neighbours[a].Add(b);neighbours[b].Add(a);}
        int count=0;var seen=new bool[s.VertexCount];var q=new Queue<int>();for(int i=0;i<s.VertexCount;i++)if(!seen[i]){count++;q.Enqueue(i);seen[i]=true;while(q.Count>0){int v=q.Dequeue();foreach(int w in neighbours[v])if(!seen[w]){seen[w]=true;q.Enqueue(w);}}}return count;
    }
    static void Require(bool value,string name){if(!value)throw new Exception(name);}
    static void Main()
    {
        var s=TissueSurface.CreateTube();var work=new WorkingInteraction(s);const float h=1f/120;int first=0,bites=0;
        for(int i=0;i<s.SeamSiteCount;++i)
        {
            if(s.IsCut(i))continue;
            Vector3 aim=s.SeamPosition(i);float op=1;work.Drop(2); // explicit rebind: no connecting segment on relocation
            for(int k=0;k<44;++k){bool close=k>=8&&k<27;op=LocatorExercise.Towards(op,close,h);var f=LocatorExercise.At(2,aim,op,close);work.Sample(2,f);s.Step(h);}
            bites++;Require(s.IsCut(i),"current site crossed by both finite lands");
            if(i==0){first=s.CutSiteCount;Require(first>0&&first<s.SeamSiteCount&&Components(s)==1,"first paired bite is local");}
        }
        Require(s.CutSiteCount==16&&work.AcceptedSites==16&&Components(s)==2&&s.VertexCount==224&&s.TriangleCount==384,"actual two-land gate severs transverse ring");
        // Capture the free sleeve via both real grasper patch projections. Displace only after positive capture.
        Vector3 gripAim=new Vector3(.012f,.002f,0);float gripOp=1;work.Drop(1);
        for(int k=0;k<36;k++){bool close=k>=8;gripOp=LocatorExercise.Towards(gripOp,close,h);work.Sample(1,LocatorExercise.At(1,gripAim,gripOp,close));s.Step(h);}
        int held=work.GripVertex(1);Require(held>=0&&s.RestPosition(held).X>0&&s.GripCount==1,"actual opposing regions capture free tube bank");
        for(int k=1;k<=160;k++){Vector3 p=gripAim+Vector3.UnitX*(.005f*Math.Min(1,k/60f));work.Sample(1,LocatorExercise.At(1,p,0,true));s.Step(h);}
        double moved=0,quiet=0;int count=0;
        for(int v=0;v<s.VertexCount;v++){
            Vector3 r=s.RestPosition(v),p=s.Position(v);
            if(v<208&&r.X<=1e-7f)quiet=Math.Max(quiet,Vector3.Distance(p,r));else{moved+=p.X-r.X;count++;}}
        moved/=count;Require(moved>.0025&&quiet<1e-7,"finite grasper moves only freed tube bank");
        work.Sample(1,LocatorExercise.At(1,gripAim+Vector3.UnitX*.005f,.02f,false));Require(work.GripVertex(1)<0&&s.GripCount==0,"opening grasper releases tube");
        Console.WriteLine("finite grasper + severed tube: right-hand captured vertex "+held+", commanded 5 mm; free bank mean dx "+(moved*1000).ToString("F4",System.Globalization.CultureInfo.InvariantCulture)+" mm, other bank max drift "+quiet.ToString("E3",System.Globalization.CultureInfo.InvariantCulture)+" m, opening released the attachment.");
        Console.WriteLine("finite-land adapter + tube core: first registered bite split "+first+"/16 sites (still one component); "+bites+" bites -> 16/16, 2 components, 224 vertices, all 384 triangles retained. Synthetic landmark replay; no editor/GLB execution.");
    }
}
