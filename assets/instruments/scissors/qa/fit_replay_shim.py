"""Project #139 test shim only; runtime fitter comes from read-only revision."""
CS='''using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
struct Vector3 {
public float x,y,z;public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
public static Vector3 zero=>new(0,0,0);public static Vector3 forward=>new(0,0,1);
public float sqrMagnitude=>x*x+y*y+z*z;public float magnitude=>(float)Math.Sqrt(sqrMagnitude);public Vector3 normalized=>magnitude>1e-5f?this/magnitude:zero;
public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z;
public static Vector3 operator +(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z);public static Vector3 operator -(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z);
public static Vector3 operator *(Vector3 a,float w)=>new(a.x*w,a.y*w,a.z*w);public static Vector3 operator /(Vector3 a,float w)=>new(a.x/w,a.y/w,a.z/w);
public static Vector3 Lerp(Vector3 a,Vector3 b,float t){t=Mathf.Clamp01(t);return new(a.x+(b.x-a.x)*t,a.y+(b.y-a.y)*t,a.z+(b.z-a.z)*t);}
}
static class Mathf { public static int Max(int a,int b)=>Math.Max(a,b);public static int Min(int a,int b)=>Math.Min(a,b);public static float Max(float a,float b)=>Math.Max(a,b);public static float Exp(float a)=>(float)Math.Exp(a);public static float Clamp01(float a)=>Math.Clamp(a,0,1);public static float Sqrt(float a)=>(float)Math.Sqrt(a); }
static class ContactProbe { public static Vector3 ClosestOnSegment(Vector3 p,Vector3 a,Vector3 b)=>throw new NotImplementedException("Unused, used only inside separate MeanDistance"); }
class ReadOnlyReplay {
'''
MAIN='''static void Main(string[] args){
 var input=JsonSerializer.Deserialize<Dictionary<string,float[][]>>(File.ReadAllText(args[0])); var output=new Dictionary<string,float[][]>();
 foreach(var entry in input){if(entry.Key.EndsWith("gallbladder"))continue; List<Vector3> pts=new(); foreach(var v in entry.Value)pts.Add(new(-v[0],v[1],v[2])); Vector3[] line=FitCentreline(pts,24,5);
 var gall=input[entry.Key.Split('/')[0]+"/gallbladder"]; float MinD(Vector3 q){float m=float.MaxValue;foreach(var v in gall){Vector3 g=new(-v[0],v[1],v[2]);m=Math.Min(m,(q-g).sqrMagnitude);}return m;} if(MinD(line[^1])<MinD(line[0]))Array.Reverse(line);
 float[][] o=new float[line.Length][];for(int i=0;i<o.Length;i++)o[i]=new[]{-line[i].x,line[i].y,line[i].z};output[entry.Key]=o; }
 File.WriteAllText(args[1],JsonSerializer.Serialize(output));}}
'''
