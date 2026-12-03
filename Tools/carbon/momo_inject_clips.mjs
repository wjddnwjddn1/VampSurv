import { NodeIO } from '@gltf-transform/core';import { ALL_EXTENSIONS } from '@gltf-transform/extensions';import fs from 'fs';
const [inp,out]=process.argv.slice(2);const io=new NodeIO().registerExtensions(ALL_EXTENSIONS);const doc=await io.read(inp);const root=doc.getRoot();const buf=root.listBuffers()[0];
const baked=JSON.parse(fs.readFileSync('momo_baked.json'));const nodes=new Map(root.listNodes().map(n=>[n.getName(),n]));
for(const [name,c] of Object.entries(baked)){root.listAnimations().filter(a=>a.getName()===name).forEach(a=>{a.listSamplers().forEach(s=>{s.getInput()?.dispose();s.getOutput()?.dispose()});a.dispose()});
 const an=doc.createAnimation(name);const input=doc.createAccessor().setType('SCALAR').setArray(new Float32Array(c.times)).setBuffer(buf);
 const add=(node,path,type,arr)=>{const s=doc.createAnimationSampler().setInput(input).setOutput(doc.createAccessor().setType(type).setArray(new Float32Array(arr)).setBuffer(buf)).setInterpolation('LINEAR');an.addSampler(s).addChannel(doc.createAnimationChannel().setTargetNode(node).setTargetPath(path).setSampler(s))};
 for(const [b,arr] of Object.entries(c.rot))add(nodes.get(b),'rotation','VEC4',arr);
 add(nodes.get('Hip'),'translation','VEC3',c.hip);console.log(name,c.times.length,'frames')}
await io.write(out,doc);
