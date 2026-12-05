"""Compile immutable, line-bounded visual expressions from B's classes against a scene recorder."""

import hashlib, json, os, shutil, subprocess, tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
LOCK = json.loads((HERE / "source-lock.json").read_text())


def read_pin(repo, path):
    data = subprocess.check_output(
        ["git", "-C", str(repo), "show", LOCK["commit"] + ":" + path]
    )
    digest = hashlib.sha256(data).hexdigest()
    if digest != LOCK["sha256"][path]:
        raise ValueError("unexpected source bytes: " + path)
    return data


def take(repo, name, *ranges):
    path = next(p for p in LOCK["sha256"] if p.endswith("/" + name + ".cs"))
    lines = read_pin(repo, path).decode("utf-8-sig").splitlines()
    return "\n".join("\n".join(lines[a - 1 : b]) for a, b in ranges) + "\n"


def capture(repo):
    t = lambda n, *rs: take(repo, n, *rs)
    f, b, s, c = (
        "LiverFanRetractor",
        "RetrievalBag",
        "SuctionIrrigator",
        "LaparoscopeCamera",
    )
    parts = [
        "abstract partial class InstrumentBase {",
        t("InstrumentBase", (25, 26)),
        "public void BuildVisual(Color color){",
        t("InstrumentBase", (127, 132)),
        "}}",
        "class " + f + " : InstrumentBase {",
        t(
            f,
            (78, 116),
            (125, 125),
            (180, 182),
            (184, 187),
            (194, 195),
            (197, 263),
            (301, 306),
        ),
        'public override void Pose(string state){_fan=state=="fanned"?1f:0f;ApplyFan();}}',
        "class " + b + " : InstrumentBase {",
        t(b, (59, 83), (92, 92), (100, 100), (107, 112), (184, 193), (195, 259)),
        "void MakeTranslucent(GameObject o){} // source alpha captured; no renderer",
        'public override void Pose(string st){State=st=="stowed"?BagState.Stowed:st=="open"?BagState.Open:BagState.Closed;_mouth=State==BagState.Open?1:0;ApplyVisuals();}}',
        "class " + s + " : InstrumentBase {",
        t(s, (47, 58), (74, 75), (84, 84), (102, 102), (139, 170)),
        "}} // omit external stream and components",
        "class " + c + " : InstrumentBase {",
        t(
            c,
            (70, 82),
            (89, 93),
            (104, 104),
            (109, 109),
            (119, 119),
            (161, 161),
            (212, 214),
            (277, 278),
            (282, 333),
        ),
        "// Fixed neutral basis: root +Z forward, +Y up, RollDeg at its source default. No world camera.",
        "var shaftFrame=Quaternion.Identity; var WrappedRoll=RollDeg; var ClampedLensAngle=LensAngleDeg; Quaternion roll,tilt;",
        t(c, (259, 260), (337, 338), (384, 393)),
        "}",
    ]
    with tempfile.TemporaryDirectory() as folder:
        tmp = Path(folder)
        (tmp / "Bodies.cs").write_text("\n".join(parts))
        shutil.copyfile(HERE / "SceneCapture.cs", tmp / "SceneCapture.cs")
        (tmp / "Capture.csproj").write_text(
            '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework></PropertyGroup></Project>'
        )
        (tmp / "NuGet.Config").write_text(
            "<configuration><packageSources><clear/></packageSources></configuration>"
        )
        net = os.environ.get("DOTNET", "dotnet")
        subprocess.run([net, "build", "-v:q", "-nologo"], cwd=tmp, check=True)
        subprocess.run(
            [net, str(tmp / "bin/Debug/net8.0/Capture.dll"), str(tmp / "poses.json")],
            check=True,
        )
        return json.loads((tmp / "poses.json").read_text())
