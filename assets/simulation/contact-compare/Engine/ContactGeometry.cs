using System;
using System.Numerics;

namespace Nych.ContactCompare
{
    // Inputs and published transforms are floats (Unity). Predicates and witness calculations
    // are in double. A small coordinate-scaled roundoff allowance covers the float transforms.
    internal struct D
    {
        public double X,Y,Z;
        public D(double x,double y,double z){X=x;Y=y;Z=z;}
        public D(Vector3 v):this(v.X,v.Y,v.Z){}
        public Vector3 Float {get{return new Vector3((float)X,(float)Y,(float)Z);}}
        public static D operator +(D a,D b){return new D(a.X+b.X,a.Y+b.Y,a.Z+b.Z);}
        public static D operator -(D a,D b){return new D(a.X-b.X,a.Y-b.Y,a.Z-b.Z);}
        public static D operator *(D a,double b){return new D(a.X*b,a.Y*b,a.Z*b);}
        public static double Dot(D a,D b){return a.X*b.X+a.Y*b.Y+a.Z*b.Z;}
        public static D Cross(D a,D b){return new D(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);}
        public double Sq {get{return Dot(this,this);}}
        public double MaxAbs {get{return Math.Max(Math.Abs(X),Math.Max(Math.Abs(Y),Math.Abs(Z)));}}
        public static D Min(D a,D b){return new D(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Min(a.Z,b.Z));}
        public static D Max(D a,D b){return new D(Math.Max(a.X,b.X),Math.Max(a.Y,b.Y),Math.Max(a.Z,b.Z));}
        public double Axis(int k){return k==0?X:k==1?Y:Z;}
    }
    internal struct Bounds3
    {
        public D Min,Max;
        public Bounds3(D a,D b) {Min=D.Min(a,b);Max=D.Max(a,b);}
        public void Add(D p){Min=D.Min(Min,p);Max=D.Max(Max,p);}
        public bool Touch(Bounds3 b,double r){return !(Min.X>b.Max.X+r||Max.X<b.Min.X-r||Min.Y>b.Max.Y+r||Max.Y<b.Min.Y-r||Min.Z>b.Max.Z+r||Max.Z<b.Min.Z-r);}
        public bool Contains(D p){return p.X>=Min.X&&p.Y>=Min.Y&&p.Z>=Min.Z&&p.X<=Max.X&&p.Y<=Max.Y&&p.Z<=Max.Z;}
    }
    internal struct Triangle
    {
        public D A,B,C,N; public Bounds3 Box;
        public Triangle(D a,D b,D c){A=a;B=b;C=c;N=D.Cross(b-a,c-a);double l=Math.Sqrt(N.Sq); if(l!=0)N=N*(1/l);Box=new Bounds3(a,b);Box.Add(c);}
        public double Center(int k){return (A.Axis(k)+B.Axis(k)+C.Axis(k))/3;}
    }
    internal struct Witness
    {
        public double Sq,T; public D Point, Normal;
        public void Candidate(D center,D surface,double t)
        { D n=center-surface;double d=n.Sq;if(d<Sq){Sq=d;Point=surface;Normal=n;T=t;} }
    }
    internal struct SweepHull
    {
        public D A,B,C,E; // segment at beginning [A,B], at end [C,E]
        public double Radius; public Bounds3 Box;
        D _inflate,_direction;
        public SweepHull(Vector3 a,Vector3 b,Vector3 c,Vector3 e,double r)
        { A=new D(a); B=new D(b); C=new D(c); E=new D(e); Radius=r;Box=new Bounds3(A,B);Box.Add(C);Box.Add(E);
          _direction=B-A;D d=C-A,f=E-B;
          _inflate=new D(r+Math.Max(Math.Abs(d.X),Math.Abs(f.X)),r+Math.Max(Math.Abs(d.Y),Math.Abs(f.Y)),r+Math.Max(Math.Abs(d.Z),Math.Abs(f.Z))); }
        static bool Slab(double p,double d,double lo,double hi,ref double t0,ref double t1)
        {if(d==0)return p>=lo&&p<=hi;double u=(lo-p)/d,v=(hi-p)/d;if(u>v){double z=u;u=v;v=z;}t0=Math.Max(t0,u);t1=Math.Min(t1,v);return t0<=t1;}
        public bool TouchesBox(Bounds3 box)
        {
            if(!Box.Touch(box,Radius))return false;
            // A diagonal 300 mm shaft's AXIS-ALIGNED box can cover most of a liver. Every point
            // in the swept hull remains within this anisotropic expansion of its starting segment.
            // Reject entire BVH subtrees with a slab test; exact same conservative envelope.
            double t0=0,t1=1;D lo=box.Min-_inflate,hi=box.Max+_inflate;
            return Slab(A.X,_direction.X,lo.X,hi.X,ref t0,ref t1)&&Slab(A.Y,_direction.Y,lo.Y,hi.Y,ref t0,ref t1)&&Slab(A.Z,_direction.Z,lo.Z,hi.Z,ref t0,ref t1);
        }
        // Every ruled centerline is inside convex hull(A,B,C,E) + its curvature error.
        // A separating support plane is a PROOF of clearance, never a miss-prone swept ray test.
        bool Separated(D n,Triangle tri)
        {
            double a=D.Dot(n,A-tri.A), b=D.Dot(n,B-tri.A), c=D.Dot(n,C-tri.A), d=D.Dot(n,E-tri.A);
            double lo=Math.Min(Math.Min(a,b),Math.Min(c,d)),hi=Math.Max(Math.Max(a,b),Math.Max(c,d));
            double v=D.Dot(n,tri.B-tri.A),w=D.Dot(n,tri.C-tri.A),m=Math.Min(0,Math.Min(v,w)),M=Math.Max(0,Math.Max(v,w));
            double gap=Math.Max(lo-M,m-hi); return gap>0 && gap*gap>Radius*Radius*n.Sq;
        }
        public bool MayTouch(Triangle tri,out Witness first)
        {
            first=default(Witness);
            if(!TouchesBox(tri.Box)||Separated(tri.N,tri))return false;
            first=Geo.Nearest(A,B,tri);
            if(Separated(first.Normal,tri))return false;
            if((A-C).Sq+(B-E).Sq>0 && Separated(Geo.Nearest(C,E,tri).Normal,tri))return false;
            if(first.Sq>1e-28) first.Normal=first.Normal*(1/Math.Sqrt(first.Sq));
            else first.Normal=D.Dot(tri.N,(A+B)*0.5-tri.A)<0 ? tri.N*(-1):tri.N;
            return true; // unresolved hulls refine in time; final uncertain interval truncates the command
        }
    }
    internal static class Geo
    {
        static bool InsideFace(D p,Triangle t)
        {
            return D.Dot(D.Cross(t.B-t.A,p-t.A),t.N)>=0 && D.Dot(D.Cross(t.C-t.B,p-t.B),t.N)>=0 && D.Dot(D.Cross(t.A-t.C,p-t.C),t.N)>=0;
        }
        static void Edge(D a,D b,D c,D d,ref Witness w)
        {
            D ab=b-a, cd=d-c,r=a-c; double l=ab.Sq,e=cd.Sq,f=D.Dot(cd,r),s,t;
            if(l==0){s=0;t=e==0?0:Mathx.Clamp(f/e,0,1);}
            else { double k=D.Dot(ab,r); if(e==0) {t=0;s=Mathx.Clamp(-k/l,0,1);} else {
                double h=D.Dot(ab,cd),den=D.Cross(ab,cd).Sq; s=den>0?Mathx.Clamp((h*f-k*e)/den,0,1):0;
                t=(h*s+f)/e; if(t<0){t=0;s=Mathx.Clamp(-k/l,0,1);} else if(t>1){t=1;s=Mathx.Clamp((h-k)/l,0,1);}
            }} w.Candidate(a+ab*s,c+cd*t,s);
        }
        public static Witness Nearest(D a,D b,Triangle tri)
        {
            Witness w=new Witness{Sq=double.PositiveInfinity};
            double u=D.Dot(a-tri.A,tri.N),v=D.Dot(b-tri.A,tri.N);
            if((u<0&&v>=0)||(u>=0&&v<0)) {double t=u/(u-v); D x=a+(b-a)*t; if(InsideFace(x,tri)){w.Candidate(x,x,t);return w;} }
            D p=a-tri.N*u;if(InsideFace(p,tri))w.Candidate(a,p,0);
            p=b-tri.N*v;if(InsideFace(p,tri))w.Candidate(b,p,1);
            Edge(a,b,tri.A,tri.B,ref w);Edge(a,b,tri.B,tri.C,ref w);Edge(a,b,tri.C,tri.A,ref w);
            return w;
        }
        // Watertight +X parity: consistent half-open rule in the yz projection. Ray through a
        // shared diagonal/vertex counts once, not twice. Vertical/zero projected area has no crossing.
        static double Orient(D a,D b,D p) { return (b.Y-a.Y)*(p.Z-a.Z)-(b.Z-a.Z)*(p.Y-a.Y); }
        static bool EdgeOwn(double w,D a,D b){return w>0||(w==0&&(b.Z>a.Z||(b.Z==a.Z&&b.Y<a.Y)));}
        public static bool Ray(D p,Triangle tri)
        {
            D a=tri.A,b=tri.B,c=tri.C;double area=Orient(a,b,c);if(area==0)return false;
            if(area<0){D t=b;b=c;c=t;area=-area;}
            double u=Orient(b,c,p),v=Orient(c,a,p),w=Orient(a,b,p);
            if(!EdgeOwn(u,b,c)||!EdgeOwn(v,c,a)||!EdgeOwn(w,a,b))return false;
            return u*(a.X-p.X)+v*(b.X-p.X)+w*(c.X-p.X)>0;
        }
    }
}
