// Offline double-precision triangle query acceleration. C interface called only by fit_capsules.py.
// No geometry generation, no dependency on scene or runtime. Triangles retain their source order.
#include <algorithm>
#include <cmath>
#include <limits>
#include <numeric>
#include <vector>
#include <array>
struct V {
    double x[3];
    double& operator[](int i){
        return x[i];
    }
    double operator[](int i)const{
        return x[i];
    }
};
V operator+(V a,V b){
    return {{a[0]+b[0],a[1]+b[1],a[2]+b[2]}};
}
V operator-(V a,V b){
    return {{a[0]-b[0],a[1]-b[1],a[2]-b[2]}};
}
V operator*(V a,double k){
    return {{a[0]*k,a[1]*k,a[2]*k}};
}
double dot(V a,V b){
    return a[0]*b[0]+a[1]*b[1]+a[2]*b[2];
}
V cross(V a,V b){
    return {{a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]}};
}
struct T{
    V a,b,c;
    int g;
};
struct N {
    V lo,hi;
    int left,right,start,end;
};
static std::vector<T> tri;
static std::vector<int> ids;
static std::vector<N> nodes;
// Ericson's point-triangle Voronoi regions; zero-area input rejected by caller.
V closest(const T&t,V p){
    V a=t.a,b=t.b,c=t.c, ab=b-a, ac=c-a, ap=p-a;
    double d1=dot(ab,ap),d2=dot(ac,ap);
    if(d1<=0&&d2<=0)return a;
    V bp=p-b;
    double d3=dot(ab,bp),d4=dot(ac,bp);
    if(d3>=0&&d4<=d3)return b;
    double vc=d1*d4-d3*d2;
    if(vc<=0&&d1>=0&&d3<=0)return a+ab*(d1/(d1-d3));
    V cp=p-c;
    double d5=dot(ab,cp),d6=dot(ac,cp);
    if(d6>=0&&d5<=d6)return c;
    double vb=d5*d2-d1*d6;
    if(vb<=0&&d2>=0&&d6<=0)return a+ac*(d2/(d2-d6));
    double va=d3*d6-d5*d4;
    if(va<=0&&(d4-d3)>=0&&(d5-d6)>=0)return b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6)));
    double d=1/(va+vb+vc);
    return a+ab*(vb*d)+ac*(vc*d);
}
int build(int s,int e){
    int id=nodes.size();
    nodes.push_back({});
    N n{{{1e20,1e20,1e20}}, {{-1e20,-1e20,-1e20}}, -1,-1,s,e};
    for(int i=s;i<e;i++){
        auto&t=tri[ids[i]];
        for(V q:{t.a,t.b,t.c})for(int j=0;j<3;j++){
            n.lo[j]=std::min(n.lo[j],q[j]);
            n.hi[j]=std::max(n.hi[j],q[j]);
        }
    }
    if(e-s>7){
        V d=n.hi-n.lo;
        int k=d[1]>d[0]?1:0;
        if(d[2]>d[k])k=2;
        int m=(s+e)/2;
        std::nth_element(ids.begin()+s,ids.begin()+m,ids.begin()+e,[&](int i,int j){
            auto&t=tri[i];auto&u=tri[j];return (t.a[k]+t.b[k]+t.c[k])<(u.a[k]+u.b[k]+u.c[k]);});
        n.left=build(s,m);
        n.right=build(m,e);
    }
    nodes[id]=n;
    return id;
}
double dsbox(N n,V p){
    double k=0;
    for(int j=0;j<3;j++){
        double x=std::max({n.lo[j]-p[j],p[j]-n.hi[j],0.});
        k+=x*x;
    }
    return k;
}
void near(int i,V p,double& d){
    const N&n=nodes[i];
    if(n.left<0){
        for(int k=n.start;k<n.end;k++){
            V v=closest(tri[ids[k]],p)-p;
            d=std::min(d,dot(v,v));
        }
        return;
    }
    double l=dsbox(nodes[n.left],p),r=dsbox(nodes[n.right],p);
    int a=n.left,b=n.right;
    if(l>r){
        std::swap(l,r);
        std::swap(a,b);
    }
    if(l<=d)near(a,p,d);
    if(r<=d)near(b,p,d);
}
bool raybox(N n,V p,V v){
    double t0=0,t1=1e30;
    for(int j=0;j<3;j++){
        double a=(n.lo[j]-p[j]-1e-11)/v[j],b=(n.hi[j]-p[j]+1e-11)/v[j];
        if(a>b)std::swap(a,b);
        t0=std::max(t0,a);
        t1=std::min(t1,b);
        if(t0>t1)return false;
    }
    return true;
}
void hits(int i,V p,V v,int&mask,bool&amb){
    const N&n=nodes[i];
    if(!raybox(n,p,v))return;
    if(n.left>=0){
        hits(n.left,p,v,mask,amb);
        hits(n.right,p,v,mask,amb);
        return;
    }
    for(int k=n.start;k<n.end;k++){
        const T&t=tri[ids[k]];
        V e=t.b-t.a,f=t.c-t.a,h=cross(v,f);
        double det=dot(e,h);
        V s=p-t.a;
        double eps=2e-11;
        if(std::abs(det)<=1e-14*std::sqrt(dot(e,e)*dot(f,f))){
            if(std::abs(dot(s,cross(e,f)))<1e-11*std::sqrt(dot(cross(e,f),cross(e,f))))amb=true;
            continue;
        }
        double u=dot(s,h)/det;
        if(u< -eps||u>1+eps)continue;
        V q=cross(s,e);
        double w=dot(v,q)/det;
        if(w< -eps||u+w>1+eps)continue;
        double tau=dot(f,q)/det;
        if(tau<0)continue;
        if(std::min({u,w,1-u-w})<eps||tau<1e-11){
            amb=true;
            continue;
        }
        mask^=1<<t.g;
    }
}
extern "C" void setup(int n,const V*vs,const int*g){
    tri.clear();
    nodes.clear();
    ids.resize(n);
    std::iota(ids.begin(),ids.end(),0);
    for(int i=0;i<n;i++)tri.push_back({vs[3*i],vs[3*i+1],vs[3*i+2],g[i]});
    build(0,n);
}
extern "C" void query(int n,const V*ps,double*out,int solid){
    for(int k=0;k<n;k++){
        V p=ps[k];
        double d=1e100;
        near(0,p,d);
        d=std::sqrt(d);
        if(solid && dsbox(nodes[0],p)==0 && d>1e-12){
            for(V v:{V{{.928323125,.29493571,.54198321}
                },V{{-.6463134,.5343462,.6526882}
                },V{{.2661254,-.4643463,.7714363}
                }
            }){
                int mask=0;
                bool amb=false;
                hits(0,p,v,mask,amb);
                if(!amb){
                    if(mask)d=0;
                    break;
                }
            }
        }
        out[k]=d;
    }
}
