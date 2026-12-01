"""Remove baked root motion from Tripo MCP glTF/GLB clips in Armature world space.

Transforms Hip translation keyframes through BoneRoot's rotation/scale so horizontal (X, Z)
drift is removed and centered over the character's rest pivot without disturbing vertical
stride bobbing, and updates accessor min/max bounds in the GLB JSON chunk.

Usage:
    python3 Tools/carbon/flatten_root_motion.py Assets/Models/toon-scout.glb Run Attack
"""
import json
import math
import struct
import sys


def quat_to_mat3(q):
    x, y, z, w = q
    n = math.sqrt(x * x + y * y + z * z + w * w) or 1.0
    x, y, z, w = x / n, y / n, z / n, w / n
    return [
        [1.0 - 2.0 * (y * y + z * z), 2.0 * (x * y - z * w), 2.0 * (x * z + y * w)],
        [2.0 * (x * y + z * w), 1.0 - 2.0 * (x * x + z * z), 2.0 * (y * z - x * w)],
        [2.0 * (x * z - y * w), 2.0 * (y * z + x * w), 1.0 - 2.0 * (x * x + y * y)],
    ]


def mat3_vec(m, v):
    return [sum(m[r][c] * v[c] for c in range(3)) for r in range(3)]


def mat3_t_vec(m, v):
    return [sum(m[r][c] * v[r] for r in range(3)) for c in range(3)]


def flatten_glb(path, clip_names):
    with open(path, "rb") as f:
        raw = f.read()
    magic, version, _ = struct.unpack_from("<4sII", raw, 0)
    if magic != b"glTF" or version != 2:
        raise ValueError(f"Unsupported GLB header in {path}")
    json_len, json_type = struct.unpack_from("<I4s", raw, 12)
    if json_type != b"JSON":
        raise ValueError(f"Expected JSON chunk in {path}")
    j = json.loads(raw[20 : 20 + json_len].decode("utf-8"))
    bin_header = 20 + json_len
    bin_len, bin_type = struct.unpack_from("<I4s", raw, bin_header)
    if bin_type != b"BIN\x00":
        raise ValueError(f"Expected BIN chunk in {path}")
    bin_data = bytearray(raw[bin_header + 8 : bin_header + 8 + bin_len])

    nodes = j["nodes"]
    br = next((n for n in nodes if n.get("name") == "BoneRoot"), None)
    hip_idx = next((i for i, n in enumerate(nodes) if n.get("name") == "Hip"), None)
    if br is None or hip_idx is None:
        print(f"Skipping {path}: missing BoneRoot or Hip")
        return

    R = quat_to_mat3(br.get("rotation", [0.0, 0.0, 0.0, 1.0]))
    bt = br.get("translation", [0.0, 0.0, 0.0])
    bs = br.get("scale", [1.0, 1.0, 1.0])

    def view(acc_idx):
        a = j["accessors"][acc_idx]
        bv = j["bufferViews"][a["bufferView"]]
        n = {"SCALAR": 1, "VEC3": 3}[a["type"]]
        off = bv.get("byteOffset", 0) + a.get("byteOffset", 0)
        stride = bv.get("byteStride", 4 * n)
        return off, stride, a["count"], n, a

    changed = False
    for anim in j.get("animations", []):
        name = anim.get("name", "")
        if clip_names and name not in clip_names:
            continue
        is_attack = name.lower() in ("attack", "shoot", "slash", "cast")
        for ch in anim.get("channels", []):
            if ch["target"].get("node") != hip_idx or ch["target"].get("path") != "translation":
                continue
            sampler = anim["samplers"][ch["sampler"]]
            to, ts, tc, _, _ = view(sampler["input"])
            vo, vs, vc, _, vacc = view(sampler["output"])
            times = [struct.unpack_from("<f", bin_data, to + k * ts)[0] for k in range(tc)]
            vals = [struct.unpack_from("<3f", bin_data, vo + k * vs) for k in range(vc)]

            # Convert Hip local translation to Armature world space.
            w = [
                [bt[i] + mat3_vec(R, [vals[k][c] * bs[c] for c in range(3)])[i] for i in range(3)]
                for k in range(vc)
            ]
            span = max(times[-1] - times[0], 1e-6)

            if is_attack:
                # Lock horizontal root travel on ranged/diving attacks while preserving vertical pose.
                for k in range(vc):
                    w[k][0] = bt[0]
                    w[k][2] = bt[2]
            else:
                # Detrend all axes across the loop and recenter horizontal sway over BoneRoot.
                for axis in range(3):
                    first, last = w[0][axis], w[-1][axis]
                    for k in range(vc):
                        w[k][axis] -= (last - first) * (times[k] - times[0]) / span
                for axis in (0, 2):
                    mean = sum(p[axis] for p in w) / vc
                    shift = mean - bt[axis]
                    for k in range(vc):
                        w[k][axis] -= shift

            # Convert back to Hip local space and write buffer + accessor min/max.
            new_vals = []
            for k in range(vc):
                rel = [w[k][i] - bt[i] for i in range(3)]
                local = mat3_t_vec(R, rel)
                local = [local[c] / (bs[c] if abs(bs[c]) > 1e-6 else 1.0) for c in range(3)]
                struct.pack_into("<3f", bin_data, vo + k * vs, *local)
                new_vals.append(local)

            vacc["min"] = [min(p[c] for p in new_vals) for c in range(3)]
            vacc["max"] = [max(p[c] for p in new_vals) for c in range(3)]
            changed = True
            print(f"Flattened {path} :: {name} ({vc} frames)")

    if not changed:
        return

    json_bytes = json.dumps(j, separators=(",", ":")).encode("utf-8")
    while len(json_bytes) % 4 != 0:
        json_bytes += b" "
    while len(bin_data) % 4 != 0:
        bin_data += b"\x00"
    total_len = 12 + 8 + len(json_bytes) + 8 + len(bin_data)
    with open(path, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, total_len))
        f.write(struct.pack("<I4s", len(json_bytes), b"JSON"))
        f.write(json_bytes)
        f.write(struct.pack("<I4s", len(bin_data), b"BIN\x00"))
        f.write(bin_data)


if __name__ == "__main__":
    if len(sys.argv) < 3:
        sys.exit("Usage: flatten_root_motion.py <file.glb> <Clip> [Clip...]")
    flatten_glb(sys.argv[1], set(sys.argv[2:]))
