"""Remove baked root motion from Tripo MCP clips: Hip translation drift along any axis is detrended
so loops stay in place. Usage: python flatten_root_motion.py file.glb Clip [Clip...]"""
import json, struct, sys
path, clips = sys.argv[1], set(sys.argv[2:])
b = bytearray(open(path, 'rb').read())
jl = struct.unpack_from('<I', b, 12)[0]; j = json.loads(b[20:20 + jl]); base = 20 + jl + 8
def view(i):
    a = j['accessors'][i]; bv = j['bufferViews'][a['bufferView']]
    n = {'SCALAR': 1, 'VEC3': 3}[a['type']]
    return base + bv.get('byteOffset', 0) + a.get('byteOffset', 0), bv.get('byteStride', 4 * n), a['count'], n
hip = next(i for i, n in enumerate(j['nodes']) if n.get('name') == 'Hip')
for anim in j['animations']:
    if anim['name'] not in clips: continue
    for ch in anim['channels']:
        if ch['target']['node'] != hip or ch['target']['path'] != 'translation': continue
        s = anim['samplers'][ch['sampler']]
        to, ts, tc, _ = view(s['input']); vo, vs, vc, _ = view(s['output'])
        t = [struct.unpack_from('<f', b, to + k * ts)[0] for k in range(tc)]
        v = [list(struct.unpack_from('<3f', b, vo + k * vs)) for k in range(vc)]
        for axis in range(3):
            first, last = v[0][axis], v[-1][axis]
            span = max(t[-1] - t[0], 1e-6)
            for k in range(vc):
                # keep the clip's own offset at the start, remove only the drift across the loop
                v[k][axis] -= (last - first) * (t[k] - t[0]) / span
                if axis != 1: v[k][axis] -= first  # horizontal: start over the feet
        for k in range(vc): struct.pack_into('<3f', b, vo + k * vs, *v[k])
        print(path, anim['name'], 'flattened')
open(path, 'wb').write(b)
