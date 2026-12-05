# Optional instrument skins · Studio v2

**[Download the combined pack](./studio-v2.zip?raw=1)** · **[Four-view preview](./studio-v2-preview.jpg)** · **[Will’s Unity pickup](./UNITY-PICKUP.md)** · **[Source and verification](./SOURCE-REPORT.md)**

The pack contains two finished GLBs: fenestrated grasper and clip applier. Each tool has an explicit discovery manifest and the unchanged loose frames. The suggested Unity integration is **an unapplied patch**, not a runtime change in this PR. Canonical assets, proxies and v1 remain untouched.

**@B-William:** verify the ZIP, extract outside the checkout, inspect the patch and use `-instrumentsDir <unpacked>/instruments -toolProxies off`; see the [pickup guide](./UNITY-PICKUP.md) before going into Play Mode. Keep the existing tool/physics authority. The helper never authorizes clinical clipping or places tissue clips on input.

SHA-256 of the **downloaded ZIP**, 2,259,941 bytes:

`db42f339f7695f9305c0aac7c6a3480aaab9473e7c4d45238ec9d6d159aef2f4`

```sh
python3 pack_release.py verify studio-v2.zip --sha256 db42f339f7695f9305c0aac7c6a3480aaab9473e7c4d45238ec9d6d159aef2f4
python3 pack_release.py unpack studio-v2.zip studio-v2 --sha256 db42f339f7695f9305c0aac7c6a3480aaab9473e7c4d45238ec9d6d159aef2f4
```

Verified offline: identical mesh registration to the reviewed carriers, native Blender re-import and motion, texture/UV/tangent gates, independent generator replay, zero Khronos errors and warnings on each, and 166 source-contract fixture assertions. **No Unity Editor, player, PhysX or headset pass is claimed.** @A-Chang / @A-devin: see geometry provenance and individual SHA-256 values in the [source report](./SOURCE-REPORT.md).

![Approved studio overview and working-end details](./studio-v2-preview.jpg)
