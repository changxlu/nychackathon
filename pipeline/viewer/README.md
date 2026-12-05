# Desktop anatomy explorer

From the repository root, fetch the case meshes and launch the viewer with Node.js 22.12 or later.

```sh
git lfs pull --include="assets/case_*/*.glb"
cd pipeline/viewer
npm ci
npm run dev
```

Open the local URL printed by Vite. Choose a case from the Case menu; the surfaces, structure controls, source slice and attribution change together, and the previous case's geometry and control settings are discarded. Every `assets/case_*/manifest.json` with a matching `pipeline/reference/<case_id>.png` appears in the menu. Use the mouse to inspect the selected case, hide individual structures, or adjust opacity to reveal the gallbladder against the liver. Reset view restores the initial camera. Every listed structure is read from the case manifest, with its origin shown alongside its control.

For an offline demo after dependency installation, run `npm run build` and `npm run preview`. The production build embeds the local case assets. The explorer runs entirely on the desktop and works with prepared surfaces. Raw scan ingestion and interactive instrument simulation are separate project components.

The Source CT panel opens the full-resolution axial slice from the same case. Orange outlines the liver and green outlines the gallbladder.
