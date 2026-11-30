import json, struct, sys
def rd(p):
    b=open(p,'rb').read(); assert b[:4]==b'glTF'
    off=12; chunks=[]
    while off<len(b):
        l,t=struct.unpack('<II',b[off:off+8]); chunks.append((t,b[off+8:off+8+l])); off+=8+l
    return json.loads(chunks[0][1]), [c for c in chunks[1:]]
def wr(p,j,rest):
    js=json.dumps(j,separators=(',',':')).encode(); js+=b' '*((4-len(js)%4)%4)
    out=struct.pack('<II',len(js),0x4E4F534A)+js
    for t,d in rest: out+=struct.pack('<II',len(d),t)+d
    open(p,'wb').write(struct.pack('<III',0x46546C67,2,12+len(out))+out)
for p in sys.argv[1:]:
    j,rest=rd(p)
    parents={c:i for i,n in enumerate(j['nodes']) for c in n.get('children',[])}
    for ni in range(len(j['nodes'])):
        n=j['nodes'][ni]
        if 'skin' not in n or 'mesh' not in n: continue
        m=j['meshes'][n['mesh']]; prims=m['primitives']
        if len(prims)<2: continue
        m['primitives']=[prims[0]]
        new=[]
        for k,pr in enumerate(prims[1:],1):
            j['meshes'].append({'name':f"{m.get('name','mesh')}_{k}",'primitives':[pr]})
            nn={'name':f"{n.get('name','node')}_{k}",'mesh':len(j['meshes'])-1,'skin':n['skin']}
            for key in ('translation','rotation','scale','matrix'):
                if key in n: nn[key]=n[key]
            j['nodes'].append(nn); new.append(len(j['nodes'])-1)
        if ni in parents: j['nodes'][parents[ni]]['children']+=new
        else:
            for s in j['scenes']:
                if ni in s['nodes']: s['nodes']+=new
        print(p, 'split', len(prims))
    wr(p,j,rest)
