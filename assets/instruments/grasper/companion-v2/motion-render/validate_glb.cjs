#!/usr/bin/env node
/* Generic, read-only wrapper for self-contained GLBs. npm ci in this folder,
 * or set MOTION_NPM_ROOT to a directory containing package.json + node_modules.
 * Usage: node validate_glb.cjs model.glb resulting-report.json
 * Exit: 0=no errors, 1=validator errors, 2=run/IO error. All severities kept. */
"use strict";
const fs = require("node:fs"),
  path = require("node:path"),
  crypto = require("node:crypto");
const from = require("node:module").createRequire(
  path.resolve(process.env.MOTION_NPM_ROOT || __dirname, "package.json"),
);
async function run() {
  const [src, dst] = process.argv.slice(2);
  if (
    !src ||
    !dst ||
    path.resolve(src) === path.resolve(dst) ||
    !/\.json$/i.test(dst)
  )
    throw Error("Usage: node validate_glb.cjs input.glb new-report.json");
  const v = from("gltf-validator"),
    buf = fs.readFileSync(src);
  const report = await v.validateBytes(new Uint8Array(buf), {
    uri: path.basename(src),
    format: "glb",
    maxIssues: 0,
    writeTimestamp: false,
  });
  // Keep the official report verbatim; store run context outside it. No filtering,
  // severity overrides, issue ignore-lists or packet-sensitive truncation.
  fs.writeFileSync(dst, JSON.stringify(report, null, 2) + "\n");
  console.log(
    JSON.stringify({
      file: path.basename(src),
      sha256: crypto.createHash("sha256").update(buf).digest("hex"),
      size_bytes: buf.length,
      validator: v.version(),
      node: process.version,
      errors: report.issues.numErrors,
      warnings: report.issues.numWarnings,
      infos: report.issues.numInfos,
      hints: report.issues.numHints,
      truncated: report.issues.truncated,
      report: path.basename(dst),
    }),
  );
  if (report.issues.truncated) throw Error("Official report truncated");
  if (report.issues.numErrors) process.exitCode = 1;
}
run().catch((e) => {
  console.error(e);
  process.exitCode = 2;
});
