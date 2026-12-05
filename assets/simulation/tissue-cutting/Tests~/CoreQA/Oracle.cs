using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Nych.Tissue;

partial class CoreQA
{
    static double RefError(Vector3 actual, double[] row, int k)
    { return Math.Max(Math.Abs(actual.X-row[k]), Math.Max(Math.Abs(actual.Y-row[k+1]),Math.Abs(actual.Z-row[k+2]))); }
    static Vector3 V(double[] a, int k) { return new Vector3((float)a[k],(float)a[k+1],(float)a[k+2]); }
    static void CheckHash(string dir,string file,string expected)
    {A(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(dir,file)))).ToLowerInvariant()==expected,"pinned oracle bytes: "+file);}
    static void Oracle(string dir, string outDir)
    {
        const double tolerance=2e-7;
        CheckHash(dir,"distance_vectors.csv","2f635d0bcf8e3becae993b756d14744ea4c0f0b8cae17d7b2e045ab5db4cb967");
        CheckHash(dir,"distance_inputs.csv","0a960e71ecd6adf06acdb25bdbc2641e1c2566a97acf4cdd125ae7bf16744af3");
        CheckHash(dir,"chain_convergence.csv","5f93e47d29c7fb3487573e938fd0a4aae038e3b4378af42db9f10fd5f3b12ac4");
        CheckHash(dir,"chain_input.json","4010d774fea1e68967c321ef4e9f2661a72caf59f9209c08bdd8cec53bc0ad4b");
        int vectors=0,snapshots=0;double maxChain=0,maxDisp=0,maxLam=0;
        var results=new List<string>{"id,max_axis_correction_error_m,lambda_error_kg_m,absolute_tolerance_each"};
        foreach(string line in File.ReadAllLines(Path.Combine(dir,"distance_vectors.csv")).Skip(1))
        {
            var a=line.Split(',').Skip(1).Select(s=>double.Parse(s,Inv)).ToArray();string name=line.Split(',')[0];
            Vector3 orig=V(a,0), orig1=V(a,3),p=orig,q=orig1;
            float lambda=(float)a[11],dt=(float)a[10],alpha=(float)a[9]/(dt*dt);
            DistanceProjection.Project(ref p,(float)a[6],ref q,(float)a[7],(float)a[8],alpha,ref lambda);
            double disp=Math.Max(RefError(p-orig,a,12),RefError(q-orig1,a,15)),lam=Math.Abs(lambda-a[18]);
            maxDisp=Math.Max(maxDisp,disp);maxLam=Math.Max(maxLam,lam);
            results.Add(string.Format(Inv,"{0},{1:E9},{2:E9},{3:E1}",name,disp,lam,tolerance));
            A(disp<=tolerance&&lam<=tolerance,"upstream edge: "+name);vectors++;
        }
        // Explicit four-node upstream graph, input bytes pinned above. Check retained multipliers across passes.
        Vector3[] x={Vector3.Zero,new Vector3(.011f,.004f,0),new Vector3(.021f,.008f,.003f),new Vector3(.032f,.007f,.002f)};
        float[] massInv={0,1.5f,.75f,2}, compliance={.00002f,.00003f,.00001f}, lambdas={0,0,0};int pass=0;
        foreach(string line in File.ReadAllLines(Path.Combine(dir,"chain_convergence.csv")).Skip(1))
        {
            double[] row=line.Split(',').Select(s=>double.Parse(s,Inv)).ToArray();int required=(int)row[0];
            while(pass<required){for(int e=0;e<3;e++) DistanceProjection.Project(ref x[e],massInv[e],ref x[e+1],massInv[e+1],.01f,compliance[e]/.0001f,ref lambdas[e]);pass++;}
            for(int i=0;i<4;++i) maxChain=Math.Max(maxChain,RefError(x[i],row,4+i*3));
            for(int i=0;i<3;++i) maxChain=Math.Max(maxChain,Math.Abs(lambdas[i]-row[16+i])); snapshots++;
        }
        A(vectors==13&&snapshots==6&&maxDisp<tolerance&&maxLam<tolerance&&maxChain<tolerance,"upstream numerical oracle tolerance/coverage");
        Log("fork distance: all 13 rows; max per-axis correction error {0:E7} m, max lambda error {1:E7} kg m; tolerance 2e-7 per quantity",maxDisp,maxLam);
        Log("coupled chain: {0} snapshots, max absolute position-component or multiplier error {1:E7} (m or kg m)",snapshots,maxChain);
        if(!string.IsNullOrEmpty(outDir))File.WriteAllLines(Path.Combine(outDir,"oracle-comparison.csv"),results);
    }
}
