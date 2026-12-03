// Hand-keyed chibi clips for Momo (jump, cheer, Attack, Run) replacing the Tripo presets that read badly on a 2-head body.
// Bake: serve a page exposing window.load/THREE (see the Momo thread), run node momo_bake_clips.js, then
//   node momo_inject_clips.mjs Assets/Models/toon-momo.glb Assets/Models/toon-momo.glb
// Key poses: bone -> [x,y,z] degrees about world axes (character faces +X, left is -Z, up is +Y). hip -> world offset.
const ARMS={L_Upperarm:[-55,0,0],R_Upperarm:[55,0,0]};
const P0={...ARMS};
const mk=(o)=>({...ARMS,...o});
const CROUCH=mk({hip:[0,-.07,0],Spine01:[0,0,-18],L_Thigh:[0,0,40],R_Thigh:[0,0,40],L_Calf:[0,0,-75],R_Calf:[0,0,-75],L_Foot:[0,0,35],R_Foot:[0,0,35],L_Upperarm:[-50,0,-45],R_Upperarm:[50,0,-45],Head:[0,0,10]});
const AIR=(dy,leg=1)=>mk({hip:[0,dy,0],Spine01:[0,0,10],L_Thigh:[0,0,55*leg],R_Thigh:[0,0,55*leg],L_Calf:[0,0,-95*leg],R_Calf:[0,0,-95*leg],L_Foot:[0,0,40*leg],R_Foot:[0,0,40*leg],L_Upperarm:[70,0,0],R_Upperarm:[-70,0,0],Head:[0,0,12]});
const LAND=mk({hip:[0,-.05,0],Spine01:[0,0,-10],L_Thigh:[0,0,30],R_Thigh:[0,0,30],L_Calf:[0,0,-55],R_Calf:[0,0,-55],L_Foot:[0,0,25],R_Foot:[0,0,25],L_Upperarm:[10,0,0],R_Upperarm:[-10,0,0]});
const UP=(dy,back,shake=0)=>mk({hip:[0,dy,0],Spine01:[0,0,back*.4],Head:[shake,0,5],L_Upperarm:[40+back,0,12],R_Upperarm:[-40-back,0,12],L_Forearm:[20,0,0],R_Forearm:[-20,0,0]});
const RUN=(s,air)=>mk({hip:[0,air?.09:-.01,0],Spine01:[0,s*12,-16],Head:[0,-s*6,10],
  L_Thigh:[0,0,air?5:50*s],R_Thigh:[0,0,air?5:-50*s],L_Calf:[0,0,air?-70:(s>0?-20:-75)],R_Calf:[0,0,air?-70:(s>0?-75:-20)],
  L_Upperarm:[-50,0,air?0:-60*s],R_Upperarm:[50,0,air?0:60*s],L_Forearm:[0,0,50],R_Forearm:[0,0,50]});
module.exports={
 jump:{dur:1.0,keys:[[0,P0],[.2,CROUCH],[.36,AIR(.24)],[.52,AIR(.34)],[.68,AIR(.2,.6)],[.8,LAND],[1.0,P0]]},
 cheer:{dur:1.4,keys:[[0,P0],[.14,CROUCH],[.3,UP(.1,16)],[.45,UP(.02,18,8)],[.6,UP(0,14,-8)],[.75,UP(.06,18,8)],[.9,UP(0,16,0)],[1.15,UP(0,10,0)],[1.4,P0]]},
 Attack:{dur:1.2,keys:[[0,P0],
   [.32,mk({Hip:[0,-15,0],Spine01:[0,-35,-4],Head:[0,25,0],R_Upperarm:[-120,0,-30],R_Forearm:[0,0,-20],L_Upperarm:[-40,0,30],hip:[0,-.03,0],L_Thigh:[0,0,15],R_Thigh:[0,0,-10]})],
   [.48,mk({Hip:[0,25,0],Spine01:[0,45,-16],Head:[0,-35,0],R_Upperarm:[-60,0,95],R_Forearm:[0,0,15],L_Upperarm:[-55,0,-35],hip:[.04,-.04,0],L_Thigh:[0,0,30],R_Thigh:[0,0,-20],L_Calf:[0,0,-30]})],
   [.7,mk({Hip:[0,20,0],Spine01:[0,40,-12],Head:[0,-30,0],R_Upperarm:[-45,0,85],L_Upperarm:[-55,0,-30],hip:[.03,-.03,0],L_Thigh:[0,0,25],R_Thigh:[0,0,-15],L_Calf:[0,0,-25]})],
   [1.2,P0]]},
 Run:{dur:.5,loop:true,keys:[[0,RUN(1,false)],[.125,RUN(0,true)],[.25,RUN(-1,false)],[.375,RUN(0,true)],[.5,RUN(1,false)]]}
};
