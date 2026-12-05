// Read-only Unity CLI script-eval snippet; keep outside Unity Assets. Not a runtime component.
// Run in the student chole task, with normal input unblocked. It does not press a key, attach, rescan, or write a file.
// The five slot hashes are independent of which two hands are visible. Repeat after normal right-hand G/H/X/C.
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using SurgSim;
using SurgSim.Shell;
using UnityEngine;

var l = ToolModelLoader.Instance; var r = InstrumentRack.Instance; var c = CholeCvsTask.Instance; var sh = AppShell.Instance;
if (!Application.isPlaying || l == null || l.Scanning || r == null || !r.Ready || c == null || !c.Active || c.Busy ||
    sh == null || sh.Current != AppShell.ShellScreen.Task || !ShellState.Active || ShellState.BlockWorldInput)
    return "WAIT: use the student Home to start lap chole practice, close menus, wait for the running scene and tool loader.";
var ids = new[]{"grasper_L","grasper_R","hook","scissors","clip_applier"};
var files = new[]{"grasper/grasper_closed.glb","grasper/grasper_closed.glb","hook/hook.glb","scissors/scissors.glb","clip_applier/clip_applier_loader.glb"};
var hashes = new[]{"742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e","742323c70b0350ac61045e561854599f7ca0724a432688e70e6b00025bbc195e","7b47ea4c072eca259ae7d6bf1fef5c3a02a370ef9d04b8638804702bb410ee85","cb07db253de5092560ab8da08990a166f0a64d0ca382c1f09224e939a725f6c1","6ed9b86e047492de38d3901625a9043c4a4ba42d2048b1a3837dc920f155acfa"};
if (string.IsNullOrEmpty(l.ScannedDir) || string.IsNullOrEmpty(ToolModelLoader.InstrumentsDir)) return "FAIL no effective instrument directory";
var root = Path.GetFullPath(l.ScannedDir).TrimEnd(Path.DirectorySeparatorChar);
bool ok = root == Path.GetFullPath(ToolModelLoader.InstrumentsDir).TrimEnd(Path.DirectorySeparatorChar) && l.ProxyMode.ToString() == "Off" && l.Problems.Count == 0 && l.Slots.Count == ids.Length;
var sb = new StringBuilder().AppendLine($"UTC={DateTime.UtcNow:o} Unity={Application.unityVersion} process={System.Diagnostics.Process.GetCurrentProcess().Id} frame={Time.frameCount} screen={sh.Current} task=chole_cvs running={c.Running} proxies={l.ProxyMode} slots={l.Slots.Count} problems={l.Problems.Count}");
// Redact a host's absolute username/path from public evidence; use relative asset paths plus hashes below.
for (int i=0; i<ids.Length; ++i) {
    var s=l.Find(ids[i]); var model=s?.Model; string path=s?.Spec?.VisualPath, digest="missing";
    try { if (!string.IsNullOrEmpty(path)) using (var f=File.OpenRead(path)) using (var h=SHA256.Create()) digest=BitConverter.ToString(h.ComputeHash(f)).Replace("-", "").ToLowerInvariant(); }
    catch (Exception e) {digest=e.GetType().Name;}
    bool pass=s!=null && s.Spec!=null && !s.Spec.Inferred && s.Spec.SpecPath!=null && model!=null && model.ToolId==ids[i] && model.Spec==s.Spec && model.JawCount==(ids[i]=="hook" ? 0 : 2) &&
        s.Attached && s.Host!=null && model.Proxies==null && model.LoadedRaised && model.transform.parent==s.Host.transform && s.Error==null && s.Waiting==null &&
        path==Path.Combine(root,files[i].Replace('/',Path.DirectorySeparatorChar)) && digest==hashes[i];
    string reportPath=path==null ? "missing" : path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.Ordinal) ? path.Substring(root.Length+1) : "OUTSIDE CATALOG";
    sb.AppendLine($"SLOT {ids[i]} source={reportPath} sha256={digest} modelInstance={model?.GetInstanceID()} attached={s?.Attached} jaws={model?.JawCount} {(pass ? "OK" : "FAIL")}"); ok &= pass;
}
if (c.Left==null || c.Right==null || c.Left==c.Right || c.Left.ToolId!="grasper_L" || c.Right.ToolId!="grasper_R") {
    sb.AppendLine("HAND FAIL left/right grasper identities"); ok=false;
}
foreach (var g in new[]{c.Left,c.Right}) {
    if (g==null) {sb.AppendLine("HAND FAIL missing grasper host");ok=false;continue;}
    var held=r.HeldBy(g); Component host=held!=null ? (Component)held : g; string id=((ITelemetryTool)host).ToolId;
    var s=l.Find(id); var model=s?.Model;
    int enabled=model==null ? 0 : model.GetComponentsInChildren<Renderer>(false).Count(x=>x.enabled && !x.forceRenderingOff && x.gameObject.activeInHierarchy);
    bool primitives=held!=null ? host.transform.Find("Visual")!=null : new[]{"Shaft","JawUpper/Blade","JawLower/Blade"}.Any(n=>{var t=g.transform.Find(n); var p=t==null ? null : t.GetComponent<Renderer>(); return p==null || p.enabled;});
    bool pass=ids.Contains(id) && s!=null && s.Host==host && model!=null && model.transform.parent==host.transform && model.gameObject.activeInHierarchy && enabled>0 && !primitives && model.JawSource==(ITelemetryTool)host;
    // Sample real hinge transforms against the host's commanded value; repeat after input settles.
    if (model!=null && model.JawCount>0) {
        var commanded=((ITelemetryTool)host).Jaw;
        pass &= Mathf.Abs(model.JawOpen-commanded)<0.01f && Enumerable.Range(0,model.JawCount).All(j=>
            model.JawNode(j)!=null && Quaternion.Angle(model.JawNode(j).localRotation,model.JawLocalRotation(j,commanded))<0.2f);
    }
    string jawPose=(model==null || model.JawCount==0) ? "rigid-or-absent" : string.Join(",",Enumerable.Range(0,model.JawCount).Select(j=>model.JawNode(j)==null ? "missing" : Quaternion.Angle(model.JawNode(j).localRotation,model.JawLocalRotation(j,0f)).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)));
    sb.AppendLine($"HAND {g.ToolId} holding={id} enabledModelRenderers={enabled} primitiveFallback={primitives} inputJaw={((ITelemetryTool)host).Jaw:F3} modelJaw={model?.JawOpen:F3} jawNodeDegreesFromClosed={jawPose} {(pass ? "OK" : "FAIL")}");ok &= pass;
}
return sb.Append(ok ? "PASS SNAPSHOT (only the two HAND rows were equipped; no claim about occlusion or headset)" : "FAIL SNAPSHOT").ToString();
