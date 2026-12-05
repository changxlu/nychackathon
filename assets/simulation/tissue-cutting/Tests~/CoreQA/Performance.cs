using System;
using System.Diagnostics;
using System.Numerics;
using Nych.Tissue;

partial class CoreQA
{
    // Indicative timing only, absolutely NOT an FPS assertion or edit-mode/IL2CPP profile.
    static void Performance()
    {
        const int batches=21,frames=30;
        var s=TissueSurface.CreateTube();int id=s.VertexCount-1;Vector3 p=s.Position(id);s.TryAttach(0,id,p);
        s.MoveGrip(0,p+Vector3.UnitX*.003f);Frames(s,90);
        double[] ms=new double[batches];long alloc=0;var timer=new Stopwatch();
        for(int i=0;i<batches;++i)
        {
            s.MoveGrip(0,p+Vector3.UnitX*(i%2==0?.003f:.001f));
            long before=GC.GetAllocatedBytesForCurrentThread();timer.Restart();Frames(s,frames);timer.Stop();
            alloc+=GC.GetAllocatedBytesForCurrentThread()-before;ms[i]=timer.Elapsed.TotalMilliseconds/(4*frames);
        }
        Array.Sort(ms); A(alloc==0,"steady Step does not allocate managed bytes");
        Log("timing only: Balanced tube, 208 particles/1152 links, 6 passes; 21 x 120 fixed-substep batches: median {0:F4} ms/substep, p95 {1:F4}; {2} measured managed B in Step (.NET CPU; not Unity FPS)",ms[10],ms[19],alloc);
    }
}
