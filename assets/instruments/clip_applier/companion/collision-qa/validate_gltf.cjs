/* Read-only independent official validation. Install pinned npm gltf-validator outside the package.
   node validate_gltf.cjs /path/to/clip_applier.glb /path/to/proxy_reference.glb
   Writes JSON to stdout. No local companion outputs or npm packages are modified. */
'use strict';
const fs=require('node:fs'), path=require('node:path'),crypto=require('node:crypto'),gltf=require('gltf-validator');
(async()=>{const reports=[];for(const f of process.argv.slice(2)) {
 const b=fs.readFileSync(f);const r=await gltf.validateBytes(new Uint8Array(b),{uri:path.basename(f),format:'glb',maxIssues:1000,writeTimestamp:false});
 reports.push({file:path.basename(f),sha256:crypto.createHash('sha256').update(b).digest('hex'),official_report:r});if(r.issues.numErrors||r.issues.numWarnings)process.exitCode=1;
}if(!reports.length)throw new Error('provide one or more GLB paths');console.log(JSON.stringify({validator:'KhronosGroup/glTF-Validator, npm gltf-validator',version:gltf.version(),reports},null,2));})().catch(e=>{console.error(e);process.exitCode=1;});
