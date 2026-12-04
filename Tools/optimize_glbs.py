"""
Optimizes Assets/Models/*.glb for Crystal Survivor:
1. Trims 461-frame Tripo 'Idle' clips (which start pacing/walking after ~3.8s)
   to frames 0..95 (3.17s stationary breathing) with a smooth 16-frame slerp/lerp
   loop seam back to frame 0 so characters never walk in place while idle.
2. Downscales oversized (>512px) embedded glTF images to 512px max dimension using
   .NET System.Drawing high-quality bicubic resampling (preserving PNG alpha when
   present), cutting uncompressed runtime texture memory ~16x (594 MB -> ~38 MB).
"""
import glob
import json
import math
import os
import struct
import subprocess
import tempfile
from pathlib import Path

MODELS_DIR = Path(__file__).resolve().parent.parent / "Assets" / "Models"
IDLE_KEEP_FRAMES = 96
IDLE_BLEND_FRAMES = 16
MAX_TEX_SIZE = 512


def quat_norm(q):
    n = math.sqrt(sum(c * c for c in q)) or 1.0
    return tuple(c / n for c in q)


def quat_slerp(a, b, t):
    ax, ay, az, aw = quat_norm(a)
    bx, by, bz, bw = quat_norm(b)
    dot = ax * bx + ay * by + az * bz + aw * bw
    if dot < 0.0:
        bx, by, bz, bw = -bx, -by, -bz, -bw
        dot = -dot
    if dot > 0.9995:
        return quat_norm((
            ax + (bx - ax) * t,
            ay + (by - ay) * t,
            az + (bz - az) * t,
            aw + (bw - aw) * t,
        ))
    theta_0 = math.acos(min(1.0, max(-1.0, dot)))
    sin_0 = math.sin(theta_0)
    theta = theta_0 * t
    s0 = math.cos(theta) - dot * math.sin(theta) / sin_0
    s1 = math.sin(theta) / sin_0
    return quat_norm((
        s0 * ax + s1 * bx,
        s0 * ay + s1 * by,
        s0 * az + s1 * bz,
        s0 * aw + s1 * bw,
    ))


def trim_idle_animations(gltf: dict, bin_data: bytearray, filename: str) -> bool:
    changed = False
    accessors = gltf.get("accessors", [])
    buffer_views = gltf.get("bufferViews", [])
    nodes = gltf.get("nodes", [])
    hip_indices = {i for i, n in enumerate(nodes) if n.get("name", "").lower() in ("hip", "hips", "pelvis")}

    for anim in gltf.get("animations", []):
        if anim.get("name", "").lower() != "idle":
            continue
        samplers = anim.get("samplers", [])
        if not samplers:
            continue
        first_count = accessors[samplers[0]["input"]]["count"]
        if first_count <= 120:
            continue

        keep = min(IDLE_KEEP_FRAMES, first_count)
        processed_inputs = set()
        processed_outputs = set()

        for ch in anim.get("channels", []):
            sam = samplers[ch["sampler"]]
            in_idx = sam["input"]
            out_idx = sam["output"]
            path_kind = ch["target"].get("path", "")
            node_idx = ch["target"].get("node", -1)

            if in_idx not in processed_inputs:
                processed_inputs.add(in_idx)
                in_acc = accessors[in_idx]
                if in_acc["count"] > keep:
                    bv = buffer_views[in_acc["bufferView"]]
                    off = bv.get("byteOffset", 0) + in_acc.get("byteOffset", 0)
                    stride = bv.get("byteStride", 4)
                    times = [struct.unpack_from("<f", bin_data, off + k * stride)[0] for k in range(keep)]
                    in_acc["count"] = keep
                    in_acc["min"] = [min(times)]
                    in_acc["max"] = [max(times)]

            if out_idx not in processed_outputs:
                processed_outputs.add(out_idx)
                out_acc = accessors[out_idx]
                if out_acc["count"] > keep:
                    bv = buffer_views[out_acc["bufferView"]]
                    off = bv.get("byteOffset", 0) + out_acc.get("byteOffset", 0)
                    ncomp = {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[out_acc["type"]]
                    stride = bv.get("byteStride", 4 * ncomp)
                    vals = [list(struct.unpack_from(f"<{ncomp}f", bin_data, off + k * stride)) for k in range(keep)]

                    # Lock horizontal root drift if this is Hip translation
                    if path_kind == "translation" and node_idx in hip_indices and ncomp == 3:
                        v0 = vals[0][:]
                        for k in range(keep):
                            # Keep subtle vertical breathing, lock horizontal X/Z to rest frame 0
                            vals[k][0] = v0[0]
                            vals[k][2] = v0[2]

                    # Seamless loop blend over final IDLE_BLEND_FRAMES frames back to frame 0
                    v_start = vals[0][:]
                    blend_start = keep - IDLE_BLEND_FRAMES
                    for k in range(blend_start, keep):
                        raw_t = (k - blend_start + 1) / float(IDLE_BLEND_FRAMES)
                        t = raw_t * raw_t * (3.0 - 2.0 * raw_t)
                        if ncomp == 4 and path_kind == "rotation":
                            vals[k] = list(quat_slerp(vals[k], v_start, t))
                        else:
                            vals[k] = [vals[k][c] + (v_start[c] - vals[k][c]) * t for c in range(ncomp)]

                    for k in range(keep):
                        struct.pack_into(f"<{ncomp}f", bin_data, off + k * stride, *vals[k])

                    out_acc["count"] = keep
                    out_acc["min"] = [min(v[c] for v in vals) for c in range(ncomp)]
                    out_acc["max"] = [max(v[c] for v in vals) for c in range(ncomp)]

        changed = True
        print(f"[IDLE TRIM] {filename:28s} {first_count} -> {keep} frames (stationary loop)")

    return changed


def batch_resize_images(img_jobs: list) -> dict:
    """Uses a single PowerShell .NET System.Drawing pass to resize all candidate images > MAX_TEX_SIZE."""
    if not img_jobs:
        return {}
    with tempfile.TemporaryDirectory(prefix="glb-tex-opt-") as tmp:
        tmp_path = Path(tmp)
        manifest = []
        for idx, (mime, raw_bytes) in enumerate(img_jobs):
            ext = ".png" if "png" in mime.lower() else ".jpg"
            in_file = tmp_path / f"in_{idx}{ext}"
            out_file = tmp_path / f"out_{idx}{ext}"
            in_file.write_bytes(raw_bytes)
            manifest.append({"id": idx, "in": str(in_file), "out": str(out_file), "mime": mime})

        manifest_file = tmp_path / "manifest.json"
        result_file = tmp_path / "results.json"
        manifest_file.write_text(json.dumps(manifest), encoding="utf-8")

        ps_script = tmp_path / "resize.ps1"
        ps_script.write_text(
            f"""
Add-Type -AssemblyName System.Drawing
$items = Get-Content -Raw -Path '{manifest_file}' | ConvertFrom-Json
$results = @()
$jpegCodec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object {{ $_.MimeType -eq 'image/jpeg' }}
$encParams = New-Object System.Drawing.Imaging.EncoderParameters(1)
$encParams.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, 88L)

foreach ($item in $items) {{
    $bmp = [System.Drawing.Bitmap]::new($item.in)
    $w = $bmp.Width
    $h = $bmp.Height
    if ($w -le {MAX_TEX_SIZE} -and $h -le {MAX_TEX_SIZE}) {{
        $bmp.Dispose()
        $results += [pscustomobject]@{{ id = $item.id; resized = $false; w = $w; h = $h; nw = $w; nh = $h }}
        continue
    }}
    if ($w -ge $h) {{
        $nw = {MAX_TEX_SIZE}
        $nh = [Math]::Max(1, [int][Math]::Round($h * ({MAX_TEX_SIZE}.0 / $w)))
    }} else {{
        $nh = {MAX_TEX_SIZE}
        $nw = [Math]::Max(1, [int][Math]::Round($w * ({MAX_TEX_SIZE}.0 / $h)))
    }}
    $dst = New-Object System.Drawing.Bitmap($nw, $nh, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($dst)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $attr = New-Object System.Drawing.Imaging.ImageAttributes
    $attr.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
    $g.DrawImage($bmp, (New-Object System.Drawing.Rectangle(0, 0, $nw, $nh)), 0, 0, $w, $h, [System.Drawing.GraphicsUnit]::Pixel, $attr)
    $attr.Dispose()
    $g.Dispose()
    $bmp.Dispose()

    if ($item.mime -match 'png') {{
        $dst.Save($item.out, [System.Drawing.Imaging.ImageFormat]::Png)
    }} else {{
        $dst.Save($item.out, $jpegCodec, $encParams)
    }}
    $dst.Dispose()
    $results += [pscustomobject]@{{ id = $item.id; resized = $true; w = $w; h = $h; nw = $nw; nh = $nh }}
}}
$results | ConvertTo-Json -Compress | Set-Content -Path '{result_file}' -Encoding UTF8
""",
            encoding="utf-8",
        )

        subprocess.run(
            ["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(ps_script)],
            check=True,
        )

        raw_res = json.loads(result_file.read_text(encoding="utf-8-sig"))
        if isinstance(raw_res, dict):
            raw_res = [raw_res]
        out_map = {}
        for r in raw_res:
            if r["resized"]:
                idx = r["id"]
                out_path = Path(manifest[idx]["out"])
                out_map[idx] = (out_path.read_bytes(), r["w"], r["h"], r["nw"], r["nh"])
        return out_map


def main():
    glb_files = sorted(MODELS_DIR.glob("*.glb"))
    parsed = []
    img_jobs = []
    job_refs = []  # (file_idx, bv_idx)

    for f_idx, path in enumerate(glb_files):
        raw = path.read_bytes()
        magic, ver, _ = struct.unpack_from("<4sII", raw, 0)
        if magic != b"glTF" or ver != 2:
            continue
        j_len, j_type = struct.unpack_from("<I4s", raw, 12)
        gltf = json.loads(raw[20 : 20 + j_len].decode("utf-8"))
        b_off = 20 + j_len
        b_len, b_type = struct.unpack_from("<I4s", raw, b_off)
        bin_data = bytearray(raw[b_off + 8 : b_off + 8 + b_len])

        idle_changed = trim_idle_animations(gltf, bin_data, path.name)

        # Ensure no accessor shares a bufferView with an image
        acc_bvs = {a["bufferView"] for a in gltf.get("accessors", []) if "bufferView" in a}
        img_bvs = {}
        for im in gltf.get("images", []):
            bv_idx = im.get("bufferView")
            if bv_idx is None or bv_idx in acc_bvs or bv_idx in img_bvs:
                continue
            bv = gltf["bufferViews"][bv_idx]
            off = bv.get("byteOffset", 0)
            ln = bv["byteLength"]
            mime = im.get("mimeType", "image/jpeg")
            img_bvs[bv_idx] = len(img_jobs)
            img_jobs.append((mime, bytes(bin_data[off : off + ln])))
            job_refs.append((f_idx, bv_idx))

        parsed.append((path, gltf, bin_data, idle_changed, img_bvs))

    resized_map = batch_resize_images(img_jobs)
    resized_files = 0
    saved_disk_bytes = 0

    for path, gltf, bin_data, idle_changed, img_bvs in parsed:
        has_resized_img = any(job_id in resized_map for job_id in img_bvs.values())
        if not idle_changed and not has_resized_img:
            continue

        old_size = path.stat().st_size
        # Rebuild binary buffer cleanly preserving 4-byte alignment on every bufferView
        new_bin = bytearray()
        for bv_idx, bv in enumerate(gltf.get("bufferViews", [])):
            while len(new_bin) % 4 != 0:
                new_bin.append(0)
            old_off = bv.get("byteOffset", 0)
            old_len = bv["byteLength"]
            if bv_idx in img_bvs and img_bvs[bv_idx] in resized_map:
                new_bytes, w, h, nw, nh = resized_map[img_bvs[bv_idx]]
                chunk = new_bytes
                resized_files += 1
                print(f"[TEX 512]   {path.name:28s} bv={bv_idx} {w}x{h} -> {nw}x{nh} ({old_len//1024}KB -> {len(chunk)//1024}KB)")
            else:
                chunk = bin_data[old_off : old_off + old_len]
            bv["byteOffset"] = len(new_bin)
            bv["byteLength"] = len(chunk)
            new_bin.extend(chunk)

        while len(new_bin) % 4 != 0:
            new_bin.append(0)
        if gltf.get("buffers"):
            gltf["buffers"][0]["byteLength"] = len(new_bin)

        json_bytes = json.dumps(gltf, separators=(",", ":")).encode("utf-8")
        while len(json_bytes) % 4 != 0:
            json_bytes += b" "

        total_len = 12 + 8 + len(json_bytes) + 8 + len(new_bin)
        with open(path, "wb") as f:
            f.write(struct.pack("<4sII", b"glTF", 2, total_len))
            f.write(struct.pack("<I4s", len(json_bytes), b"JSON"))
            f.write(json_bytes)
            f.write(struct.pack("<I4s", len(new_bin), b"BIN\x00"))
            f.write(new_bin)

        saved_disk_bytes += old_size - total_len

    print(f"\nDONE! Resized {resized_files} embedded textures; disk GLB savings = {saved_disk_bytes / (1024*1024):.2f} MB")


if __name__ == "__main__":
    main()
