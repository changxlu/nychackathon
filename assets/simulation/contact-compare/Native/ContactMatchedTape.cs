// Optional editor-only diagnostic. Actual #188 unscored room/case/loader/rack + production pose writers.
// It tests a frozen neutral-case, passive right-hand drive BEFORE retraction, not full task completion.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SurgSim;
using UnityEngine;

public static class ContactMatchedTape
{
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static string F(float v) { return v.ToString("R",Inv); }
    static string V(Vector3 v) { return F(v.x)+","+F(v.y)+","+F(v.z); }
    static string Q(Quaternion q) { return F(q.x)+","+F(q.y)+","+F(q.z)+","+F(q.w); }
    static string Digest(byte[] b) { using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(b)).Replace("-","").ToLowerInvariant(); }
    public static string InputHash, SceneHash, InitialPose; public static int Rows; public static bool Complete;
    static string DrawnCase(CholeScene s)
    {
        var lines=new List<string>();
        foreach(var anatomy in s.Case.Structures)
            foreach(var f in anatomy.GetComponentsInChildren<MeshFilter>(true)){
                var c=f.GetComponent<MeshCollider>(); if(!c || c.sharedMesh==null)continue; // original geometry, not trigger patches
                var rend=f.GetComponent<Renderer>(); var t=f.transform;
                lines.Add(anatomy.Id+":"+f.sharedMesh.vertexCount+":"+(rend && rend.enabled && rend.gameObject.activeInHierarchy)+":"+V(t.position)+":"+Q(t.rotation)+":"+V(t.lossyScale));
            }
        lines.Sort(StringComparer.Ordinal);return string.Join("\n",lines);
    }
    public static IEnumerator Sample(DemoFlow d)
    {
        var dir=Directory.GetParent(Application.dataPath).Parent.FullName;
        var b=File.ReadAllBytes(Path.Combine(dir,"matched-native-input.csv")); InputHash=Digest(b);
        var input=Encoding.ASCII.GetString(b).Trim().Split('\n');
        bool stock=RepoPaths.HasFlag("-stockDemoContact");
        var host=d.GetComponent<DemoContactHost>();
        if(!host) host=UnityEngine.Object.FindAnyObjectByType<DemoContactHost>();
        if(!stock && (!host || !host.BothPlaced))throw new InvalidOperationException("Finite production writer never placed both hands.");
        if(!stock){yield return host.PrepareExchange("clip_applier");if(!host.ExchangeReady)throw new InvalidOperationException("Finite exchange impossible at this original port.");}
        var eq=typeof(DemoFlow).GetMethod("Equip",BindingFlags.Instance|BindingFlags.NonPublic);
        var tool=(InstrumentBase)eq.Invoke(d,new object[]{"clip_applier"});
        if(!tool || tool.ToolId!="clip_applier")throw new InvalidOperationException("Actual rack did not equip clip applier.");
        if(!stock){host.Equip(tool);host.Patch(tool,null,Vector3.zero);host.ReplayDeltaSeconds=1f/60f;} // explicit neutral, no permit
        yield return null; // validate the exchanged shape before logging the first request
        if(!stock && !host.BothPlaced)throw new InvalidOperationException("Finite exchange failed.");
        var sc=d.Chole.Scene; var root=sc.Case.transform; var port=tool.Pivot;
        if(input.Length!=475)throw new FormatException("Pinned native input must contain exactly 474 samples.");
        var start=input[1].Split(',');var home=root.TransformPoint(new Vector3(float.Parse(start[1],Inv),float.Parse(start[2],Inv),float.Parse(start[3],Inv)));
        // Allow the actual old/new writer to settle after a certified exchange. Both arms get
        // the same 120 pre-roll requests; no transform, port, permitted body or organ is altered.
        for(int k=0;k<120;k++){
            if(stock)tool.TargetPosition=home;else host.SetGoal(tool,home);
            yield return null;
            if(!tool||!tool.Visible||!tool.gameObject.activeInHierarchy||(stock?!tool.enabled:(!host.BothPlaced||tool.enabled||host.LastFailure!=null)))throw new InvalidOperationException("Could not present the shared pre-roll.");
        }
        if(Vector3.Distance(tool.transform.position,home)>0.000001f)throw new InvalidOperationException("The neutral comparison home is not physically shared; do not compare different starts.");
        InitialPose=V(tool.transform.position)+","+Q(tool.transform.rotation)+","+F(tool.Jaw);
        string scene=DrawnCase(sc);SceneHash=Digest(Encoding.UTF8.GetBytes(scene+"\nport:"+V(port)+"\nroot:"+V(root.position)+":"+Q(root.rotation)));
        var lines=new List<string>{"row,request_x,request_y,request_z,drawn_x,drawn_y,drawn_z,rot_x,rot_y,rot_z,rot_w,port_x,port_y,port_z,jaw,mode"};
        int expected=0;
        for(int i=1;i<input.Length;i++){
            string[] c=input[i].Trim().Split(','); if(c.Length!=4 || int.Parse(c[0],Inv)!=expected++)throw new FormatException("Unordered native tape row.");
            Vector3 point=root.TransformPoint(new Vector3(float.Parse(c[1],Inv),float.Parse(c[2],Inv),float.Parse(c[3],Inv)));
            if(stock)tool.TargetPosition=point; else host.SetGoal(tool,point);
            int before=Time.frameCount; yield return null; // prior row's actual LateUpdate has completed
            if(Time.frameCount!=before+1 || !tool || !tool.Visible || !tool.gameObject.activeInHierarchy || !d.Chole.PartsPaused || (TelemetryHub.Instance!=null&&TelemetryHub.Instance.TaskRunning))throw new InvalidOperationException("Missing draw, step or owner; unmatched native replay.");
            if(tool.Pivot!=port || DrawnCase(sc)!=scene)throw new InvalidOperationException("Unmatched anatomy/port on an intermediate measured frame.");
            if(stock?!tool.enabled:(!host.BothPlaced||tool.enabled||host.LastFailure!=null)) throw new InvalidOperationException("Wrong production writer or rejected frame.");
            lines.Add((i-1)+","+V(point)+","+V(tool.transform.position)+","+Q(tool.transform.rotation)+","+V(tool.Pivot)+","+F(tool.Jaw)+","+(stock?"stock":"finite"));
        }
        if(DrawnCase(sc)!=scene||tool.Pivot!=port)throw new InvalidOperationException("Case or port moved during frozen replay.");
        File.WriteAllLines(Path.Combine(dir,"native-pose.csv"),lines.ToArray());Rows=expected;Complete=true;
    }
}
