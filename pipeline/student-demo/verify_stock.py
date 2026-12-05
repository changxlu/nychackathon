#!/usr/bin/env python3
"""Compile this checkout's stock discovery and file gate (.NET 8). No overlay, release, web, case or Unity."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import launch

CORE = 'unity/Assets/Scripts/Core/'
RUN = 'unity/Assets/Scripts/Runtime/'
CSPROJ = '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>'
PROGRAM = '''using System; using System.IO; using System.Text; using System.Linq;
using System.Collections.Generic; using System.Security.Cryptography; using System.Text.Json; using SurgSim;
class Stock {
CHECK_FILE_BODY
static int Main(string[] args) {
    var root=args[0]; var problems=new List<string>(); var notes=new List<string>();
    var specs=ToolSpec.Discover(root,problems,notes); var rows=new List<object>();
    foreach(var spec in specs) {
        var error=CheckFile(spec.VisualPath,true);
        var state=error==null?"GLB":error.StartsWith("missing file:")?"missing":error.Contains("LFS pointer")?"pointer":"invalid";
        var sha=error==null?Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(spec.VisualPath))).ToLowerInvariant():null;
        foreach(var id in spec.ToolIds) rows.Add(new { id, path=Path.GetRelativePath(root,spec.VisualPath).Replace(Path.DirectorySeparatorChar,'/'), spec.Inferred, state, sha });
    }
    Console.WriteLine(JsonSerializer.Serialize(new { problems=problems.Count, rows })); return 0;
}}
'''

def main():
    repo = Path.cwd().resolve()
    loader = (repo/(RUN+'Instruments/ToolModelLoader.cs')).read_bytes()
    key = RUN+'Instruments/ToolModelLoader.cs'
    launch.require(launch.digest(loader) in (launch.B_SOURCE[key], launch.PREVIOUS_SOURCE[key]), 'unqualified loader')
    src = loader.decode()
    method = src[src.index('        static string CheckFile('):src.index('        static string F(')]
    with tempfile.TemporaryDirectory(prefix='read-real-stock-') as temp:
        work = Path(temp)
        (work/'ReadStock.csproj').write_text(CSPROJ)
        (work/'NuGet.Config').write_text('<configuration><packageSources><clear/></packageSources></configuration>')
        for name in (CORE+'Ids.cs', CORE+'TelemetryLines.cs', RUN+'Playback/SessionRecording.cs', RUN+'Instruments/ToolSpec.cs'):
            (work/Path(name).name).write_bytes((repo/name).read_bytes())
        (work/'Program.cs').write_text(PROGRAM.replace('CHECK_FILE_BODY', method))
        exe = os.environ.get('DOTNET', 'dotnet')
        env = dict(os.environ, DOTNET_CLI_HOME=temp, DOTNET_CLI_TELEMETRY_OPTOUT='1', DOTNET_NOLOGO='true')
        subprocess.run([exe, 'build', '--nologo', '--configfile', 'NuGet.Config', '-p:NuGetAudit=false'], cwd=work, env=env, check=True)
        result = json.loads(subprocess.check_output([exe, str(work/'bin/Debug/net8.0/ReadStock.dll'),
                                                     str(repo/'assets/instruments')], env=env, text=True))
    rows = result['rows']
    good = [r for r in rows if not r['Inferred'] and r['state']=='GLB' and launch.SLOTS.get(r['id'])==r['path']
            and launch.PINS.get(r['path'])==r['sha']]
    for r in rows:
        print(r['id'], r['path'], r['state'], r['sha'] or '-')
    print(f"ACTUAL STOCK: {len({r['path'] for r in good})}/4 full files, {len(good)}/5 matching slots; discovery problems={result['problems']}. No Unity run.")
    return 0 if len(good)==len(rows)==5 and {r['id'] for r in good}==set(launch.SLOTS) and result['problems']==0 else 3

if __name__ == '__main__':
    raise SystemExit(main())
