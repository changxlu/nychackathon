# Studio v2.1 · optional laparoscopic instrument skins

**[Download the combined ZIP](./studio-v2.zip?raw=1)** · [Matched preview](./studio-v2-preview.jpg) · [Unity pickup](./UNITY-PICKUP.md) · [Independent QA](./SOURCE-REPORT.md)

The grasper and mounted clip-applier skins share the existing registration and discovery specs. The current optional material-preserving patch reuses William’s merged grasper host, rather than adding a second one. Neither model replaces collision geometry or enables clip placement. Import only the two GLBs via the extracted `instruments/` folder; keep source, evidence and physics references outside discovery. The [pickup guide](./UNITY-PICKUP.md) explains the disposable-checkout patch and owner-side Unity checks.

| Download | Identity |
|---|---|
| `studio-v2.zip` (stable filename) | **2,142,415 bytes** · SHA-256 `276f46ddd37725a7bc301ba53313dfb66423977e9184380e8654ea4bb49fd217` |
| Grasper | 957,668 bytes · `1a2ac3e17197c3cefee0662000c95dab3e963da4fc47b93c9a61961c6d65c0f4` |
| Clip applier | 841,972 bytes · `097f18ec78cf2173483a71ea83fa51bc197473facad069080ecd75abd6a3e59e` |

```sh
python3 pack_release.py verify studio-v2.zip --sha256 276f46ddd37725a7bc301ba53313dfb66423977e9184380e8654ea4bb49fd217
python3 pack_release.py unpack studio-v2.zip studio-v2.1 --sha256 276f46ddd37725a7bc301ba53313dfb66423977e9184380e8654ea4bb49fd217
```

The single Unity pickup includes 113 checksummed files plus their manifest. The [decoded physical-registration check](./evidence/physical-registration.json) and [lossless image proof](./evidence) are separately browsable. To recompute the pixel metrics (not required to use the skins), run `python3 qa/fetch_image_evidence.py /new/proof` from the extracted pickup. Add `--full-proof-zip /new/full-proof.zip` to reproduce the complete 124-file audit envelope exactly. The [previous, immutable v2 ZIP](https://raw.githubusercontent.com/changxlu/nychackathon/f8abbeba37c0292042394be75c7ce721df49212d/assets/instruments/optional-visuals/studio-v2/studio-v2.zip) remains the rollback: 2,259,941 bytes, SHA-256 `db42f339f7695f9305c0aac7c6a3480aaab9473e7c4d45238ec9d6d159aef2f4`.

![Matched before and approved grasper and clip renders at two working angles and a close-up](./studio-v2-preview.jpg)

Blender, Khronos and the source fixture passed for **these exact bytes**. No Unity Editor, Play Mode, GPU/player, PhysX or headset test is claimed; see [what is verified and what remains](./SOURCE-REPORT.md).
