const { chromium } = require('playwright');const fs=require('fs');const CLIPS=require('./momo_custom_clips.js');
(async()=>{const b=await chromium.launch({args:['--use-gl=swiftshader','--enable-unsafe-swiftshader']});const p=await b.newPage();
await p.route('https://cdn.jsdelivr.net/npm/three@0.160.0/**',r=>{const u=new URL(r.request().url());r.fulfill({path:'/tmp/momo/node_modules/three/'+u.pathname.split('three@0.160.0/')[1],contentType:'application/javascript'})});
await p.goto('http://localhost:8765/t.html');await p.waitForFunction(()=>window.load);await p.evaluate(()=>window.load('flat.glb'));
const out=await p.evaluate((CLIPS)=>{const T=window.THREE,D=Math.PI/180;const sc=window.g.scene;sc.updateMatrixWorld(true);
 const bones=[];sc.traverse(o=>{if(o.isBone)bones.push(o)});
 const rw=new Map(),rl=new Map();bones.forEach(o=>{rw.set(o.name,o.getWorldQuaternion(new T.Quaternion()));rl.set(o.name,o.quaternion.clone())});
 const hip=sc.getObjectByName('Hip');const hip0=hip.position.clone();const hipParentQ=hip.parent.getWorldQuaternion(new T.Quaternion()).invert();
 const ss=x=>x*x*(3-2*x);
 const res={};
 for(const [name,c] of Object.entries(CLIPS)){const fps=30,n=Math.round(c.dur*fps)+1;const times=[];const rot={};bones.forEach(o=>rot[o.name]=[]);const hp=[];
  for(let i=0;i<n;i++){const t=Math.min(c.dur,i/fps);times.push(t);let k=0;while(k<c.keys.length-2&&t>c.keys[k+1][0])k++;
   const [t0,a]=c.keys[k],[t1,bb]=c.keys[k+1];const u=ss(Math.max(0,Math.min(1,(t-t0)/(t1-t0))));
   const val=(key)=>{const x=a[key]||[0,0,0],y=bb[key]||[0,0,0];return x.map((v,j)=>v+(y[j]-v)*u)};
   for(const o of bones){const e=val(o.name);let q;
    if(e[0]||e[1]||e[2]){const d=new T.Quaternion().setFromEuler(new T.Euler(e[0]*D,e[1]*D,e[2]*D,'XYZ'));
      const pw=o.parent&&rw.has(o.parent.name)?rw.get(o.parent.name):o.parent.getWorldQuaternion(new T.Quaternion());
      q=pw.clone().invert().multiply(d).multiply(rw.get(o.name));}else q=rl.get(o.name);
    rot[o.name].push(q.x,q.y,q.z,q.w)}
   const h=val('hip');const off=new T.Vector3(...h).applyQuaternion(hipParentQ);hp.push(hip0.x+off.x,hip0.y+off.y,hip0.z+off.z)}
  res[name]={times,rot,hip:hp}}
 return res},CLIPS);
fs.writeFileSync('momo_baked.json',JSON.stringify(out));console.log(Object.keys(out));await b.close()})();
