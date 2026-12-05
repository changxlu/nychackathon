using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Nych.Tissue;

partial class CoreQA
{
    sealed class Measure
    {
        internal float Loaded, Lag, Residual, MinDx, PeakStrain;
        internal string Row;
    }
    static Measure RunPull(TissuePreset preset, TissueSettings settings)
    {
        var s=TissueSurface.CreateTube(settings);int v=12*16;Vector3 start=s.Position(v);const float travel=.004f;var m=new Measure();
        int stretch=s.StretchConstraintCount, bend=s.BendConstraintCount;
        A(s.TryAttach(0,v,start),"bench capture");
        for(int frame=1;frame<=30;++frame){s.MoveGrip(0,start+Vector3.UnitX*(travel*frame/30f));s.Step(1f/60);}
        Frames(s,60);
        m.Loaded=(s.Position(v).X-start.X)*1000; m.Lag=4-m.Loaded;
        foreach(long key in Edges(s).Keys){int a=(int)(key>>32),b=(int)(key&uint.MaxValue);float rest=Vector3.Distance(s.RestPosition(a),s.RestPosition(b));m.PeakStrain=Math.Max(m.PeakStrain,Math.Abs(Vector3.Distance(s.Position(a),s.Position(b))/rest-1));}
        s.Release(0);m.MinDx=m.Loaded;
        for(int frame=0;frame<60;++frame){s.Step(1f/60);m.MinDx=Math.Min(m.MinDx,(s.Position(v).X-start.X)*1000);if(frame==29)m.Residual=(s.Position(v).X-start.X)*1000;}
        for(int i=0;i<s.SeamSiteCount;++i) A(Cut(s,i),"bench deterministic paired strokes");
        A(Components(s)==2&&s.GripCount==0,"bench final cut/no grips");
        m.Row=string.Join(",", new[]{preset.ToString(),settings.StretchCompliance.ToString("G7",Inv),settings.BendCompliance.ToString("G7",Inv),settings.GripCompliance.ToString("G7",Inv),settings.DampingPerSecond.ToString("G7",Inv),settings.Iterations.ToString(Inv),"4.0000",m.Loaded.ToString("F5",Inv),m.Lag.ToString("F5",Inv),(m.PeakStrain*100).ToString("F4",Inv),m.MinDx.ToString("F5",Inv),m.Residual.ToString("F5",Inv),s.CutSiteCount.ToString(Inv),stretch.ToString(Inv),s.StretchConstraintCount.ToString(Inv),bend.ToString(Inv),s.BendConstraintCount.ToString(Inv),Components(s).ToString(Inv)});
        return m;
    }
    static void Bench(string outDir)
    {
        string header="preset,stretch_m_per_N,bend_m_per_N,grip_m_per_N,damping_per_s,iterations,target_dx_mm,loaded_dx_mm,grip_lag_mm,max_abs_edge_strain_pct,min_dx_first_1s_mm,residual_dx_at_0p5s_mm,cut_sites,stretch_before,stretch_after,bend_before,bend_after,mesh_components";
        var rows=new List<string>{header};var ms=new List<Measure>();
        foreach(TissuePreset p in new[]{TissuePreset.Firm,TissuePreset.Balanced,TissuePreset.Soft}){var m=RunPull(p,TissueSettings.FromPreset(p));rows.Add(m.Row);ms.Add(m);Log("pull replay: "+m.Row);}
        A(ms[0].Loaded+.1<ms[1].Loaded&&ms[1].Loaded+.1<ms[2].Loaded,"monotonic stretch control: loaded material extension");
        A(ms.All(m=>m.Loaded>.5&&m.Loaded<4.01&&Math.Abs(m.Residual)<.15*m.Loaded),"recover axial extension after release");
        var loose=TissueSettings.FromPreset(TissuePreset.Balanced);loose.GripCompliance=.15f;var g=RunPull(TissuePreset.Balanced,loose);
        A(g.Lag>ms[1].Lag+.2,"independent grip compliance increases grip lag");
        Log("control: only stretch compliance varied across presets; Balanced grip compliance alone 0.032 -> 0.15 m/N changed grip lag {0:F4} -> {1:F4} mm",ms[1].Lag,g.Lag);
        if(!string.IsNullOrEmpty(outDir))File.WriteAllLines(Path.Combine(outDir,"tuning-bench.csv"),rows);
    }
}
