#!/usr/bin/env python3
"""Compile the pinned FitCentreline C# method unchanged (.NET 8, explicit vector/math shim, not Unity)."""
import argparse, json, os, shutil, subprocess
from pathlib import Path
import numpy as np
from acquire_case_inputs import HERE,CASES,PIN,link,sha
from mesh_io import case_geom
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
def run(cache,dotnet,out):
    codefile='unity/Assets/Scripts/Runtime/Chole/TubeModel.cs';src=(cache/'repo'/codefile).read_text();part=src[src.index('public static Vector3[] FitCentreline'):].rsplit('\n    }',1)[0];work=cache/'curve-replay';work.mkdir(parents=True,exist_ok=True)
    (work/'Run.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework><OutputType>Exe</OutputType><RestoreIgnoreFailedSources>true</RestoreIgnoreFailedSources></PropertyGroup></Project>');(work/'NuGet.Config').write_text('<configuration><packageSources><clear/></packageSources></configuration>');(work/'Program.cs').write_text(CS+part+MAIN);data={};hashes={}
    for c in CASES:
        for sid in ['gallbladder','cystic_duct','cystic_artery']:
            p=cache/'blobs'/'assets'/c/(sid+'.glb');data[c+'/'+sid]=case_geom(p)[0].tolist();hashes[c+'/'+sid]=sha(p.read_bytes())
    (work/'vertices.json').write_text(json.dumps(data)); env=dict(os.environ,DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_NOLOGO='1');subprocess.run([dotnet,'run','--project',str(work/'Run.csproj'),'-c','Release','--',str(work/'vertices.json'),str(work/'out.json')],check=True,env=env);lines=json.loads((work/'out.json').read_bytes());lines={k:np.array(v,dtype='f4').astype('f8').tolist() for k,v in lines.items()};r={'pin':PIN,'tube_model_cs_sha256':sha((cache/'repo'/codefile).read_bytes()),'verbatim_method_block_sha256':sha(part.encode()),'method':link(codefile,'#L135-L195'),'verification':'Compiled unchanged FitCentreline and helpers with .NET 8, float Vector3 and Mathf shims outside Unity; input vertices in once-reflected Unity case metres, nearest gallbladder end first, returned in glTF case metres. Not glTFast/Play Mode.','input_glb_sha256':hashes,'case_gltf_m':lines};out.write_text(json.dumps(r,indent=2)+'\n');print(out)
if __name__=='__main__':
    p=argparse.ArgumentParser(description=__doc__);p.add_argument('--cache',type=Path,default=HERE/'.cache');p.add_argument('--dotnet',default='dotnet');p.add_argument('--out',type=Path,default=HERE/'runtime-centerlines.json');a=p.parse_args();run(a.cache.resolve(),a.dotnet,a.out)
