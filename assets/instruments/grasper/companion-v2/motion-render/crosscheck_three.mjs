#!/usr/bin/env node
/* Independent decoder + player, not an exporter. Compare all rendered vertices
 * and unit normals in the named root frame using real GLTFLoader/AnimationMixer.
 * Python supplies its independently derived float64 reference stream from the audit;
 * frozen<->animated endpoint comparisons use only Three.js's own imported data. */
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath, pathToFileURL } from "node:url";
import { createRequire } from "node:module";
import crypto from "node:crypto";
const here = path.dirname(fileURLToPath(import.meta.url));
const req = createRequire(
  path.join(path.resolve(process.env.MOTION_NPM_ROOT || here), "package.json"),
);
const { GLTFLoader } = await import(
  pathToFileURL(req.resolve("three/addons/loaders/GLTFLoader.js")).href
);
// Use the same ESM Three.js build GLTFLoader imports rather than creating a second engine.
const THREE = await import(
  pathToFileURL(
    path.join(path.dirname(req.resolve("three")), "three.module.js"),
  ).href
);
const [frozen, animated, streamdir, destination] = process.argv.slice(2);
if (!destination || !/\.json$/i.test(destination))
  throw Error(
    "Usage: node crosscheck_three.mjs frozen.glb animated.glb temporary-cross-dir output.json",
  );
const check = (ok, s) => {
  if (!ok) throw Error(s);
};
const sha = (b) => crypto.createHash("sha256").update(b).digest("hex");
const load = async (file) => {
  const b = fs.readFileSync(file);
  return await new GLTFLoader().parseAsync(
    b.buffer.slice(b.byteOffset, b.byteOffset + b.byteLength),
    "",
  );
};
const A = await load(frozen),
  B = await load(animated);
check(
  A.animations.length === 0 && B.animations.length === 1,
  "animation count",
);
const layout = JSON.parse(
  fs.readFileSync(path.join(streamdir, "layout.json"), "utf8"),
);
const stream = fs.readFileSync(path.join(streamdir, "reference.bin"));
let at = 0;
const clip = B.animations[0];
check(clip.duration === 2 && clip.tracks.length === 2, "duration or tracks");
const mixer = new THREE.AnimationMixer(B.scene),
  act = mixer.clipAction(clip);
act.setLoop(THREE.LoopOnce, 1);
act.clampWhenFinished = true;
act.play();
const ra = A.scene.getObjectByName("grasper_root"),
  rb = B.scene.getObjectByName("grasper_root");
for (const [asset, root] of [
  [A, ra],
  [B, rb],
]) {
  const meshNodes = [];
  asset.scene.traverse((n) => {
    if (n.isMesh) meshNodes.push(n);
  });
  check(meshNodes.length === layout.instances.length, "instance count");
  for (const { index, name, parent } of layout.graph) {
    const o = asset.scene.getObjectByName(name);
    check(
      o &&
        (parent === null
          ? o === root
          : o.parent.name === layout.graph[parent].name),
      `wrong parent for node ${index}`,
    );
  }
}
A.scene.updateMatrixWorld(true);
function axisFrame(node, root) {
  return new THREE.Matrix4()
    .copy(root.matrixWorld)
    .invert()
    .multiply(node.matrixWorld);
}
function rawIdentical(a, b) {
  check(
    a.itemSize === b.itemSize &&
      a.count === b.count &&
      a.normalized === b.normalized &&
      a.array.constructor === b.array.constructor,
    "attribute type",
  );
  for (let i = 0; i < a.array.length; ++i)
    check(Object.is(a.array[i], b.array[i]), "attribute item differs");
}
const tempPos = new THREE.Vector3(),
  tempNorm = new THREE.Vector3();
const mats = [],
  items = layout.instances.map((e) => {
    const a = A.scene.getObjectByName(e.name),
      b = B.scene.getObjectByName(e.name);
    check(
      a.isMesh && b.isMesh && !a.isSkinnedMesh && !b.isSkinnedMesh,
      "rigid meshes expected",
    );
    const ap = a.geometry.getAttribute("position"),
      bp = b.geometry.getAttribute("position"),
      an = a.geometry.getAttribute("normal"),
      bn = b.geometry.getAttribute("normal");
    const ai = a.geometry.getIndex(),
      bi = b.geometry.getIndex();
    rawIdentical(ap, bp);
    rawIdentical(an, bn);
    rawIdentical(ai, bi);
    check(
      ap.count === e.vertex_count && ai.count === e.indices.length,
      "reader counts",
    );
    for (let i = 0; i < ai.count; ++i)
      check(
        ai.getX(i) === e.indices[i],
        `${e.name}: python vs three index order`,
      );
    for (const m of [
      "name",
      "metalness",
      "roughness",
      "side",
      "opacity",
      "transparent",
    ])
      check(a.material[m] === b.material[m], "material property");
    check(a.material.color.equals(b.material.color), "baseColor");
    mats.push({
      instance: e.name,
      loaded_material: b.material.name,
      metalness: b.material.metalness,
      roughness: b.material.roughness,
      opaque: !b.material.transparent && b.material.opacity === 1,
      front_side: b.material.side === THREE.FrontSide,
    });
    const ma = axisFrame(a, ra),
      na = new THREE.Matrix3().getNormalMatrix(ma);
    const base = new Float64Array(ap.count * 6);
    for (let i = 0; i < ap.count; i++) {
      tempPos
        .fromBufferAttribute(ap, i)
        .applyMatrix4(ma)
        .toArray(base, i * 6);
      tempNorm
        .fromBufferAttribute(an, i)
        .applyNormalMatrix(na)
        .toArray(base, i * 6 + 3);
    }
    return { e, b, bp, bn, bi, base };
  });
const end = [];
let maxP = 0,
  maxN = 0,
  maxAng = 0,
  maxGap = 0,
  total = 0;
const rows = [];
for (const sm of layout.samples) {
  mixer.setTime(sm.time);
  B.scene.updateMatrixWorld(true);
  const jl = B.scene.getObjectByName("grasper_jaw_left"),
    jr = B.scene.getObjectByName("grasper_jaw_right");
  const deg = (j) =>
    THREE.MathUtils.radToDeg(2 * Math.atan2(j.quaternion.x, j.quaternion.w));
  const l = B.scene.getObjectByName("left_contact_ref"),
    r = B.scene.getObjectByName("right_contact_ref");
  const gap =
    new THREE.Vector3()
      .setFromMatrixPosition(axisFrame(l, rb))
      .distanceTo(new THREE.Vector3().setFromMatrixPosition(axisFrame(r, rb))) *
    1000;
  maxAng = Math.max(
    maxAng,
    Math.abs(deg(jl) - sm.left_deg),
    Math.abs(deg(jr) + sm.left_deg),
  );
  maxGap = Math.max(maxGap, Math.abs(gap - sm.marker_gap_mm));
  let errP = 0,
    errN = 0,
    closureP = 0,
    closureN = 0,
    entries = 0,
    corners = 0;
  for (const { e, b, bp, bn, bi, base } of items) {
    const m = axisFrame(b, rb),
      norm = new THREE.Matrix3().getNormalMatrix(m);
    const pErr = new Float64Array(bp.count),
      nErr = new Float64Array(bp.count);
    for (let i = 0; i < bp.count; ++i) {
      const p = tempPos.fromBufferAttribute(bp, i).applyMatrix4(m),
        n = tempNorm.fromBufferAttribute(bn, i).applyNormalMatrix(norm);
      errP = Math.max(
        errP,
        Math.hypot(
          p.x - stream.readDoubleLE(at),
          p.y - stream.readDoubleLE(at + 8),
          p.z - stream.readDoubleLE(at + 16),
        ),
      );
      at += 24;
      errN = Math.max(
        errN,
        Math.hypot(
          n.x - stream.readDoubleLE(at),
          n.y - stream.readDoubleLE(at + 8),
          n.z - stream.readDoubleLE(at + 16),
        ),
      );
      at += 24;
      if (sm.time === 0 || sm.time === 2) {
        let k = i * 6;
        pErr[i] = Math.hypot(
          p.x - base[k],
          p.y - base[k + 1],
          p.z - base[k + 2],
        );
        nErr[i] = Math.hypot(
          n.x - base[k + 3],
          n.y - base[k + 4],
          n.z - base[k + 5],
        );
      }
    }
    if (sm.time === 0 || sm.time === 2) {
      for (let i = 0; i < bi.count; ++i) {
        const v = bi.getX(i);
        closureP = Math.max(closureP, pErr[v]);
        closureN = Math.max(closureN, nErr[v]);
      }
    }
    entries += bp.count;
    corners += bi.count;
  }
  total += entries;
  maxP = Math.max(maxP, errP);
  maxN = Math.max(maxN, errN);
  if (sm.time === 0 || sm.time === 2) {
    check(
      closureP === 0 && closureN === 0,
      "Three.js independent frozen vs played closure",
    );
    end.push({
      time_s: sm.time,
      drawn_corners: corners,
      position_entries: entries,
      max_frozen_to_animated_position_error_m: closureP,
      max_frozen_to_animated_unit_normal_error: closureN,
    });
  }
  if (sm.time === 0 || sm.time === 1 || sm.time === 2)
    rows.push({
      time_s: sm.time,
      left_deg: deg(jl),
      right_deg: deg(jr),
      marker_gap_mm: gap,
      python_world_position_max_error_m: errP,
      python_world_normal_max_error: errN,
    });
}
check(at === stream.length, "bad reference stream length");
check(
  maxP < 2e-9 && maxN < 2e-7 && maxAng < 2e-5 && maxGap < 3e-6,
  "Python-vs-Three tolerance exceeded " +
    JSON.stringify({ maxP, maxN, maxAng, maxGap }),
);
const report = {
  result: "PASS",
  node_version: process.version,
  three_revision: THREE.REVISION,
  three_npm_version: JSON.parse(
    fs.readFileSync(
      path.join(path.dirname(req.resolve("three")), "../package.json"),
      "utf8",
    ),
  ).version,
  loader: "GLTFLoader.parseAsync",
  player: "AnimationMixer; LoopOnce, clampWhenFinished",
  frozen_glb_sha256: sha(fs.readFileSync(frozen)),
  animated_glb_sha256: sha(fs.readFileSync(animated)),
  node_graph_parent_names_match: true,
  position_normal_and_index_arrays_match: true,
  python_three_all_index_streams_match: true,
  materials: mats,
  tracks: clip.tracks.map((t) => ({
    name: t.name,
    keys: t.times.length,
    type: t.ValueTypeName,
  })),
  time_samples: layout.samples.length,
  vertex_entries_crosschecked: total,
  unit_normal_entries_crosschecked: total,
  worst_python_to_three_position_delta_m: maxP,
  worst_python_to_three_unit_normal_delta: maxN,
  worst_python_to_three_local_jaw_angle_delta_deg: maxAng,
  worst_python_to_three_marker_gap_delta_mm: maxGap,
  endpoint_comparisons_entirely_within_three_loader: end,
  example_poses: rows,
};
fs.writeFileSync(destination, JSON.stringify(report, null, 2) + "\n");
console.log(
  JSON.stringify({
    result: report.result,
    samples: report.time_samples,
    entries: total,
    maxP,
    maxN,
    maxAng,
    maxGap,
  }),
);
