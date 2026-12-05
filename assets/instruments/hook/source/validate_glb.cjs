// Local Khronos validation. Supply the pinned npm dependency locally or via NODE_PATH.
'use strict';
const fs=require('node:fs'),path=require('node:path'),v=require('gltf-validator');
async function main(){
 const d=path.resolve(__dirname,'..'), out=path.join(d,'companion','verification');
 if(v.version()!=='2.0.0-dev.3.10')throw Error('Use gltf-validator 2.0.0-dev.3.10');
 for(const p of ['hook.glb','companion/proxy_reference.glb']){
  const nm=path.basename(p), data=fs.readFileSync(path.join(d,p)),r=await v.validateBytes(new Uint8Array(data),{uri:nm,format:'glb',maxIssues:0,writeTimestamp:false});
  fs.writeFileSync(path.join(out,'khronos_'+nm.slice(0,-4)+'.json'),JSON.stringify(r,null,2)+'\n');console.log(nm,JSON.stringify(r.issues));
  if(r.issues.numErrors || r.issues.numWarnings || r.issues.truncated)process.exitCode=1;
 }
}
main().catch(e=>{console.error(e);process.exitCode=1});
