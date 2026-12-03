// Merge Tripo MCP per-clip animation GLBs (momo_anim_*.glb) into the rigged model as one uncompressed GLB.
// Usage (needs @gltf-transform/core, extensions, functions 4.1.1 and meshoptimizer 0.22.0):
//   node Tools/carbon/merge_tripo_anims.mjs ArchivedModels/momo-source Assets/Models/toon-momo.glb
//   python3 Tools/carbon/flatten_root_motion.py Assets/Models/toon-momo.glb Walk Run jump Attack cheer dance Idle
import { NodeIO } from '@gltf-transform/core';
import { ALL_EXTENSIONS } from '@gltf-transform/extensions';
import { dequantize, prune } from '@gltf-transform/functions';
import { MeshoptDecoder } from 'meshoptimizer';
const [src, out] = process.argv.slice(2);
await MeshoptDecoder.ready;
const io = new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({ 'meshopt.decoder': MeshoptDecoder });
const doc = await io.read(`${src}/momo_rigged.glb`);
await doc.transform(dequantize());
for (const ext of doc.getRoot().listExtensionsUsed()) if (/meshopt|quantization/.test(ext.extensionName)) ext.dispose();
const root = doc.getRoot(), buffer = root.listBuffers()[0];
const byName = new Map(root.listNodes().map(n => [n.getName(), n]));
const clips = { idle: 'Idle', walk: 'Walk', run: 'Run', jump: 'jump', slash: 'Attack', cheer: 'cheer', dance_01: 'dance' };
for (const [file, name] of Object.entries(clips)) {
  const a = await io.read(`${src}/momo_anim_${file}.glb`);
  const anim = a.getRoot().listAnimations()[0];
  const dst = doc.createAnimation(name);
  const cache = new Map();
  const copy = acc => {
    if (!cache.has(acc)) cache.set(acc, doc.createAccessor().setType(acc.getType()).setArray(acc.getArray().slice()).setBuffer(buffer));
    return cache.get(acc);
  };
  let n = 0;
  for (const ch of anim.listChannels()) {
    const target = byName.get(ch.getTargetNode()?.getName());
    if (!target) continue;
    const s = ch.getSampler();
    const ds = doc.createAnimationSampler().setInput(copy(s.getInput())).setOutput(copy(s.getOutput())).setInterpolation(s.getInterpolation());
    dst.addSampler(ds).addChannel(doc.createAnimationChannel().setTargetNode(target).setTargetPath(ch.getTargetPath()).setSampler(ds));
    n++;
  }
  const t = anim.listSamplers()[0].getInput().getArray();
  console.log(name, n, 'channels', t[t.length - 1].toFixed(2), 's');
}
await doc.transform(prune({ keepLeaves: true }));
await io.write(out, doc);
