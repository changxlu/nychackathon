import fs from 'node:fs';
import { MeshoptSimplifier as S } from 'meshoptimizer/simplifier';
await S.ready;
const items = JSON.parse(fs.readFileSync(0,'utf8'));
const out = {};
for (const {name,idx,pos,nrm,locked,target,nweight} of items) {
 if(name==='grasper_handle') {
  const F=new Uint32Array(idx), P=new Float32Array(pos), N=new Float32Array(nrm);
  const [count,err]=S.simplifyWithUpdate(F,P,3,N,3,[nweight,nweight,nweight],new Uint8Array(locked),target*3,1.0,[]);
  out[name]={indices:Array.from(F.subarray(0,count)),points:Array.from(P),normals:Array.from(N)};continue;
 }
 const [tri,err] = S.simplifyWithAttributes(new Uint32Array(idx),new Float32Array(pos),3,new Float32Array(nrm),3,[nweight,nweight,nweight],new Uint8Array(locked),target*3,1.0,[]);
 out[name] = Array.from(tri);
}
console.log(JSON.stringify(out));
