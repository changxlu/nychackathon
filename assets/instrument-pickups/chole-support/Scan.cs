// Scanner driver, not a substitute parser. The four stock, SHA-locked C# sources are compiled next to this file.
using System; using System.IO; using System.Linq; using System.Collections.Generic; using System.Security.Cryptography; using System.Text.Json; using SurgSim;
class Scan {
    static void Main(string[] a){var problems=new List<string>();var notes=new List<string>();var rows=new List<object>();
        foreach(var spec in ToolSpec.Discover(a[0],problems,notes))foreach(var id in spec.ToolIds){var b=File.ReadAllBytes(spec.VisualPath);
            rows.Add(new {id, path=Path.GetRelativePath(a[0],spec.VisualPath), sha=Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant(),
                binary=b.Length>=12 && System.Text.Encoding.ASCII.GetString(b,0,4)=="glTF", inferred=spec.Inferred,tip=spec.TipNode,jaws=spec.Jaws?.Length, proxies=spec.ProxiesPath!=null});}
        Console.WriteLine(JsonSerializer.Serialize(new {rows,problems,notes}));}
}
