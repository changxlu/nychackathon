#!/usr/bin/env python3
"""Developer-only. Compile real released solver + kernel, drive with transforms from released GLB nodes. Not Unity."""
import argparse,pathlib,subprocess,tempfile,shutil,os,sys
P=pathlib.Path;a=argparse.ArgumentParser(description=__doc__);a.add_argument('project',type=P);a.add_argument('--dotnet',default='dotnet');v=a.parse_args();r=v.project.resolve()
with tempfile.TemporaryDirectory(prefix='Dextra replay ')as tmp:
 p=P(tmp);d=r/'Assets/Dextra/Runtime';assert (d/'Core/TissueSurface.cs').is_file() and (d/'Kernel/WorkingInteraction.cs').is_file()
 for f in [*sorted((d/'Core').glob('*.cs')),*sorted((d/'Kernel').glob('*.cs')),d/'DataGate.cs',d/'ModelPins.cs',P(__file__).with_name('Replay.cs')]:shutil.copyfile(f,p/f.name)
 (p/'Replay.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><ImplicitUsings>disable</ImplicitUsings><Nullable>disable</Nullable></PropertyGroup></Project>');(p/'NuGet.Config').write_text('<configuration><packageSources><clear /></packageSources></configuration>');env=dict(os.environ,DOTNET_CLI_TELEMETRY_OPTOUT='1',DOTNET_NOLOGO='1');subprocess.run([v.dotnet,'run','-c','Release','--project',str(p/'Replay.csproj'),'--',str(r/'PracticeData/instruments')],check=True,cwd=p,env=env)
