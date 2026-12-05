// npm install --no-save gltf-validator@2.0.0-dev.3.10, or set NODE_PATH.
const fs=require('fs'),path=require('path'),crypto=require('crypto');const validator=require('gltf-validator');const root=path.resolve(__dirname,'..');
(async()=>{
 const summary={validator:validator.version(),upstream:'https://github.com/KhronosGroup/glTF-Validator',scope:'All three generated GLBs. No ignored codes, all severities, validation against actual binary bytes. Timestamps disabled for reproducibility.',files:[]};
 for(const name of ['models/scissors.glb','models/scissors_lod.glb','companion/proxy_reference.glb']){
  const base=path.basename(name);const bytes=fs.readFileSync(path.join(root,name));const report=await validator.validateBytes(new Uint8Array(bytes),{uri:base,maxIssues:100000,writeTimestamp:false});const obj={name,sha256:crypto.createHash('sha256').update(bytes).digest('hex'),version:report.validatorVersion,errors:report.issues.numErrors,warnings:report.issues.numWarnings,infos:report.issues.numInfos,hints:report.issues.numHints};summary.files.push(obj);fs.writeFileSync(path.join(root,'companion/collision-qa/khronos_'+base.replace('.glb','')+'.json'),JSON.stringify(report,null,2)+'\n');console.log(obj);if(obj.errors||obj.warnings||obj.infos||obj.hints)process.exitCode=1;
 }
 fs.writeFileSync(path.join(root,'evidence/khronos.json'),JSON.stringify(summary,null,2)+'\n');
})();
