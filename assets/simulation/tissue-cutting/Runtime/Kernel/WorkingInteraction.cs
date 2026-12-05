using System;
using System.Numerics;

namespace Nych.Tissue.Working
{
    // No Unity lifecycle, PhysX or native task signals. Coordinates are in the tissue's rigid frame.
    public struct JawPose
    {
        public Vector3 P; public Quaternion Q;
        public JawPose(Vector3 p, Quaternion q) { P=p; Q=Quaternion.Normalize(q); }
        public Vector3 At(Vector3 p) { return P+Vector3.Transform(p,Q); }
        public Vector3 Local(Vector3 p) { return Vector3.Transform(p-P,Quaternion.Conjugate(Q)); }
    }
    public struct Frame
    {
        public JawPose L, R;
        public float Open;
        public bool WantsClosed;
        public Frame(JawPose l, JawPose r, float open, bool close) { L=l; R=r; Open=open; WantsClosed=close; }
    }
    public enum ContactReadout { Waiting, Open, ClosingMiss, PairedContact, Holding, Released, CutAccepted, ClosedMiss }
    public sealed class WorkingInteraction
    {
        public readonly TissueSurface Surface;
        // Narrow paired-edge tolerance used by the solver *after* both strokes traversed the site.
        public const float CutTolerance=.0007f;
        const float JawFilm=.000003f; // floating-point boundary allowance, not a grab sphere
        readonly Frame[] last=new Frame[3]; readonly bool[] valid=new bool[3];
        readonly int[] held={-1,-1}; readonly Vector3[] followL=new Vector3[2],followR=new Vector3[2];
        readonly Frame[] stroke; readonly bool[] armed;
        public readonly ContactReadout[] Status=new ContactReadout[3];
        public int PairedObservations {get;private set;} public int AcceptedSites {get;private set;}
        public int GripVertex(int hand) { return held[hand]; }
        public WorkingInteraction(TissueSurface surface) { Surface=surface; stroke=new Frame[surface.SeamSiteCount]; armed=new bool[stroke.Length]; }
        public void Drop(int tool)
        {
            if (tool<0||tool>2) return;
            if(tool<2 && held[tool]>=0) Surface.Release(tool);
            if(tool<2) held[tool]=-1; else Array.Clear(armed,0,armed.Length);
            valid[tool]=false; Status[tool]=ContactReadout.Waiting;
        }
        public void Sample(int tool, Frame now)
        {
            if (tool<0||tool>2) return;
            Frame prev=last[tool]; bool continuous=valid[tool] && Vector3.Distance(prev.L.P,now.L.P)<.006f && Vector3.Distance(prev.R.P,now.R.P)<.006f && Math.Abs(Quaternion.Dot(prev.L.Q,now.L.Q))>.85f && Math.Abs(Quaternion.Dot(prev.R.Q,now.R.Q))>.85f;
            if(!continuous) Drop(tool);
            last[tool]=now; valid[tool]=true;
            if (!now.WantsClosed || (continuous && now.Open>prev.Open+.00001f))
            {
                bool releasing=tool<2&&held[tool]>=0;
                if (releasing) { Surface.Release(tool); held[tool]=-1; }
                if (tool==2) Array.Clear(armed,0,armed.Length);
                Status[tool]=releasing?ContactReadout.Released:ContactReadout.Open; return;
            }
            if(tool<2 && held[tool]>=0)
            {
                Surface.MoveGrip(tool,(now.L.At(followL[tool])+now.R.At(followR[tool]))*.5f); Status[tool]=ContactReadout.Holding; return;
            }
            if(!continuous || !(now.Open<prev.Open-.000001f)) return; // no first-sample, held-still, or closing-bit-only action
            if(tool<2) SampleGrip(tool,now); else SampleBlades(prev,now);
        }
        static bool InLoop(Vector3 p,Vector3[] loop)
        {
            bool pos=false,neg=false;
            for(int i=0,j=loop.Length-1;i<loop.Length;j=i++)
            {
                Vector3 a=loop[j],b=loop[i]; float c=(b.X-a.X)*(p.Z-a.Z)-(b.Z-a.Z)*(p.X-a.X);
                pos|=c>1e-12f; neg|=c< -1e-12f; if(pos&&neg) return false;
            }
            return true;
        }
        public static bool FacePair(Frame f,Vector3 site,out Vector3 left,out Vector3 right)
        {
            left=f.L.Local(site);right=f.R.Local(site);
            // Lower (left) gold normals point +Y, upper (right) -Y; the site must be BETWEEN the faces.
            if(Vector3.Dot(Vector3.Transform(Vector3.UnitY,f.L.Q),Vector3.Transform(Vector3.UnitY,f.R.Q))<.90f) return false;
            if(left.Y< -JawFilm || right.Y>JawFilm || left.Y>.00055f || right.Y<-.00055f) return false;
            for(int k=0;k<Lands.LeftGrip.Length;k++) if(InLoop(left,Lands.LeftGrip[k])&&InLoop(right,Lands.RightGrip[k])) {left.Y=0;right.Y=0;return true;}
            return false;
        }
        void SampleGrip(int hand,Frame f)
        {
            Status[hand]=f.Open<.00001f?ContactReadout.ClosedMiss:ContactReadout.ClosingMiss;
            if(f.Open>.30f) return;
            int best=-1; float score=float.MaxValue; Vector3 a=default(Vector3),b=a;
            for(int i=0;i<Surface.VertexCount;i++)
            {
                if(Surface.IsPinned(i) || i==held[1-hand]) continue;
                Vector3 p=Surface.Position(i),l,r; if(!FacePair(f,p,out l,out r)) continue;
                float d=Vector3.DistanceSquared(f.L.At(l),p)+Vector3.DistanceSquared(f.R.At(r),p);
                if(d<score){best=i;score=d;a=l;b=r;}
            }
            if(best>=0 && Surface.TryAttach(hand,best,(f.L.At(a)+f.R.At(b))*.5f)) {held[hand]=best;followL[hand]=a;followR[hand]=b;Status[hand]=ContactReadout.Holding;}
        }
        // Orthogonally project to each authored finite active straight line. Each blade has
        // its OWN local range and slope: extending either line beyond its end would cut with a back.
        static bool Slice(Vector3 p,Vector3 a,Vector3 b,out Vector3 witness)
        {Vector3 direction=b-a; float t=Vector3.Dot(p-a,direction)/direction.LengthSquared(); witness=a+direction*t; return t>=0 && t<=1 && p.Z>=a.Z && p.Z<=b.Z;}
        static bool SampleLines(Frame f,Vector3 p,out Vector3 a,out Vector3 b,out float dl,out float dr)
        {
            Vector3 l=f.L.Local(p),r=f.R.Local(p); bool vl=Slice(l,Lands.LeftA,Lands.LeftB,out a), vr=Slice(r,Lands.RightA,Lands.RightB,out b);
            dl=l.Y-a.Y;dr=r.Y-b.Y;
            // Midline must be between two distinct transverse lands, not merely close beside the shaft.
            return vl&&vr && l.X>=a.X-JawFilm&&r.X<=b.X+JawFilm;
        }
        void SampleBlades(Frame prev,Frame now)
        {
            bool contact=false,cut=false;
            for(int i=0;i<armed.Length;i++)
            {
                if(Surface.IsCut(i)) continue;
                Vector3 p=Surface.SeamPosition(i),a,b,pa,pb;float dl,dr,pl,pr;
                bool before=SampleLines(prev,p,out pa,out pb,out pl,out pr);
                if(!SampleLines(now,p,out a,out b,out dl,out dr)) {armed[i]=false;continue;}
                // Opposed edge positions at an earlier opening must actually enclose this site.
                if(before && pl< -JawFilm && pr>JawFilm && !armed[i]) {armed[i]=true;stroke[i]=prev;}
                if(!armed[i]) continue;
                var start=stroke[i];
                // No joining observations across a lateral slide or gross shaft motion.
                if(Vector3.Distance(start.L.P,now.L.P)>.0015f || Math.Abs(Quaternion.Dot(start.L.Q,now.L.Q))<.94f) {armed[i]=false;continue;}
                bool bracket=dl<=JawFilm && dr>=-JawFilm;
                bool bothNear=Vector3.Distance(now.L.At(a),p)<=CutTolerance && Vector3.Distance(now.R.At(b),p)<=CutTolerance;
                contact|=bothNear && bracket;
                // Both edges have crossed the material plane, in opposite senses while closing.
                if(!bothNear || dl< -JawFilm || dr>JawFilm) continue;
                contact=true;
                if(Surface.TryCut(i,start.Open,now.Open,start.L.At(a),start.R.At(b),now.L.At(a),now.R.At(b),CutTolerance)) {cut=true;AcceptedSites++;armed[i]=false;}
            }
            if(contact) PairedObservations++;
            Status[2]=cut?ContactReadout.CutAccepted:contact?ContactReadout.PairedContact:now.Open<.00001f?ContactReadout.ClosedMiss:ContactReadout.ClosingMiss;
        }
    }
}
