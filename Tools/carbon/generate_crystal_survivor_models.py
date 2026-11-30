#!/usr/bin/env python3
"""
Crystal Survivor - Rigged Low-Poly 3D Asset Generator (Blender bpy + Standalone glTF 2.0 .glb)
==============================================================================================
Generates 6 game-ready low-poly 3D models (.glb) for the Unity 3D top-down survivor-like
game 'Crystal Survivor (수정 광산)', complete with skeletal rigging (Armature + vertex weights)
and embedded loopable animation clips for moving characters, monsters, and swaying props:

  1. cave-bat.glb          - Enemy monster (Rigged: 7 bones + 'Fly', 'Attack_Swoop' clips)
  2. crystal-beetle.glb    - Enemy monster (Rigged: 9 bones + 'Walk', 'Horn_Charge' clips)
  3. miner-hero.glb        - Player character (Rigged: 9 bones + 'Idle', 'Run', 'Mine_Swing' clips)
  4. dynamite-crate.glb    - Prop: TNT wooden crate with dynamite bundle on top (Static prop)
  5. crystal-cluster.glb   - Prop: Glowing amber crystal cluster on cave rock (Static prop)
  6. mine-lantern-post.glb - Prop: Wooden mine post with hanging lantern (Rigged: 2 bones + 'Lantern_Sway' clip)

Specifications:
  - Format: glTF 2.0 Binary (.glb), Y-up, 1 unit = 1 meter
  - Pivot (Origin): Bottom center (min Y = 0, centered on X = 0, Z = 0), Root bone at (0, 0, 0)
  - Forward Axis: +Z (in Blender Z-up space, -Y forward exports to +Z in glTF 2.0)
  - Shading: Crisp flat shading, untextured PBR materials, emissive on crystal & lamp parts
  - Polycount: Strictly <= 1,500 triangles per model

Usage in Blender (3.x / 4.x):
  blender --background --python generate_crystal_survivor_models.py -- --out-dir ./output
  (Or open in Blender's Scripting workspace and click 'Run Script')

Usage in Standard Python 3 (zero external libraries required):
  python3 generate_crystal_survivor_models.py --out-dir ./output
"""

import json
import math
import os
import struct
import sys
from typing import Callable, Dict, List, Optional, Sequence, Tuple

Vec3 = Tuple[float, float, float]
Quat = Tuple[float, float, float, float]  # (x, y, z, w)
Tri = Tuple[int, int, int]
JointWeight = Tuple[Tuple[int, int, int, int], Tuple[float, float, float, float]]


# ---------------------------------------------------------------------------
# Color, Vector & Quaternion Math Utilities
# ---------------------------------------------------------------------------

def srgb_hex_to_linear(hex_color: str) -> Tuple[float, float, float]:
    h = hex_color.lstrip("#")
    sr = int(h[0:2], 16) / 255.0
    sg = int(h[2:4], 16) / 255.0
    sb = int(h[4:6], 16) / 255.0

    def to_lin(c: float) -> float:
        return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

    return (round(to_lin(sr), 6), round(to_lin(sg), 6), round(to_lin(sb), 6))


def v_add(a: Vec3, b: Vec3) -> Vec3:
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def v_sub(a: Vec3, b: Vec3) -> Vec3:
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def v_mul(a: Vec3, s: float) -> Vec3:
    return (a[0] * s, a[1] * s, a[2] * s)


def v_dot(a: Vec3, b: Vec3) -> float:
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def v_cross(a: Vec3, b: Vec3) -> Vec3:
    return (
        a[1] * b[2] - a[2] * b[1],
        a[2] * b[0] - a[0] * b[2],
        a[0] * b[1] - a[1] * b[0],
    )


def v_len(a: Vec3) -> float:
    return math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2])


def v_norm(a: Vec3) -> Vec3:
    length = v_len(a)
    if length < 1e-12:
        return (0.0, 1.0, 0.0)
    return (a[0] / length, a[1] / length, a[2] / length)


def v_lerp(a: Vec3, b: Vec3, t: float) -> Vec3:
    return (
        a[0] + (b[0] - a[0]) * t,
        a[1] + (b[1] - a[1]) * t,
        a[2] + (b[2] - a[2]) * t,
    )


def rot_x(p: Vec3, deg: float) -> Vec3:
    r = math.radians(deg)
    c, s = math.cos(r), math.sin(r)
    return (p[0], p[1] * c - p[2] * s, p[1] * s + p[2] * c)


def rot_y(p: Vec3, deg: float) -> Vec3:
    r = math.radians(deg)
    c, s = math.cos(r), math.sin(r)
    return (p[0] * c + p[2] * s, p[1], -p[0] * s + p[2] * c)


def rot_z(p: Vec3, deg: float) -> Vec3:
    r = math.radians(deg)
    c, s = math.cos(r), math.sin(r)
    return (p[0] * c - p[1] * s, p[0] * s + p[1] * c, p[2])


def quat_from_euler_xyz(rx_deg: float = 0.0, ry_deg: float = 0.0, rz_deg: float = 0.0) -> Quat:
    """Returns unit quaternion (x, y, z, w) for intrinsic XYZ / extrinsic ZYX small-to-medium rotations."""
    hx = math.radians(rx_deg) * 0.5
    hy = math.radians(ry_deg) * 0.5
    hz = math.radians(rz_deg) * 0.5
    cx, sx = math.cos(hx), math.sin(hx)
    cy, sy = math.cos(hy), math.sin(hy)
    cz, sz = math.cos(hz), math.sin(hz)

    qw = cx * cy * cz + sx * sy * sz
    qx = sx * cy * cz - cx * sy * sz
    qy = cx * sy * cz + sx * cy * sz
    qz = cx * cy * sz - sx * sy * cz
    n = math.sqrt(qx * qx + qy * qy + qz * qz + qw * qw)
    return (qx / n, qy / n, qz / n, qw / n)


def transform_pts(
    pts: Sequence[Vec3],
    scale: Vec3 = (1.0, 1.0, 1.0),
    rx: float = 0.0,
    ry: float = 0.0,
    rz: float = 0.0,
    translate: Vec3 = (0.0, 0.0, 0.0),
) -> List[Vec3]:
    out: List[Vec3] = []
    for p in pts:
        q = (p[0] * scale[0], p[1] * scale[1], p[2] * scale[2])
        if rx:
            q = rot_x(q, rx)
        if rz:
            q = rot_z(q, rz)
        if ry:
            q = rot_y(q, ry)
        q = v_add(q, translate)
        out.append(q)
    return out


def align_up_to_dir(pts: Sequence[Vec3], direction: Vec3, origin: Vec3 = (0.0, 0.0, 0.0)) -> List[Vec3]:
    """Right-handed (det = +1) rotation mapping +Y to `direction`, then translating to `origin`."""
    up = v_norm(direction)
    ref = (0.0, 0.0, 1.0) if abs(up[2]) < 0.9 else (1.0, 0.0, 0.0)
    right = v_norm(v_cross(up, ref))
    fwd = v_norm(v_cross(right, up))
    out: List[Vec3] = []
    for x, y, z in pts:
        world = (
            origin[0] + right[0] * x + up[0] * y + fwd[0] * z,
            origin[1] + right[1] * x + up[1] * y + fwd[1] * z,
            origin[2] + right[2] * x + up[2] * y + fwd[2] * z,
        )
        out.append(world)
    return out


# ---------------------------------------------------------------------------
# Material Palette (High-Contrast Stylized Cave + Glowing Crystals)
# ---------------------------------------------------------------------------

MATERIALS: Dict[str, dict] = {
    # Shared Stone, Wood, Metals
    "CaveRockDark": {"hex": "#333947", "roughness": 0.88, "metallic": 0.05},
    "CaveRockMid": {"hex": "#4A5266", "roughness": 0.84, "metallic": 0.05},
    "DarkIron": {"hex": "#343E4A", "roughness": 0.45, "metallic": 0.72},
    "SteelBlade": {"hex": "#B0C7DE", "roughness": 0.30, "metallic": 0.82},
    "BrassGold": {"hex": "#FFC125", "roughness": 0.34, "metallic": 0.68},
    "WoodDark": {"hex": "#63412C", "roughness": 0.84, "metallic": 0.0},
    "WoodMid": {"hex": "#96613B", "roughness": 0.78, "metallic": 0.0},
    "WoodLight": {"hex": "#C4844E", "roughness": 0.74, "metallic": 0.0},
    "BoneWhite": {"hex": "#FAF5EB", "roughness": 0.50, "metallic": 0.0},
    "Charcoal": {"hex": "#1E2229", "roughness": 0.65, "metallic": 0.1},

    # 1. Bat Palette + Glowing Purple Crystal
    "BatFurBody": {"hex": "#4B336B", "roughness": 0.78, "metallic": 0.0},
    "BatFurChest": {"hex": "#8F73B5", "roughness": 0.76, "metallic": 0.0},
    "BatWingMembrane": {"hex": "#6A3F96", "roughness": 0.66, "metallic": 0.05},
    "BatEarInner": {"hex": "#BA559C", "roughness": 0.70, "metallic": 0.0},
    "CrystalPurple_Emissive": {
        "hex": "#DF6EFF",
        "roughness": 0.20,
        "metallic": 0.10,
        "emissive_hex": "#C03EFF",
        "emissive_strength": 2.8,
    },
    "BatEye_Emissive": {
        "hex": "#FF75FF",
        "roughness": 0.16,
        "metallic": 0.0,
        "emissive_hex": "#FF2EE6",
        "emissive_strength": 3.2,
    },

    # 2. Beetle Palette + Glowing Green Crystal
    "BeetleShellDark": {"hex": "#1F3B4A", "roughness": 0.38, "metallic": 0.25},
    "BeetleShellTeal": {"hex": "#316275", "roughness": 0.34, "metallic": 0.28},
    "BeetleHorn": {"hex": "#4E8899", "roughness": 0.40, "metallic": 0.22},
    "BeetleLeg": {"hex": "#182C38", "roughness": 0.52, "metallic": 0.18},
    "CrystalGreen_Emissive": {
        "hex": "#2EE85C",
        "roughness": 0.18,
        "metallic": 0.10,
        "emissive_hex": "#10D642",
        "emissive_strength": 2.6,
    },
    "CrystalGreenDeep_Emissive": {
        "hex": "#0FB844",
        "roughness": 0.22,
        "metallic": 0.12,
        "emissive_hex": "#00A838",
        "emissive_strength": 2.1,
    },
    "BeetleEye_Emissive": {
        "hex": "#CCFF66",
        "roughness": 0.18,
        "metallic": 0.0,
        "emissive_hex": "#76FF03",
        "emissive_strength": 3.0,
    },

    # 3. Miner Hero Palette + Sky-Blue Crystal / Headlamp
    "MinerHelmetYellow": {"hex": "#FFC107", "roughness": 0.34, "metallic": 0.12},
    "MinerSkin": {"hex": "#FFC29E", "roughness": 0.70, "metallic": 0.0},
    "MinerBeard": {"hex": "#7A4B31", "roughness": 0.82, "metallic": 0.0},
    "MinerOverallsBlue": {"hex": "#2E75FF", "roughness": 0.72, "metallic": 0.0},
    "MinerShirtOrange": {"hex": "#FF7438", "roughness": 0.75, "metallic": 0.0},
    "MinerLeather": {"hex": "#543527", "roughness": 0.70, "metallic": 0.05},
    "HeadlampBeam_Emissive": {
        "hex": "#C4F9FF",
        "roughness": 0.12,
        "metallic": 0.05,
        "emissive_hex": "#5CEBFF",
        "emissive_strength": 3.5,
    },
    "CrystalSkyBlue_Emissive": {
        "hex": "#4CE4FF",
        "roughness": 0.18,
        "metallic": 0.12,
        "emissive_hex": "#00D8FF",
        "emissive_strength": 2.7,
    },

    # 4. Dynamite Crate Palette
    "DynamiteRed": {"hex": "#F04138", "roughness": 0.52, "metallic": 0.0},
    "DynamiteDarkRed": {"hex": "#B82020", "roughness": 0.60, "metallic": 0.0},
    "LabelCream": {"hex": "#FFF6DF", "roughness": 0.68, "metallic": 0.0},
    "FuseCord": {"hex": "#DEC297", "roughness": 0.85, "metallic": 0.0},

    # 5 & 6. Amber Crystal Cluster + Lantern Glow Palette
    "CrystalAmber_Emissive": {
        "hex": "#FF8F00",
        "roughness": 0.18,
        "metallic": 0.10,
        "emissive_hex": "#FF6D00",
        "emissive_strength": 2.5,
    },
    "CrystalAmberBright_Emissive": {
        "hex": "#FFAB24",
        "roughness": 0.16,
        "metallic": 0.08,
        "emissive_hex": "#FF8400",
        "emissive_strength": 2.8,
    },
    "LanternGlow_Emissive": {
        "hex": "#FFEA88",
        "roughness": 0.14,
        "metallic": 0.0,
        "emissive_hex": "#FFC400",
        "emissive_strength": 3.5,
    },
}


# ---------------------------------------------------------------------------
# Rigged Low-Poly Mesh Builder
# ---------------------------------------------------------------------------

class LowPolyBuilder:
    """Builds flat-shaded, outward-CCW low-poly meshes with optional skeletal rigging & animations."""

    def __init__(self, name: str):
        self.name = name
        # mat_name -> list of ((p0, p1, p2), (jw0, jw1, jw2))
        self.tris_by_mat: Dict[str, List[Tuple[Tuple[Vec3, Vec3, Vec3], Tuple[JointWeight, JointWeight, JointWeight]]]] = {}
        self.bones: List[dict] = []
        self.bone_index: Dict[str, int] = {}
        self.animations: List[dict] = []

    def add_bone(self, name: str, parent: Optional[str], pos: Vec3) -> int:
        idx = len(self.bones)
        p_idx = self.bone_index[parent] if parent is not None else None
        self.bones.append({"name": name, "parent": parent, "parent_idx": p_idx, "pos": pos})
        self.bone_index[name] = idx
        return idx

    def make_jw(self, weights: Dict[str, float]) -> JointWeight:
        if not self.bones or not weights:
            return ((0, 0, 0, 0), (1.0, 0.0, 0.0, 0.0))
        items = [(self.bone_index[k], float(w)) for k, w in weights.items() if w > 1e-5]
        items.sort(key=lambda x: x[1], reverse=True)
        items = items[:4]
        tot = sum(w for _, w in items)
        if tot < 1e-8:
            return ((0, 0, 0, 0), (1.0, 0.0, 0.0, 0.0))
        normed = [(j, w / tot) for j, w in items]
        while len(normed) < 4:
            normed.append((0, 0.0))
        return (
            (normed[0][0], normed[1][0], normed[2][0], normed[3][0]),
            (normed[0][1], normed[1][1], normed[2][1], normed[3][1]),
        )

    def _resolve_jw(
        self,
        pt: Vec3,
        bone: Optional[str],
        weight_fn: Optional[Callable[[Vec3], Dict[str, float]]],
    ) -> JointWeight:
        if weight_fn is not None:
            return self.make_jw(weight_fn(pt))
        if bone is not None:
            return self.make_jw({bone: 1.0})
        return ((0, 0, 0, 0), (1.0, 0.0, 0.0, 0.0))

    @staticmethod
    def _mirror_bone_name(bname: str) -> str:
        if "_L" in bname:
            return bname.replace("_L", "_R")
        if "_R" in bname:
            return bname.replace("_R", "_L")
        if bname.endswith("L") and ("Leg_" in bname or "Wing_" in bname or "Arm_" in bname):
            return bname[:-1] + "R"
        if bname.endswith("R") and ("Leg_" in bname or "Wing_" in bname or "Arm_" in bname):
            return bname[:-1] + "L"
        return bname

    def add_raw_tris(
        self,
        mat: str,
        verts: Sequence[Vec3],
        tris: Sequence[Tri],
        outward_center: Optional[Vec3] = None,
        bone: Optional[str] = None,
        weight_fn: Optional[Callable[[Vec3], Dict[str, float]]] = None,
    ) -> None:
        bucket = self.tris_by_mat.setdefault(mat, [])
        for i0, i1, i2 in tris:
            p0, p1, p2 = verts[i0], verts[i1], verts[i2]
            n = v_cross(v_sub(p1, p0), v_sub(p2, p0))
            if v_len(n) < 1e-10:
                continue
            if outward_center is not None:
                centroid = (
                    (p0[0] + p1[0] + p2[0]) / 3.0,
                    (p0[1] + p1[1] + p2[1]) / 3.0,
                    (p0[2] + p1[2] + p2[2]) / 3.0,
                )
                if v_dot(n, v_sub(centroid, outward_center)) < 0.0:
                    p1, p2 = p2, p1
            jw0 = self._resolve_jw(p0, bone, weight_fn)
            jw1 = self._resolve_jw(p1, bone, weight_fn)
            jw2 = self._resolve_jw(p2, bone, weight_fn)
            bucket.append(((p0, p1, p2), (jw0, jw1, jw2)))

    def add_mirrored_part(
        self,
        mat: str,
        verts: Sequence[Vec3],
        tris: Sequence[Tri],
        outward_center: Optional[Vec3] = None,
        bone: Optional[str] = None,
        weight_fn: Optional[Callable[[Vec3], Dict[str, float]]] = None,
    ) -> None:
        self.add_raw_tris(mat, verts, tris, outward_center=outward_center, bone=bone, weight_fn=weight_fn)
        m_verts = [(-p[0], p[1], p[2]) for p in verts]
        m_tris = [(i0, i2, i1) for (i0, i1, i2) in tris]
        m_center = (-outward_center[0], outward_center[1], outward_center[2]) if outward_center else None
        m_bone = self._mirror_bone_name(bone) if bone else None
        m_wfn = None
        if weight_fn is not None:
            def m_wfn(pt: Vec3) -> Dict[str, float]:
                orig = weight_fn((-pt[0], pt[1], pt[2]))
                return {self._mirror_bone_name(k): w for k, w in orig.items()}
        self.add_raw_tris(mat, m_verts, m_tris, outward_center=m_center, bone=m_bone, weight_fn=m_wfn)

    def add_loft(
        self,
        mat: str,
        rings: Sequence[Sequence[Vec3]],
        cap_start: bool = True,
        cap_end: bool = True,
        mirror_x: bool = False,
        outward_center: Optional[Vec3] = None,
        bone: Optional[str] = None,
        weight_fn: Optional[Callable[[Vec3], Dict[str, float]]] = None,
    ) -> None:
        """Connects CCW rings (viewed from +Y looking down, i.e. +X -> -Z -> -X -> +Z) with outward normals."""
        n = len(rings[0])
        verts: List[Vec3] = []
        for ring in rings:
            assert len(ring) == n
            verts.extend(ring)

        tris: List[Tri] = []
        num_rings = len(rings)
        for r in range(num_rings - 1):
            base0 = r * n
            base1 = (r + 1) * n
            for i in range(n):
                ni = (i + 1) % n
                a = base0 + i
                b = base0 + ni
                c = base1 + ni
                d = base1 + i
                tris.append((a, b, c))
                tris.append((a, c, d))

        if cap_start:
            c0 = (
                sum(p[0] for p in rings[0]) / n,
                sum(p[1] for p in rings[0]) / n,
                sum(p[2] for p in rings[0]) / n,
            )
            c0_idx = len(verts)
            verts.append(c0)
            for i in range(n):
                ni = (i + 1) % n
                tris.append((c0_idx, ni, i))

        if cap_end:
            last = rings[-1]
            c1 = (
                sum(p[0] for p in last) / n,
                sum(p[1] for p in last) / n,
                sum(p[2] for p in last) / n,
            )
            c1_idx = len(verts)
            verts.append(c1)
            base_last = (num_rings - 1) * n
            for i in range(n):
                ni = (i + 1) % n
                tris.append((c1_idx, base_last + i, base_last + ni))

        if mirror_x:
            self.add_mirrored_part(mat, verts, tris, outward_center=outward_center, bone=bone, weight_fn=weight_fn)
        else:
            self.add_raw_tris(mat, verts, tris, outward_center=outward_center, bone=bone, weight_fn=weight_fn)

    def add_box(
        self,
        mat: str,
        center: Vec3,
        size: Vec3,
        rx: float = 0.0,
        ry: float = 0.0,
        rz: float = 0.0,
        top_scale: Tuple[float, float] = (1.0, 1.0),
        mirror_x: bool = False,
        bone: Optional[str] = None,
        weight_fn: Optional[Callable[[Vec3], Dict[str, float]]] = None,
    ) -> None:
        hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
        tsx, tsz = top_scale
        local = [
            (-hx, -hy, -hz), (hx, -hy, -hz), (hx, -hy, hz), (-hx, -hy, hz),
            (-hx * tsx, hy, -hz * tsz), (hx * tsx, hy, -hz * tsz), (hx * tsx, hy, hz * tsz), (-hx * tsx, hy, hz * tsz),
        ]
        verts = transform_pts(local, rx=rx, ry=ry, rz=rz, translate=center)
        quads = [
            (0, 1, 2, 3),
            (4, 7, 6, 5),
            (0, 4, 5, 1),
            (1, 5, 6, 2),
            (2, 6, 7, 3),
            (3, 7, 4, 0),
        ]
        tris: List[Tri] = []
        for a, b, c, d in quads:
            tris.append((a, b, c))
            tris.append((a, c, d))
        c_world = (
            sum(p[0] for p in verts) / 8.0,
            sum(p[1] for p in verts) / 8.0,
            sum(p[2] for p in verts) / 8.0,
        )
        if mirror_x:
            self.add_mirrored_part(mat, verts, tris, outward_center=c_world, bone=bone, weight_fn=weight_fn)
        else:
            self.add_raw_tris(mat, verts, tris, outward_center=c_world, bone=bone, weight_fn=weight_fn)

    def add_prism(
        self,
        mat: str,
        base_center: Vec3,
        direction: Vec3,
        length: float,
        r_bottom: float,
        r_top: float,
        sides: int = 6,
        scale_xz: Tuple[float, float] = (1.0, 1.0),
        twist_deg: float = 0.0,
        mirror_x: bool = False,
        bone: Optional[str] = None,
        weight_fn: Optional[Callable[[Vec3], Dict[str, float]]] = None,
    ) -> None:
        r0: List[Vec3] = []
        r1: List[Vec3] = []
        tw = math.radians(twist_deg)
        for i in range(sides):
            ang0 = (2.0 * math.pi * i) / sides
            ang1 = ang0 + tw
            r0.append((math.cos(ang0) * r_bottom * scale_xz[0], 0.0, -math.sin(ang0) * r_bottom * scale_xz[1]))
            r1.append((math.cos(ang1) * r_top * scale_xz[0], length, -math.sin(ang1) * r_top * scale_xz[1]))
        w0 = align_up_to_dir(r0, direction, base_center)
        w1 = align_up_to_dir(r1, direction, base_center)
        c_world = align_up_to_dir([(0.0, length * 0.5, 0.0)], direction, base_center)[0]
        self.add_loft(
            mat,
            [w0, w1],
            cap_start=True,
            cap_end=(r_top > 1e-5),
            mirror_x=mirror_x,
            outward_center=c_world,
            bone=bone,
            weight_fn=weight_fn,
        )

    def add_crystal(
        self,
        mat: str,
        base_center: Vec3,
        direction: Vec3,
        length: float,
        radius: float,
        sides: int = 6,
        shoulder_ratio: float = 0.72,
        shoulder_flare: float = 0.90,
        twist_deg: float = 8.0,
        chisel_offset: Tuple[float, float] = (0.04, 0.02),
        mirror_x: bool = False,
        bone: Optional[str] = None,
    ) -> None:
        ring_base: List[Vec3] = []
        ring_mid: List[Vec3] = []
        tw = math.radians(twist_deg)
        y_mid = length * shoulder_ratio
        for i in range(sides):
            asym = 1.0 + 0.10 * math.cos(i * 2.3 + 0.4)
            ang0 = (2.0 * math.pi * i) / sides
            ang1 = ang0 + tw
            ring_base.append((math.cos(ang0) * radius * asym, 0.0, -math.sin(ang0) * radius * asym))
            ring_mid.append((
                math.cos(ang1) * radius * shoulder_flare * asym,
                y_mid,
                -math.sin(ang1) * radius * shoulder_flare * asym,
            ))

        w_base = align_up_to_dir(ring_base, direction, base_center)
        w_mid = align_up_to_dir(ring_mid, direction, base_center)
        w_tip = align_up_to_dir([(chisel_offset[0] * radius, length, chisel_offset[1] * radius)], direction, base_center)[0]
        w_bot = align_up_to_dir([(0.0, 0.0, 0.0)], direction, base_center)[0]

        verts = w_base + w_mid + [w_tip, w_bot]
        tip_idx = 2 * sides
        bot_idx = 2 * sides + 1
        tris: List[Tri] = []
        for i in range(sides):
            ni = (i + 1) % sides
            tris.append((i, ni, sides + ni))
            tris.append((i, sides + ni, sides + i))
            tris.append((sides + i, sides + ni, tip_idx))
            tris.append((bot_idx, ni, i))

        c_world = align_up_to_dir([(0.0, length * 0.45, 0.0)], direction, base_center)[0]
        if mirror_x:
            self.add_mirrored_part(mat, verts, tris, outward_center=c_world, bone=bone)
        else:
            self.add_raw_tris(mat, verts, tris, outward_center=c_world, bone=bone)

    def add_icosphere(
        self,
        mat: str,
        center: Vec3,
        radii: Vec3,
        subdivisions: int = 1,
        rx: float = 0.0,
        ry: float = 0.0,
        rz: float = 0.0,
        jitter: float = 0.0,
        seed: float = 1.0,
        flat_bottom_y: Optional[float] = None,
        mirror_x: bool = False,
        bone: Optional[str] = None,
    ) -> None:
        t = (1.0 + math.sqrt(5.0)) / 2.0
        base_verts: List[Vec3] = [
            v_norm((-1, t, 0)), v_norm((1, t, 0)), v_norm((-1, -t, 0)), v_norm((1, -t, 0)),
            v_norm((0, -1, t)), v_norm((0, 1, t)), v_norm((0, -1, -t)), v_norm((0, 1, -t)),
            v_norm((t, 0, -1)), v_norm((t, 0, 1)), v_norm((-t, 0, -1)), v_norm((-t, 0, 1)),
        ]
        faces: List[Tri] = [
            (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11),
            (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
            (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9),
            (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
        ]
        for _ in range(subdivisions):
            mid_cache: Dict[Tuple[int, int], int] = {}
            new_faces: List[Tri] = []

            def get_mid(a: int, b: int) -> int:
                key = (a, b) if a < b else (b, a)
                if key in mid_cache:
                    return mid_cache[key]
                va, vb = base_verts[a], base_verts[b]
                vm = v_norm(((va[0] + vb[0]) * 0.5, (va[1] + vb[1]) * 0.5, (va[2] + vb[2]) * 0.5))
                idx = len(base_verts)
                base_verts.append(vm)
                mid_cache[key] = idx
                return idx

            for i0, i1, i2 in faces:
                m01 = get_mid(i0, i1)
                m12 = get_mid(i1, i2)
                m20 = get_mid(i2, i0)
                new_faces.extend([
                    (i0, m01, m20),
                    (i1, m12, m01),
                    (i2, m20, m12),
                    (m01, m12, m20),
                ])
            faces = new_faces

        scaled_verts: List[Vec3] = []
        for idx, p in enumerate(base_verts):
            jf = 1.0
            if jitter > 0.0:
                jf = 1.0 + jitter * math.sin(idx * 3.7 + seed * 5.1) * math.cos(idx * 2.1 - seed * 1.7)
            scaled_verts.append((p[0] * radii[0] * jf, p[1] * radii[1] * jf, p[2] * radii[2] * jf))

        world_verts = transform_pts(scaled_verts, rx=rx, ry=ry, rz=rz, translate=center)
        if flat_bottom_y is not None:
            world_verts = [(p[0], max(flat_bottom_y, p[1]), p[2]) for p in world_verts]

        c_world = (
            sum(p[0] for p in world_verts) / len(world_verts),
            sum(p[1] for p in world_verts) / len(world_verts),
            sum(p[2] for p in world_verts) / len(world_verts),
        )
        if mirror_x:
            self.add_mirrored_part(mat, world_verts, faces, outward_center=c_world, bone=bone)
        else:
            self.add_raw_tris(mat, world_verts, faces, outward_center=c_world, bone=bone)

    def add_animation(self, name: str, tracks: List[dict]) -> None:
        """
        Adds an animation clip. Each track in `tracks` is:
          {"bone": bone_name, "times": [t0, ...], "rot_euler": [(rx, ry, rz), ...]}
        or
          {"bone": bone_name, "times": [t0, ...], "trans_delta": [(dx, dy, dz), ...]}
        """
        self.animations.append({"name": name, "tracks": tracks})

    def normalize_pivot_and_scale(self, target_height: Optional[float] = None, center_xz: bool = True) -> dict:
        all_pts = [p for items in self.tris_by_mat.values() for (tri, _) in items for p in tri]
        min_x = min(p[0] for p in all_pts)
        max_x = max(p[0] for p in all_pts)
        min_y = min(p[1] for p in all_pts)
        max_y = max(p[1] for p in all_pts)
        min_z = min(p[2] for p in all_pts)
        max_z = max(p[2] for p in all_pts)

        cx = (min_x + max_x) * 0.5 if center_xz else 0.0
        cz = (min_z + max_z) * 0.5 if center_xz else 0.0
        cur_h = max_y - min_y
        s = (target_height / cur_h) if (target_height is not None and cur_h > 1e-8) else 1.0

        for mat, items in self.tris_by_mat.items():
            updated = []
            for (p0, p1, p2), jws in items:
                q0 = ((p0[0] - cx) * s, (p0[1] - min_y) * s, (p0[2] - cz) * s)
                q1 = ((p1[0] - cx) * s, (p1[1] - min_y) * s, (p1[2] - cz) * s)
                q2 = ((p2[0] - cx) * s, (p2[1] - min_y) * s, (p2[2] - cz) * s)
                updated.append(((q0, q1, q2), jws))
            self.tris_by_mat[mat] = updated

        for idx, bone in enumerate(self.bones):
            if idx == 0 and bone["parent"] is None:
                bone["pos"] = (0.0, 0.0, 0.0)
            else:
                bp = bone["pos"]
                bone["pos"] = ((bp[0] - cx) * s, (bp[1] - min_y) * s, (bp[2] - cz) * s)

        for anim in self.animations:
            for tr in anim["tracks"]:
                if "trans_delta" in tr:
                    tr["trans_delta"] = [(d[0] * s, d[1] * s, d[2] * s) for d in tr["trans_delta"]]

        return self.stats()

    def stats(self) -> dict:
        all_pts = [p for items in self.tris_by_mat.values() for (tri, _) in items for p in tri]
        tri_count = sum(len(items) for items in self.tris_by_mat.values())
        min_x = min(p[0] for p in all_pts)
        max_x = max(p[0] for p in all_pts)
        min_y = min(p[1] for p in all_pts)
        max_y = max(p[1] for p in all_pts)
        min_z = min(p[2] for p in all_pts)
        max_z = max(p[2] for p in all_pts)
        return {
            "name": self.name,
            "triangles": tri_count,
            "bones": len(self.bones),
            "animations": [a["name"] for a in self.animations],
            "materials": list(self.tris_by_mat.keys()),
            "size": (round(max_x - min_x, 4), round(max_y - min_y, 4), round(max_z - min_z, 4)),
            "min": (round(min_x, 5), round(min_y, 5), round(min_z, 5)),
            "max": (round(max_x, 5), round(max_y, 5), round(max_z, 5)),
        }


def make_ring(center: Vec3, rx: float, rz: float, sides: int = 8, tilt_x: float = 0.0, tilt_z: float = 0.0) -> List[Vec3]:
    """CCW ring when viewed from +Y looking down (+X -> -Z -> -X -> +Z), ensuring outward normals in add_loft."""
    pts: List[Vec3] = []
    for i in range(sides):
        ang = (2.0 * math.pi * i) / sides
        p = (math.cos(ang) * rx, 0.0, -math.sin(ang) * rz)
        if tilt_x:
            p = rot_x(p, tilt_x)
        if tilt_z:
            p = rot_z(p, tilt_z)
        pts.append(v_add(p, center))
    return pts


# ---------------------------------------------------------------------------
# 1. cave-bat: Rigged Cave Bat with Glowing Purple Wing Crystals + Animations
# ---------------------------------------------------------------------------

def build_cave_bat() -> LowPolyBuilder:
    b = LowPolyBuilder("cave-bat")

    # Skeletal Hierarchy (+X is bat's Left wing, -X is bat's Right wing when facing +Z)
    b.add_bone("Root", None, (0.0, 0.0, 0.0))
    b.add_bone("Body", "Root", (0.0, 0.34, 0.0))
    b.add_bone("Head", "Body", (0.0, 0.49, 0.08))
    b.add_bone("Wing_Inner_L", "Body", (0.105, 0.43, 0.02))
    b.add_bone("Wing_Outer_L", "Wing_Inner_L", (0.255, 0.53, 0.05))
    b.add_bone("Wing_Inner_R", "Body", (-0.105, 0.43, 0.02))
    b.add_bone("Wing_Outer_R", "Wing_Inner_R", (-0.255, 0.53, 0.05))

    # Plump furry bat torso tilted forward (+Z)
    torso_rings = [
        make_ring((0.0, 0.14, -0.10), 0.058, 0.052, sides=8, tilt_x=16),
        make_ring((0.0, 0.25, -0.05), 0.120, 0.105, sides=8, tilt_x=14),
        make_ring((0.0, 0.37, 0.01), 0.140, 0.120, sides=8, tilt_x=10),
        make_ring((0.0, 0.46, 0.05), 0.105, 0.092, sides=8, tilt_x=8),
    ]
    b.add_loft("BatFurBody", torso_rings, outward_center=(0.0, 0.31, -0.02), bone="Body")
    b.add_icosphere("BatFurChest", center=(0.0, 0.36, 0.098), radii=(0.10, 0.11, 0.07), subdivisions=1, rx=10, bone="Body")

    # Pointed tail + hanging clawed talons touching y = 0
    b.add_prism("BatFurBody", base_center=(0.0, 0.16, -0.10), direction=(0.0, -0.85, -0.52), length=0.15, r_bottom=0.032, r_top=0.004, sides=5, bone="Body")
    b.add_prism("DarkIron", base_center=(0.055, 0.16, -0.02), direction=(0.08, -1.0, 0.18), length=0.165, r_bottom=0.025, r_top=0.013, sides=5, mirror_x=True, bone="Body")
    for toe_dx in (-0.016, 0.014):
        b.add_prism("BoneWhite", base_center=(0.068 + toe_dx, 0.018, 0.01), direction=(toe_dx * 2.0, -0.35, 0.94), length=0.050, r_bottom=0.013, r_top=0.003, sides=4, mirror_x=True, bone="Body")

    # Expressive bat head facing +Z
    b.add_icosphere("BatFurBody", center=(0.0, 0.54, 0.10), radii=(0.130, 0.116, 0.120), subdivisions=1, bone="Head")

    # Iconic oversized V-shaped bat ears
    ear_rings = [
        make_ring((0.068, 0.61, 0.09), 0.054, 0.034, sides=6, tilt_z=-20),
        make_ring((0.120, 0.72, 0.095), 0.045, 0.025, sides=6, tilt_z=-24),
        make_ring((0.156, 0.80, 0.105), 0.012, 0.008, sides=6, tilt_z=-26),
    ]
    b.add_loft("BatFurBody", ear_rings, mirror_x=True, outward_center=(0.11, 0.70, 0.095), bone="Head")
    b.add_prism(
        "BatEarInner",
        base_center=(0.085, 0.625, 0.115),
        direction=(0.45, 0.88, 0.08),
        length=0.15,
        r_bottom=0.030,
        r_top=0.005,
        sides=4,
        scale_xz=(1.0, 0.35),
        mirror_x=True,
        bone="Head",
    )

    # Bat nose-leaf, glowing magenta eyes, and white fangs (+Z)
    b.add_prism("BatEarInner", base_center=(0.0, 0.528, 0.210), direction=(0.0, 0.75, 0.66), length=0.068, r_bottom=0.036, r_top=0.006, sides=4, scale_xz=(1.0, 0.45), bone="Head")
    b.add_icosphere("BatEye_Emissive", center=(0.058, 0.560, 0.202), radii=(0.029, 0.024, 0.020), subdivisions=0, rz=-14, mirror_x=True, bone="Head")
    b.add_prism("BoneWhite", base_center=(0.036, 0.488, 0.206), direction=(0.0, -0.95, 0.25), length=0.052, r_bottom=0.013, r_top=0.002, sides=4, mirror_x=True, bone="Head")

    # Spread Bat Wings (+X Left, mirrored to -X Right) with smooth 2-bone skinning weights
    shoulder = (0.105, 0.43, 0.02)
    elbow = (0.255, 0.53, 0.05)
    wrist = (0.375, 0.58, 0.09)
    wingtip = (0.505, 0.49, -0.03)
    mid_finger = (0.435, 0.34, -0.09)
    inner_finger = (0.285, 0.27, -0.11)
    hip_anchor = (0.105, 0.27, -0.05)

    def wing_weight_fn(pt: Vec3) -> Dict[str, float]:
        ax = abs(pt[0])
        if ax <= 0.115:
            return {"Body": 0.75, "Wing_Inner_L": 0.25}
        if ax <= 0.255:
            t = (ax - 0.115) / 0.140
            return {"Body": max(0.0, 0.25 * (1.0 - t)), "Wing_Inner_L": 0.75 + 0.25 * t}
        t = min(1.0, (ax - 0.255) / 0.120)
        return {"Wing_Inner_L": 1.0 - t, "Wing_Outer_L": t}

    b.add_prism("BatFurBody", shoulder, v_sub(elbow, shoulder), v_len(v_sub(elbow, shoulder)), 0.028, 0.023, sides=6, mirror_x=True, bone="Wing_Inner_L")
    b.add_prism("BatFurBody", elbow, v_sub(wrist, elbow), v_len(v_sub(wrist, elbow)), 0.023, 0.019, sides=6, mirror_x=True, bone="Wing_Outer_L")
    b.add_prism("BatFurBody", wrist, v_sub(wingtip, wrist), v_len(v_sub(wingtip, wrist)), 0.017, 0.007, sides=5, mirror_x=True, bone="Wing_Outer_L")
    b.add_prism("BatFurBody", wrist, v_sub(mid_finger, wrist), v_len(v_sub(mid_finger, wrist)), 0.014, 0.006, sides=5, mirror_x=True, bone="Wing_Outer_L")
    b.add_prism("BatFurBody", elbow, v_sub(inner_finger, elbow), v_len(v_sub(inner_finger, elbow)), 0.014, 0.006, sides=5, mirror_x=True, bone="Wing_Inner_L")

    def add_wing_web(p_a: Vec3, p_b: Vec3, p_c: Vec3, arch_mid: Vec3, thickness: float = 0.018) -> None:
        # Order ring points CCW when viewed from +Y looking down so loft normals face outward!
        ring_2d = [p_a, p_b, arch_mid, p_c]
        # Signed area in (X, -Z) plane: ensure positive CCW in (+X, -Z)
        area = 0.0
        for i in range(4):
            x1, z1 = ring_2d[i][0], -ring_2d[i][2]
            x2, z2 = ring_2d[(i + 1) % 4][0], -ring_2d[(i + 1) % 4][2]
            area += x1 * z2 - x2 * z1
        if area < 0.0:
            ring_2d.reverse()

        pts_bot = [(p[0], p[1] - thickness * 0.5, p[2] - 0.006) for p in ring_2d]
        pts_top = [(p[0], p[1] + thickness * 0.5, p[2] + 0.006) for p in ring_2d]
        mid_c = (
            sum(p[0] for p in ring_2d) / 4.0,
            sum(p[1] for p in ring_2d) / 4.0,
            sum(p[2] for p in ring_2d) / 4.0,
        )
        b.add_loft("BatWingMembrane", [pts_bot, pts_top], mirror_x=True, outward_center=mid_c, weight_fn=wing_weight_fn)

    add_wing_web(wrist, wingtip, mid_finger, (0.455, 0.43, -0.04))
    add_wing_web(elbow, wrist, mid_finger, (0.355, 0.36, -0.09))
    add_wing_web(elbow, mid_finger, inner_finger, (0.355, 0.32, -0.08))
    add_wing_web(shoulder, elbow, inner_finger, (0.205, 0.30, -0.07))
    add_wing_web(shoulder, inner_finger, hip_anchor, (0.195, 0.27, -0.08))

    # Vivid Glowing Purple Crystal Clusters on Wings
    b.add_crystal("CrystalPurple_Emissive", base_center=(0.368, 0.565, 0.085), direction=(0.38, 0.82, 0.42), length=0.165, radius=0.038, sides=6, mirror_x=True, bone="Wing_Outer_L")
    b.add_crystal("CrystalPurple_Emissive", base_center=(0.392, 0.555, 0.070), direction=(0.75, 0.52, 0.38), length=0.115, radius=0.027, sides=5, mirror_x=True, bone="Wing_Outer_L")
    b.add_crystal("CrystalPurple_Emissive", base_center=(0.250, 0.520, 0.045), direction=(0.22, 0.88, 0.40), length=0.115, radius=0.028, sides=5, mirror_x=True, bone="Wing_Inner_L")
    b.add_crystal("CrystalPurple_Emissive", base_center=(0.455, 0.505, 0.010), direction=(0.82, 0.48, 0.25), length=0.090, radius=0.021, sides=5, mirror_x=True, bone="Wing_Outer_L")

    # Animations: 'Fly' (looping 0.8s wing flap + hover) & 'Attack_Swoop' (0.8s bite lunge)
    t_fly = [0.0, 0.2, 0.4, 0.6, 0.8]
    b.add_animation("Fly", [
        {"bone": "Body", "times": t_fly, "trans_delta": [(0, 0.0, 0), (0, 0.055, 0), (0, 0.0, 0), (0, -0.045, 0), (0, 0.0, 0)]},
        {"bone": "Body", "times": t_fly, "rot_euler": [(4, 0, 0), (-5, 0, 0), (4, 0, 0), (8, 0, 0), (4, 0, 0)]},
        {"bone": "Wing_Inner_L", "times": t_fly, "rot_euler": [(0, 0, 26), (0, -8, -28), (0, 0, 26), (0, 8, -24), (0, 0, 26)]},
        {"bone": "Wing_Outer_L", "times": t_fly, "rot_euler": [(0, 0, 18), (0, 0, 32), (0, 0, -22), (0, 0, -28), (0, 0, 18)]},
        {"bone": "Wing_Inner_R", "times": t_fly, "rot_euler": [(0, 0, -26), (0, 8, 28), (0, 0, -26), (0, -8, 24), (0, 0, -26)]},
        {"bone": "Wing_Outer_R", "times": t_fly, "rot_euler": [(0, 0, -18), (0, 0, -32), (0, 0, 22), (0, 0, 28), (0, 0, -18)]},
    ])
    b.add_animation("Attack_Swoop", [
        {"bone": "Body", "times": [0.0, 0.25, 0.48, 0.8], "trans_delta": [(0, 0, 0), (0, 0.08, -0.08), (0, -0.03, 0.16), (0, 0, 0)]},
        {"bone": "Head", "times": [0.0, 0.25, 0.48, 0.8], "rot_euler": [(0, 0, 0), (-18, 0, 0), (22, 0, 0), (0, 0, 0)]},
        {"bone": "Wing_Inner_L", "times": [0.0, 0.25, 0.48, 0.8], "rot_euler": [(0, 0, 0), (0, -22, 34), (0, 24, -30), (0, 0, 0)]},
        {"bone": "Wing_Inner_R", "times": [0.0, 0.25, 0.48, 0.8], "rot_euler": [(0, 0, 0), (0, 22, -34), (0, -24, 30), (0, 0, 0)]},
    ])

    b.normalize_pivot_and_scale(target_height=0.76, center_xz=True)
    return b


# ---------------------------------------------------------------------------
# 2. crystal-beetle: Rigged Beetle with Glowing Green Back Crystals + Animations
# ---------------------------------------------------------------------------

def build_crystal_beetle() -> LowPolyBuilder:
    b = LowPolyBuilder("crystal-beetle")

    b.add_bone("Root", None, (0.0, 0.0, 0.0))
    b.add_bone("Body", "Root", (0.0, 0.22, -0.02))
    b.add_bone("Head_Horn", "Body", (0.0, 0.22, 0.26))
    b.add_bone("Leg_FL", "Body", (0.18, 0.19, 0.17))
    b.add_bone("Leg_ML", "Body", (0.22, 0.18, -0.02))
    b.add_bone("Leg_BL", "Body", (0.20, 0.18, -0.21))
    b.add_bone("Leg_FR", "Body", (-0.18, 0.19, 0.17))
    b.add_bone("Leg_MR", "Body", (-0.22, 0.18, -0.02))
    b.add_bone("Leg_BR", "Body", (-0.20, 0.18, -0.21))

    # Heavy domed armored carapace
    shell_rings = [
        make_ring((0.0, 0.14, -0.06), 0.24, 0.30, sides=10),
        make_ring((0.0, 0.26, -0.06), 0.30, 0.36, sides=10),
        make_ring((0.0, 0.38, -0.05), 0.26, 0.31, sides=10),
        make_ring((0.0, 0.44, -0.04), 0.15, 0.19, sides=10),
    ]
    b.add_loft("BeetleShellDark", shell_rings, outward_center=(0.0, 0.28, -0.05), bone="Body")

    # Raised armored wing-case plates parted for crystal eruption
    b.add_icosphere("BeetleShellTeal", center=(0.115, 0.33, -0.06), radii=(0.16, 0.135, 0.27), subdivisions=1, rz=-14, rx=-5, mirror_x=True, bone="Body")

    # Thorax shield & head + horn facing +Z
    b.add_icosphere("BeetleShellTeal", center=(0.0, 0.27, 0.22), radii=(0.22, 0.14, 0.14), subdivisions=1, rx=12, bone="Head_Horn")
    b.add_icosphere("BeetleShellDark", center=(0.0, 0.21, 0.33), radii=(0.14, 0.10, 0.11), subdivisions=1, bone="Head_Horn")

    horn_rings = [
        make_ring((0.0, 0.23, 0.38), 0.054, 0.050, sides=6, tilt_x=55),
        make_ring((0.0, 0.28, 0.46), 0.040, 0.036, sides=6, tilt_x=35),
        make_ring((0.0, 0.38, 0.51), 0.028, 0.025, sides=6, tilt_x=12),
        make_ring((0.0, 0.47, 0.52), 0.013, 0.013, sides=6, tilt_x=0),
    ]
    b.add_loft("BeetleHorn", horn_rings, bone="Head_Horn")
    b.add_prism("BeetleHorn", base_center=(0.008, 0.455, 0.518), direction=(0.55, 0.80, 0.22), length=0.062, r_bottom=0.016, r_top=0.003, sides=4, mirror_x=True, bone="Head_Horn")

    # Pincer mandibles & glowing lime eyes (+Z)
    b.add_prism("BeetleHorn", base_center=(0.095, 0.175, 0.385), direction=(-0.32, -0.10, 0.94), length=0.115, r_bottom=0.028, r_top=0.006, sides=5, mirror_x=True, bone="Head_Horn")
    b.add_icosphere("BeetleEye_Emissive", center=(0.110, 0.238, 0.368), radii=(0.032, 0.026, 0.028), subdivisions=0, mirror_x=True, bone="Head_Horn")

    # 3 Pairs of rigged insect legs planted cleanly at y = 0
    leg_specs = [
        ("Leg_FL", (0.18, 0.19, 0.17), (0.34, 0.25, 0.26), (0.42, 0.0, 0.31)),
        ("Leg_ML", (0.22, 0.18, -0.02), (0.41, 0.24, -0.01), (0.47, 0.0, -0.01)),
        ("Leg_BL", (0.20, 0.18, -0.21), (0.37, 0.24, -0.29), (0.43, 0.0, -0.36)),
    ]
    for bname, hip, knee, foot in leg_specs:
        b.add_prism("BeetleLeg", hip, v_sub(knee, hip), v_len(v_sub(knee, hip)), 0.038, 0.030, sides=6, mirror_x=True, bone=bname)
        b.add_icosphere("BeetleHorn", center=knee, radii=(0.036, 0.036, 0.036), subdivisions=0, mirror_x=True, bone=bname)
        b.add_prism("BeetleLeg", knee, v_sub(foot, knee), v_len(v_sub(foot, knee)), 0.032, 0.013, sides=5, mirror_x=True, bone=bname)

    # Dorsal rock crust + 8 Glowing Emerald-Green Crystals
    b.add_icosphere("CaveRockDark", center=(0.0, 0.40, -0.05), radii=(0.14, 0.06, 0.22), subdivisions=0, jitter=0.12, seed=2.0, bone="Body")
    b.add_crystal("CrystalGreen_Emissive", base_center=(0.0, 0.40, -0.02), direction=(0.0, 0.97, -0.22), length=0.37, radius=0.076, sides=6, bone="Body")
    b.add_crystal("CrystalGreen_Emissive", base_center=(0.088, 0.38, 0.05), direction=(0.48, 0.84, 0.24), length=0.28, radius=0.055, sides=6, mirror_x=True, bone="Body")
    b.add_crystal("CrystalGreenDeep_Emissive", base_center=(0.098, 0.36, -0.14), direction=(0.56, 0.74, -0.36), length=0.26, radius=0.050, sides=5, mirror_x=True, bone="Body")
    b.add_crystal("CrystalGreen_Emissive", base_center=(0.0, 0.35, -0.22), direction=(0.0, 0.68, -0.73), length=0.23, radius=0.046, sides=5, bone="Body")
    b.add_crystal("CrystalGreenDeep_Emissive", base_center=(0.058, 0.40, 0.14), direction=(0.28, 0.90, 0.32), length=0.18, radius=0.036, sides=5, mirror_x=True, bone="Body")

    # Animations: 'Walk' (alternating tripod insect gait, 0.6s loop) & 'Horn_Charge' (0.8s clip)
    tw = [0.0, 0.15, 0.30, 0.45, 0.60]
    b.add_animation("Walk", [
        {"bone": "Body", "times": tw, "trans_delta": [(0, 0, 0), (0, 0.022, 0), (0, 0, 0), (0, 0.022, 0), (0, 0, 0)]},
        {"bone": "Body", "times": tw, "rot_euler": [(0, -3, 3), (0, 0, 0), (0, 3, -3), (0, 0, 0), (0, -3, 3)]},
        # Tripod A: FL, MR, BL
        {"bone": "Leg_FL", "times": tw, "rot_euler": [(0, -18, 0), (0, 0, 10), (0, 18, 0), (0, 0, -4), (0, -18, 0)]},
        {"bone": "Leg_MR", "times": tw, "rot_euler": [(0, 18, 0), (0, 0, -10), (0, -18, 0), (0, 0, 4), (0, 18, 0)]},
        {"bone": "Leg_BL", "times": tw, "rot_euler": [(0, -18, 0), (0, 0, 10), (0, 18, 0), (0, 0, -4), (0, -18, 0)]},
        # Tripod B: FR, ML, BR (180 deg out of phase)
        {"bone": "Leg_FR", "times": tw, "rot_euler": [(0, -18, 0), (0, 0, 4), (0, 18, 0), (0, 0, -10), (0, -18, 0)]},
        {"bone": "Leg_ML", "times": tw, "rot_euler": [(0, 18, 0), (0, 0, -4), (0, -18, 0), (0, 0, 10), (0, 18, 0)]},
        {"bone": "Leg_BR", "times": tw, "rot_euler": [(0, -18, 0), (0, 0, 4), (0, 18, 0), (0, 0, -10), (0, -18, 0)]},
    ])
    b.add_animation("Horn_Charge", [
        {"bone": "Body", "times": [0.0, 0.28, 0.52, 0.80], "rot_euler": [(0, 0, 0), (10, 0, 0), (-12, 0, 0), (0, 0, 0)]},
        {"bone": "Head_Horn", "times": [0.0, 0.28, 0.52, 0.80], "rot_euler": [(0, 0, 0), (20, 0, 0), (-28, 0, 0), (0, 0, 0)]},
    ])

    b.normalize_pivot_and_scale(target_height=0.73, center_xz=True)
    return b


# ---------------------------------------------------------------------------
# 3. miner-hero: Rigged Cute Miner Hero Holding Pickaxe (~1.20m) + 3 Clips
# ---------------------------------------------------------------------------

def build_miner_hero() -> LowPolyBuilder:
    b = LowPolyBuilder("miner-hero")

    # Skeletal Rig (+X = character's Left side, -X = character's Right side holding Pickaxe)
    b.add_bone("Root", None, (0.0, 0.0, 0.0))
    b.add_bone("Hips", "Root", (0.0, 0.30, 0.0))
    b.add_bone("Spine", "Hips", (0.0, 0.44, 0.0))
    b.add_bone("Head", "Spine", (0.0, 0.68, 0.02))
    b.add_bone("Arm_L", "Spine", (0.18, 0.60, 0.01))
    b.add_bone("Arm_R", "Spine", (-0.18, 0.60, 0.01))
    b.add_bone("Weapon_Pickaxe", "Arm_R", (-0.30, 0.50, 0.14))
    b.add_bone("Leg_L", "Hips", (0.105, 0.28, 0.0))
    b.add_bone("Leg_R", "Hips", (-0.105, 0.28, 0.0))

    # Sturdy work boots facing +Z (planted at y = 0)
    b.add_box("MinerLeather", center=(0.105, 0.065, 0.01), size=(0.125, 0.13, 0.18), top_scale=(0.90, 0.88), mirror_x=True, bone="Leg_L")
    b.add_box("MinerLeather", center=(0.105, 0.042, 0.065), size=(0.130, 0.084, 0.13), top_scale=(0.92, 0.85), mirror_x=True, bone="Leg_L")
    b.add_box("DarkIron", center=(0.105, 0.032, 0.115), size=(0.120, 0.062, 0.05), top_scale=(0.90, 0.85), mirror_x=True, bone="Leg_L")

    # Chibi legs in blue denim overalls
    b.add_prism("MinerOverallsBlue", base_center=(0.105, 0.12, 0.0), direction=(0.0, 1.0, 0.0), length=0.19, r_bottom=0.070, r_top=0.078, sides=8, mirror_x=True, bone="Leg_L")

    # Rounded chunky miner torso (overalls + orange work shirt)
    torso_lower = [
        make_ring((0.0, 0.28, 0.0), 0.188, 0.148, sides=10),
        make_ring((0.0, 0.43, 0.0), 0.208, 0.162, sides=10),
        make_ring((0.0, 0.54, 0.0), 0.192, 0.152, sides=10),
    ]
    b.add_loft("MinerOverallsBlue", torso_lower, outward_center=(0.0, 0.41, 0.0), bone="Spine")

    torso_upper = [
        make_ring((0.0, 0.53, 0.0), 0.190, 0.148, sides=10),
        make_ring((0.0, 0.65, 0.0), 0.168, 0.134, sides=10),
    ]
    b.add_loft("MinerShirtOrange", torso_upper, outward_center=(0.0, 0.59, 0.0), bone="Spine")

    # Overall straps + leather tool belt + brass buckle (+Z)
    b.add_box("MinerOverallsBlue", center=(0.088, 0.59, 0.128), size=(0.050, 0.13, 0.042), rx=-10, mirror_x=True, bone="Spine")
    b.add_prism("MinerLeather", base_center=(0.0, 0.39, 0.0), direction=(0.0, 1.0, 0.0), length=0.065, r_bottom=0.208, r_top=0.210, sides=10, scale_xz=(1.02, 0.80), bone="Spine")
    b.add_box("BrassGold", center=(0.0, 0.422, 0.165), size=(0.078, 0.070, 0.030), bone="Spine")

    # Mining backpack on back (-Z) with glowing Sky-Blue crystals!
    b.add_box("MinerLeather", center=(0.0, 0.51, -0.195), size=(0.25, 0.25, 0.14), top_scale=(0.92, 0.92), bone="Spine")
    b.add_box("WoodMid", center=(0.0, 0.595, -0.20), size=(0.26, 0.062, 0.15), bone="Spine")
    b.add_crystal("CrystalSkyBlue_Emissive", base_center=(-0.048, 0.615, -0.195), direction=(-0.25, 0.88, -0.38), length=0.17, radius=0.038, sides=6, bone="Spine")
    b.add_crystal("CrystalSkyBlue_Emissive", base_center=(0.058, 0.605, -0.205), direction=(0.35, 0.80, -0.48), length=0.14, radius=0.030, sides=5, bone="Spine")

    # Cute oversized chibi head facing +Z
    b.add_icosphere("MinerSkin", center=(0.0, 0.79, 0.02), radii=(0.178, 0.168, 0.168), subdivisions=1, bone="Head")
    b.add_icosphere("MinerBeard", center=(0.0, 0.80, -0.025), radii=(0.176, 0.155, 0.158), subdivisions=0, bone="Head")
    b.add_icosphere("MinerSkin", center=(0.175, 0.78, 0.01), radii=(0.036, 0.046, 0.030), subdivisions=0, mirror_x=True, bone="Head")
    b.add_icosphere("MinerSkin", center=(0.0, 0.775, 0.192), radii=(0.038, 0.032, 0.036), subdivisions=0, bone="Head")
    b.add_icosphere("Charcoal", center=(0.070, 0.818, 0.172), radii=(0.026, 0.032, 0.020), subdivisions=0, mirror_x=True, bone="Head")
    b.add_icosphere("MinerBeard", center=(0.0, 0.70, 0.138), radii=(0.148, 0.108, 0.098), subdivisions=1, bone="Head")
    b.add_icosphere("MinerBeard", center=(0.054, 0.748, 0.184), radii=(0.064, 0.030, 0.036), subdivisions=0, rz=-16, mirror_x=True, bone="Head")

    # Bright Yellow Mining Helmet + Glowing Headlamp (+Z)
    b.add_prism(
        "MinerHelmetYellow",
        base_center=(0.0, 0.865, 0.025),
        direction=(0.0, 0.99, -0.06),
        length=0.044,
        r_bottom=0.240,
        r_top=0.224,
        sides=12,
        scale_xz=(0.98, 1.08),
        bone="Head",
    )
    helmet_rings = [
        make_ring((0.0, 0.895, 0.02), 0.202, 0.208, sides=12),
        make_ring((0.0, 0.985, 0.018), 0.180, 0.188, sides=12),
        make_ring((0.0, 1.065, 0.015), 0.128, 0.135, sides=12),
        make_ring((0.0, 1.108, 0.012), 0.058, 0.062, sides=12),
    ]
    b.add_loft("MinerHelmetYellow", helmet_rings, outward_center=(0.0, 0.98, 0.018), bone="Head")
    b.add_box("MinerHelmetYellow", center=(0.0, 1.088, 0.015), size=(0.054, 0.065, 0.245), top_scale=(0.75, 0.82), bone="Head")

    # Headlamp on +Z
    b.add_prism("DarkIron", base_center=(0.0, 0.965, 0.188), direction=(0.0, 0.05, 1.0), length=0.068, r_bottom=0.064, r_top=0.070, sides=8, bone="Head")
    b.add_prism("BrassGold", base_center=(0.0, 0.968, 0.246), direction=(0.0, 0.05, 1.0), length=0.018, r_bottom=0.070, r_top=0.066, sides=8, bone="Head")
    b.add_prism("HeadlampBeam_Emissive", base_center=(0.0, 0.969, 0.256), direction=(0.0, 0.05, 1.0), length=0.020, r_bottom=0.054, r_top=0.046, sides=8, bone="Head")

    # Left arm (+X) in balanced ready stance with crystal sample pouch
    l_shoulder = (0.18, 0.60, 0.01)
    l_hand = (0.33, 0.45, 0.10)
    b.add_prism("MinerShirtOrange", l_shoulder, v_sub(l_hand, l_shoulder), v_len(v_sub(l_hand, l_shoulder)), 0.056, 0.048, sides=7, bone="Arm_L")
    b.add_icosphere("MinerLeather", center=(0.34, 0.435, 0.115), radii=(0.058, 0.054, 0.060), subdivisions=0, bone="Arm_L")
    b.add_crystal("CrystalSkyBlue_Emissive", base_center=(0.215, 0.39, 0.04), direction=(0.72, -0.60, 0.30), length=0.12, radius=0.030, sides=5, bone="Spine")

    # Right arm (-X) holding chunky Pickaxe!
    r_shoulder = (-0.18, 0.60, 0.01)
    r_hand = (-0.30, 0.50, 0.14)
    b.add_prism("MinerShirtOrange", r_shoulder, v_sub(r_hand, r_shoulder), v_len(v_sub(r_hand, r_shoulder)), 0.056, 0.049, sides=7, bone="Arm_R")
    b.add_icosphere("MinerLeather", center=r_hand, radii=(0.060, 0.056, 0.062), subdivisions=0, bone="Weapon_Pickaxe")

    pick_bot = (-0.25, 0.33, 0.04)
    pick_top = (-0.40, 0.88, 0.28)
    shaft_dir = v_sub(pick_top, pick_bot)
    shaft_len = v_len(shaft_dir)
    b.add_prism("WoodMid", pick_bot, shaft_dir, shaft_len, 0.028, 0.032, sides=6, bone="Weapon_Pickaxe")
    b.add_prism("DarkIron", pick_bot, v_mul(shaft_dir, -1.0), 0.036, 0.034, 0.024, sides=6, bone="Weapon_Pickaxe")

    head_center = v_lerp(pick_bot, pick_top, 0.88)
    b.add_box("DarkIron", center=head_center, size=(0.088, 0.098, 0.098), rz=18, rx=-22, bone="Weapon_Pickaxe")

    blade_fwd_dir = v_norm((-0.38, -0.18, 0.90))
    blade_back_dir = v_norm((0.38, 0.12, -0.91))
    b.add_prism("SteelBlade", head_center, blade_fwd_dir, 0.21, 0.042, 0.022, sides=4, scale_xz=(0.65, 1.15), bone="Weapon_Pickaxe")
    b.add_prism("CrystalSkyBlue_Emissive", v_add(head_center, v_mul(blade_fwd_dir, 0.19)), v_norm((-0.32, -0.36, 0.87)), 0.105, 0.024, 0.004, sides=4, bone="Weapon_Pickaxe")
    b.add_prism("SteelBlade", head_center, blade_back_dir, 0.18, 0.040, 0.020, sides=4, scale_xz=(0.65, 1.15), bone="Weapon_Pickaxe")
    b.add_prism("SteelBlade", v_add(head_center, v_mul(blade_back_dir, 0.17)), v_norm((0.32, -0.10, -0.94)), 0.085, 0.020, 0.004, sides=4, bone="Weapon_Pickaxe")

    # Animations: 'Idle', 'Run', 'Mine_Swing'
    ti = [0.0, 0.4, 0.8, 1.2, 1.6]
    b.add_animation("Idle", [
        {"bone": "Hips", "times": ti, "trans_delta": [(0, 0, 0), (0, 0.02, 0), (0, 0, 0), (0, 0.02, 0), (0, 0, 0)]},
        {"bone": "Head", "times": ti, "rot_euler": [(0, 0, 0), (-2, 8, 0), (0, 0, 0), (-2, -8, 0), (0, 0, 0)]},
        {"bone": "Arm_R", "times": ti, "rot_euler": [(0, 0, 0), (-5, 0, -3), (0, 0, 0), (-5, 0, -3), (0, 0, 0)]},
    ])
    tr = [0.0, 0.2, 0.4, 0.6, 0.8]
    b.add_animation("Run", [
        {"bone": "Hips", "times": tr, "trans_delta": [(0, 0.01, 0), (0, 0.045, 0), (0, 0.01, 0), (0, 0.045, 0), (0, 0.01, 0)]},
        {"bone": "Spine", "times": tr, "rot_euler": [(7, -6, 0), (5, 0, 0), (7, 6, 0), (5, 0, 0), (7, -6, 0)]},
        {"bone": "Leg_L", "times": tr, "rot_euler": [(-32, 0, 0), (0, 0, 0), (32, 0, 0), (0, 0, 0), (-32, 0, 0)]},
        {"bone": "Leg_R", "times": tr, "rot_euler": [(32, 0, 0), (0, 0, 0), (-32, 0, 0), (0, 0, 0), (32, 0, 0)]},
        {"bone": "Arm_L", "times": tr, "rot_euler": [(26, 0, 0), (0, 0, 0), (-26, 0, 0), (0, 0, 0), (26, 0, 0)]},
        {"bone": "Arm_R", "times": tr, "rot_euler": [(-18, 0, 0), (0, 0, 0), (18, 0, 0), (0, 0, 0), (-18, 0, 0)]},
    ])
    ts = [0.0, 0.22, 0.42, 0.70]
    b.add_animation("Mine_Swing", [
        {"bone": "Spine", "times": ts, "rot_euler": [(0, 0, 0), (-10, -18, 0), (14, 20, 0), (0, 0, 0)]},
        {"bone": "Arm_R", "times": ts, "rot_euler": [(0, 0, 0), (-52, -12, -10), (42, 16, 8), (0, 0, 0)]},
        {"bone": "Weapon_Pickaxe", "times": ts, "rot_euler": [(0, 0, 0), (-20, 0, 0), (32, 0, 0), (0, 0, 0)]},
    ])

    b.normalize_pivot_and_scale(target_height=1.20, center_xz=True)
    return b


# ---------------------------------------------------------------------------
# 4. dynamite-crate: Stylized TNT Wooden Crate Prop with Dynamite Bundle
# ---------------------------------------------------------------------------

def build_dynamite_crate() -> LowPolyBuilder:
    b = LowPolyBuilder("dynamite-crate")

    b.add_box("WoodDark", center=(0.0, 0.34, 0.0), size=(0.60, 0.64, 0.60), top_scale=(1.06, 1.06))

    for sx in (-1.0, 1.0):
        for sz in (-1.0, 1.0):
            b.add_box("WoodLight", center=(sx * 0.305, 0.34, sz * 0.305), size=(0.088, 0.68, 0.088), rz=-sx * 1.8, rx=sz * 1.8)
            b.add_box("DarkIron", center=(sx * 0.305, 0.055, sz * 0.305), size=(0.108, 0.11, 0.108))
            b.add_box("DarkIron", center=(sx * 0.316, 0.635, sz * 0.316), size=(0.112, 0.10, 0.112))

    for y_pos, span, thick in [(0.055, 0.56, 0.088), (0.635, 0.58, 0.090)]:
        for sgn in (-1.0, 1.0):
            b.add_box("WoodMid", center=(0.0, y_pos, sgn * 0.31), size=(span, thick, 0.085))
            b.add_box("WoodMid", center=(sgn * 0.31, y_pos, 0.0), size=(0.085, thick, span))

    for i in range(-2, 3):
        mat = "WoodLight" if i % 2 == 0 else "WoodMid"
        b.add_box(mat, center=(i * 0.115, 0.675, 0.0), size=(0.104, 0.036, 0.58))

    for sgn_x in (-1.0, 1.0):
        b.add_box("WoodMid", center=(sgn_x * 0.310, 0.345, 0.0), size=(0.044, 0.62, 0.075), rx=42)
        b.add_box("WoodLight", center=(sgn_x * 0.314, 0.345, 0.0), size=(0.044, 0.62, 0.075), rx=-42)

    for sgn_z in (1.0, -1.0):
        z_plate = sgn_z * 0.314
        z_letter = sgn_z * 0.336
        b.add_box("DynamiteDarkRed", center=(0.0, 0.35, z_plate), size=(0.54, 0.24, 0.032))
        b.add_box("LabelCream", center=(0.0, 0.35, z_plate + sgn_z * 0.014), size=(0.48, 0.18, 0.020))

        for tx in (-0.155, 0.155):
            b.add_box("DynamiteRed", center=(tx, 0.35, z_letter), size=(0.030, 0.125, 0.022))
            b.add_box("DynamiteRed", center=(tx, 0.40, z_letter), size=(0.095, 0.030, 0.022))
        b.add_box("DynamiteRed", center=(-0.042 * sgn_z, 0.35, z_letter), size=(0.028, 0.125, 0.022))
        b.add_box("DynamiteRed", center=(0.042 * sgn_z, 0.35, z_letter), size=(0.028, 0.125, 0.022))
        b.add_box("DynamiteRed", center=(0.0, 0.35, z_letter), size=(0.026, 0.132, 0.022), rz=32 * sgn_z)

    stick_dir = v_norm((0.88, 0.10, 0.46))
    stick_offsets = [
        (-0.14, 0.728, -0.09),
        (-0.11, 0.728, -0.15),
        (-0.115, 0.790, -0.12),
    ]
    for st_base in stick_offsets:
        b.add_prism("DynamiteRed", base_center=st_base, direction=stick_dir, length=0.31, r_bottom=0.042, r_top=0.042, sides=8)
        for t_strap in (0.07, 0.22):
            b.add_prism("Charcoal", base_center=v_add(st_base, v_mul(stick_dir, t_strap)), direction=stick_dir, length=0.030, r_bottom=0.046, r_top=0.046, sides=8)
        fuse_start = v_add(st_base, v_mul(stick_dir, 0.31))
        b.add_prism("FuseCord", base_center=fuse_start, direction=(0.75, 0.55, 0.36), length=0.075, r_bottom=0.010, r_top=0.006, sides=5)

    b.normalize_pivot_and_scale(target_height=0.86, center_xz=True)
    return b


# ---------------------------------------------------------------------------
# 5. crystal-cluster: Glowing Amber Crystal Cluster on Cave Rock
# ---------------------------------------------------------------------------

def build_crystal_cluster() -> LowPolyBuilder:
    b = LowPolyBuilder("crystal-cluster")

    b.add_icosphere("CaveRockDark", center=(0.0, 0.15, 0.0), radii=(0.48, 0.22, 0.44), subdivisions=1, jitter=0.14, seed=1.3, flat_bottom_y=0.0)
    b.add_icosphere("CaveRockMid", center=(-0.24, 0.12, 0.16), radii=(0.24, 0.16, 0.22), subdivisions=0, jitter=0.15, seed=2.7, flat_bottom_y=0.0)
    b.add_icosphere("CaveRockMid", center=(0.26, 0.13, -0.14), radii=(0.25, 0.18, 0.24), subdivisions=0, jitter=0.15, seed=4.1, flat_bottom_y=0.0)
    b.add_icosphere("CaveRockDark", center=(0.06, 0.11, -0.26), radii=(0.26, 0.17, 0.20), subdivisions=0, jitter=0.12, seed=5.5, flat_bottom_y=0.0)

    crystals = [
        ("CrystalAmberBright_Emissive", (0.0, 0.22, 0.02), (0.03, 0.98, 0.16), 0.96, 0.150, 6),
        ("CrystalAmber_Emissive", (-0.16, 0.20, 0.06), (-0.42, 0.88, 0.22), 0.72, 0.112, 6),
        ("CrystalAmber_Emissive", (0.17, 0.20, 0.04), (0.45, 0.86, 0.20), 0.68, 0.108, 6),
        ("CrystalAmberBright_Emissive", (0.04, 0.21, -0.14), (0.10, 0.84, -0.52), 0.64, 0.100, 6),
        ("CrystalAmber_Emissive", (-0.08, 0.18, 0.17), (-0.22, 0.76, 0.60), 0.54, 0.088, 5),
        ("CrystalAmberBright_Emissive", (0.22, 0.16, 0.16), (0.58, 0.68, 0.44), 0.48, 0.076, 5),
        ("CrystalAmber_Emissive", (-0.24, 0.16, -0.12), (-0.62, 0.66, -0.42), 0.50, 0.080, 6),
        ("CrystalAmberBright_Emissive", (0.20, 0.16, -0.18), (0.55, 0.70, -0.45), 0.44, 0.070, 5),
        ("CrystalAmber_Emissive", (0.02, 0.15, 0.24), (0.08, 0.60, 0.79), 0.38, 0.064, 5),
    ]
    for mat, pos, d, length, rad, sides in crystals:
        b.add_crystal(mat, base_center=pos, direction=d, length=length, radius=rad, sides=sides)

    b.normalize_pivot_and_scale(target_height=1.16, center_xz=True)
    return b


# ---------------------------------------------------------------------------
# 6. mine-lantern-post: Wooden Mine Post with Rigged Swaying Lantern (+Z Arm)
# ---------------------------------------------------------------------------

def build_mine_lantern_post() -> LowPolyBuilder:
    b = LowPolyBuilder("mine-lantern-post")

    post_z = -0.16
    lantern_z = 0.30

    b.add_bone("Root", None, (0.0, 0.0, 0.0))
    b.add_bone("Lantern_Swing", "Root", (0.0, 1.60, lantern_z))

    # Stone foundation & wooden foot braces (Root)
    b.add_prism("CaveRockDark", base_center=(0.0, 0.0, post_z * 0.5), direction=(0.0, 1.0, 0.0), length=0.11, r_bottom=0.35, r_top=0.28, sides=8, scale_xz=(0.92, 1.12), bone="Root")
    b.add_box("WoodDark", center=(0.0, 0.075, post_z), size=(0.54, 0.095, 0.12), top_scale=(0.85, 0.90), bone="Root")
    b.add_box("WoodDark", center=(0.0, 0.075, post_z + 0.06), size=(0.12, 0.095, 0.60), top_scale=(0.90, 0.85), bone="Root")
    b.add_prism("WoodMid", base_center=(0.20, 0.08, post_z), direction=(-0.62, 0.78, 0.0), length=0.28, r_bottom=0.045, r_top=0.036, sides=4, mirror_x=True, bone="Root")

    # Vertical square timber post + pointed cap
    b.add_box("WoodMid", center=(0.0, 0.93, post_z), size=(0.155, 1.72, 0.155), top_scale=(0.88, 0.88), bone="Root")
    b.add_prism("WoodLight", base_center=(0.0, 1.79, post_z), direction=(0.0, 1.0, 0.0), length=0.085, r_bottom=0.102, r_top=0.015, sides=4, twist_deg=45, bone="Root")

    for band_y in (0.34, 1.18, 1.66):
        b.add_box("DarkIron", center=(0.0, band_y, post_z), size=(0.172, 0.052, 0.172), bone="Root")

    # Horizontal +Z cross-arm & 45-degree diagonal strut
    b.add_box("WoodLight", center=(0.0, 1.66, 0.08), size=(0.125, 0.125, 0.70), bone="Root")
    strut_start = (0.0, 1.24, post_z + 0.04)
    strut_end = (0.0, 1.63, 0.18)
    b.add_prism("WoodDark", strut_start, v_sub(strut_end, strut_start), v_len(v_sub(strut_end, strut_start)), 0.052, 0.052, sides=4, twist_deg=45, bone="Root")
    b.add_box("DarkIron", center=(0.0, 1.66, lantern_z), size=(0.142, 0.142, 0.060), bone="Root")

    # Hanging Lantern weighted to 'Lantern_Swing' so it sways gently like a pendulum!
    b.add_prism("DarkIron", base_center=(0.0, 1.60, lantern_z), direction=(0.0, -1.0, 0.0), length=0.14, r_bottom=0.020, r_top=0.020, sides=6, bone="Lantern_Swing")
    b.add_icosphere("BrassGold", center=(0.0, 1.47, lantern_z), radii=(0.040, 0.030, 0.040), subdivisions=0, bone="Lantern_Swing")

    b.add_prism("DarkIron", base_center=(0.0, 1.38, lantern_z), direction=(0.0, 1.0, 0.0), length=0.085, r_bottom=0.185, r_top=0.058, sides=6, bone="Lantern_Swing")
    b.add_prism("DarkIron", base_center=(0.0, 1.35, lantern_z), direction=(0.0, 1.0, 0.0), length=0.035, r_bottom=0.205, r_top=0.185, sides=6, bone="Lantern_Swing")
    b.add_prism("LanternGlow_Emissive", base_center=(0.0, 1.10, lantern_z), direction=(0.0, 1.0, 0.0), length=0.25, r_bottom=0.115, r_top=0.135, sides=6, bone="Lantern_Swing")

    for i in range(6):
        ang = (2.0 * math.pi * i) / 6.0
        bx0, bz0 = math.cos(ang) * 0.132, lantern_z - math.sin(ang) * 0.132
        bx1, bz1 = math.cos(ang) * 0.155, lantern_z - math.sin(ang) * 0.155
        p_bot = (bx0, 1.09, bz0)
        p_top = (bx1, 1.36, bz1)
        b.add_prism("DarkIron", p_bot, v_sub(p_top, p_bot), v_len(v_sub(p_top, p_bot)), 0.015, 0.015, sides=4, bone="Lantern_Swing")

    b.add_prism("DarkIron", base_center=(0.0, 1.05, lantern_z), direction=(0.0, 1.0, 0.0), length=0.052, r_bottom=0.125, r_top=0.158, sides=6, bone="Lantern_Swing")
    b.add_prism("BrassGold", base_center=(0.0, 1.05, lantern_z), direction=(0.0, -1.0, 0.0), length=0.060, r_bottom=0.044, r_top=0.008, sides=6, bone="Lantern_Swing")

    # Small glowing amber crystals beside the stone post base
    b.add_crystal("CrystalAmber_Emissive", base_center=(0.20, 0.06, post_z + 0.14), direction=(0.45, 0.85, 0.25), length=0.28, radius=0.055, sides=5, bone="Root")
    b.add_crystal("CrystalAmberBright_Emissive", base_center=(0.14, 0.07, post_z + 0.20), direction=(0.20, 0.88, 0.42), length=0.19, radius=0.038, sides=5, bone="Root")

    b.add_animation("Lantern_Sway", [
        {"bone": "Lantern_Swing", "times": [0.0, 0.45, 0.90, 1.35, 1.80], "rot_euler": [(0, 0, -7), (3, 0, 0), (0, 0, 7), (-3, 0, 0), (0, 0, -7)]},
    ])

    b.normalize_pivot_and_scale(target_height=1.85, center_xz=True)
    return b


MODEL_BUILDERS = [
    ("cave-bat", build_cave_bat),
    ("crystal-beetle", build_crystal_beetle),
    ("miner-hero", build_miner_hero),
    ("dynamite-crate", build_dynamite_crate),
    ("crystal-cluster", build_crystal_cluster),
    ("mine-lantern-post", build_mine_lantern_post),
]


# ---------------------------------------------------------------------------
# Spec-Compliant glTF 2.0 Binary (.glb) Exporter (with Skinning & Animations!)
# ---------------------------------------------------------------------------

def export_builder_to_glb(builder: LowPolyBuilder, filepath: str) -> dict:
    """Exports a strict glTF 2.0 .glb including flat normals, PBR/emissive materials, skin, and animations."""
    used_mats = [m for m, items in builder.tris_by_mat.items() if items]
    mat_index_map = {m: idx for idx, m in enumerate(used_mats)}
    is_rigged = len(builder.bones) > 0

    gltf_materials = []
    uses_emissive_strength = False
    for m_name in used_mats:
        spec = MATERIALS[m_name]
        r, g, b_col = srgb_hex_to_linear(spec["hex"])
        mat_def: dict = {
            "name": m_name,
            "pbrMetallicRoughness": {
                "baseColorFactor": [r, g, b_col, 1.0],
                "metallicFactor": float(spec.get("metallic", 0.0)),
                "roughnessFactor": float(spec.get("roughness", 0.8)),
            },
            "doubleSided": False,
        }
        if "emissive_hex" in spec:
            er, eg, eb = srgb_hex_to_linear(spec["emissive_hex"])
            mat_def["emissiveFactor"] = [er, eg, eb]
            strength = float(spec.get("emissive_strength", 1.0))
            if strength > 1.0:
                uses_emissive_strength = True
                mat_def["extensions"] = {
                    "KHR_materials_emissive_strength": {"emissiveStrength": strength}
                }
        gltf_materials.append(mat_def)

    bin_blob = bytearray()
    buffer_views = []
    accessors = []
    primitives = []

    def pad4(buf: bytearray, pad_byte: bytes = b"\x00") -> None:
        rem = len(buf) % 4
        if rem:
            buf.extend(pad_byte * (4 - rem))

    def append_bv_acc(
        raw_bytes: bytes,
        target: Optional[int],
        comp_type: int,
        count: int,
        acc_type: str,
        min_vals: Optional[List[float]] = None,
        max_vals: Optional[List[float]] = None,
    ) -> int:
        pad4(bin_blob)
        offset = len(bin_blob)
        bin_blob.extend(raw_bytes)
        bv: dict = {"buffer": 0, "byteOffset": offset, "byteLength": len(raw_bytes)}
        if target is not None:
            bv["target"] = target
        bv_idx = len(buffer_views)
        buffer_views.append(bv)

        acc: dict = {
            "bufferView": bv_idx,
            "byteOffset": 0,
            "componentType": comp_type,
            "count": count,
            "type": acc_type,
        }
        if min_vals is not None:
            acc["min"] = [float(struct.unpack("<f", struct.pack("<f", x))[0]) for x in min_vals]
        if max_vals is not None:
            acc["max"] = [float(struct.unpack("<f", struct.pack("<f", x))[0]) for x in max_vals]
        acc_idx = len(accessors)
        accessors.append(acc)
        return acc_idx

    for m_name in used_mats:
        items = builder.tris_by_mat[m_name]
        n_verts = len(items) * 3
        pos_bytes = bytearray()
        norm_bytes = bytearray()
        jnt_bytes = bytearray()
        wgt_bytes = bytearray()
        idx_bytes = bytearray()

        min_v = [float("inf"), float("inf"), float("inf")]
        max_v = [float("-inf"), float("-inf"), float("-inf")]

        for t_idx, ((p0, p1, p2), (jw0, jw1, jw2)) in enumerate(items):
            n = v_norm(v_cross(v_sub(p1, p0), v_sub(p2, p0)))
            for p, (j4, w4) in ((p0, jw0), (p1, jw1), (p2, jw2)):
                pos_bytes.extend(struct.pack("<fff", p[0], p[1], p[2]))
                norm_bytes.extend(struct.pack("<fff", n[0], n[1], n[2]))
                if is_rigged:
                    jnt_bytes.extend(struct.pack("<BBBB", j4[0], j4[1], j4[2], j4[3]))
                    wgt_bytes.extend(struct.pack("<ffff", w4[0], w4[1], w4[2], w4[3]))
                for axis in range(3):
                    if p[axis] < min_v[axis]:
                        min_v[axis] = p[axis]
                    if p[axis] > max_v[axis]:
                        max_v[axis] = p[axis]
            base_v = t_idx * 3
            idx_bytes.extend(struct.pack("<HHH", base_v, base_v + 1, base_v + 2))

        pos_acc = append_bv_acc(pos_bytes, 34962, 5126, n_verts, "VEC3", min_v, max_v)
        norm_acc = append_bv_acc(norm_bytes, 34962, 5126, n_verts, "VEC3")
        attrs: dict = {"POSITION": pos_acc, "NORMAL": norm_acc}
        if is_rigged:
            jnt_acc = append_bv_acc(jnt_bytes, 34962, 5121, n_verts, "VEC4")
            wgt_acc = append_bv_acc(wgt_bytes, 34962, 5126, n_verts, "VEC4")
            attrs["JOINTS_0"] = jnt_acc
            attrs["WEIGHTS_0"] = wgt_acc

        idx_acc = append_bv_acc(idx_bytes, 34963, 5123, n_verts, "SCALAR")
        primitives.append({
            "attributes": attrs,
            "indices": idx_acc,
            "material": mat_index_map[m_name],
            "mode": 4,
        })

    # Build Nodes, Skin, and Animations
    nodes: List[dict] = []
    skins: List[dict] = []
    gltf_animations: List[dict] = []

    if not is_rigged:
        nodes.append({"name": builder.name, "mesh": 0})
    else:
        # Node 0: Root container at (0,0,0), Node 1: Skinned Mesh, Node 2..2+B-1: Joints
        nodes.append({"name": builder.name, "children": [1, 2]})
        nodes.append({"name": f"{builder.name}_Mesh", "mesh": 0, "skin": 0})

        joint_node_start = 2
        bone_local_trans: List[Vec3] = []
        children_map: Dict[int, List[int]] = {i: [] for i in range(len(builder.bones))}
        for b_idx, bone in enumerate(builder.bones):
            if bone["parent_idx"] is not None:
                p_pos = builder.bones[bone["parent_idx"]]["pos"]
                lt = v_sub(bone["pos"], p_pos)
                children_map[bone["parent_idx"]].append(b_idx)
            else:
                lt = bone["pos"]
            bone_local_trans.append(lt)

        ibm_bytes = bytearray()
        joint_node_indices: List[int] = []
        for b_idx, bone in enumerate(builder.bones):
            n_idx = joint_node_start + b_idx
            joint_node_indices.append(n_idx)
            lt = bone_local_trans[b_idx]
            j_node: dict = {
                "name": bone["name"],
                "translation": [round(lt[0], 6), round(lt[1], 6), round(lt[2], 6)],
                "rotation": [0.0, 0.0, 0.0, 1.0],
            }
            if children_map[b_idx]:
                j_node["children"] = [joint_node_start + c for c in children_map[b_idx]]
            nodes.append(j_node)

            # Column-major 4x4 Inverse Bind Matrix for identity-rotation bone at world `bone['pos']`
            bx, by, bz = bone["pos"]
            ibm_cols = (
                1.0, 0.0, 0.0, 0.0,
                0.0, 1.0, 0.0, 0.0,
                0.0, 0.0, 1.0, 0.0,
                -bx, -by, -bz, 1.0,
            )
            ibm_bytes.extend(struct.pack("<16f", *ibm_cols))

        ibm_acc = append_bv_acc(ibm_bytes, None, 5126, len(builder.bones), "MAT4")
        skins.append({
            "name": f"{builder.name}_Rig",
            "skeleton": joint_node_start,
            "joints": joint_node_indices,
            "inverseBindMatrices": ibm_acc,
        })

        # Serialize Keyframe Animations
        for anim in builder.animations:
            samplers = []
            channels = []
            for tr in anim["tracks"]:
                b_idx = builder.bone_index[tr["bone"]]
                target_node = joint_node_start + b_idx
                times = tr["times"]
                t_bytes = struct.pack(f"<{len(times)}f", *times)
                in_acc = append_bv_acc(t_bytes, None, 5126, len(times), "SCALAR", [min(times)], [max(times)])

                if "rot_euler" in tr:
                    q_bytes = bytearray()
                    for rx, ry, rz in tr["rot_euler"]:
                        qx, qy, qz, qw = quat_from_euler_xyz(rx, ry, rz)
                        q_bytes.extend(struct.pack("<ffff", qx, qy, qz, qw))
                    out_acc = append_bv_acc(q_bytes, None, 5126, len(times), "VEC4")
                    samp_idx = len(samplers)
                    samplers.append({"input": in_acc, "interpolation": "LINEAR", "output": out_acc})
                    channels.append({"sampler": samp_idx, "target": {"node": target_node, "path": "rotation"}})

                if "trans_delta" in tr:
                    base_lt = bone_local_trans[b_idx]
                    tr_bytes = bytearray()
                    for dx, dy, dz in tr["trans_delta"]:
                        tr_bytes.extend(struct.pack("<fff", base_lt[0] + dx, base_lt[1] + dy, base_lt[2] + dz))
                    out_acc = append_bv_acc(tr_bytes, None, 5126, len(times), "VEC3")
                    samp_idx = len(samplers)
                    samplers.append({"input": in_acc, "interpolation": "LINEAR", "output": out_acc})
                    channels.append({"sampler": samp_idx, "target": {"node": target_node, "path": "translation"}})

            if channels:
                gltf_animations.append({
                    "name": anim["name"],
                    "samplers": samplers,
                    "channels": channels,
                })

    pad4(bin_blob, b"\x00")

    gltf_json: dict = {
        "asset": {
            "version": "2.0",
            "generator": "Crystal Survivor Low-Poly Generator (Rigged bpy + glTF 2.0)",
        },
        "scene": 0,
        "scenes": [{"name": "Scene", "nodes": [0]}],
        "nodes": nodes,
        "meshes": [{"name": builder.name, "primitives": primitives}],
        "materials": gltf_materials,
        "accessors": accessors,
        "bufferViews": buffer_views,
        "buffers": [{"byteLength": len(bin_blob)}],
    }
    if skins:
        gltf_json["skins"] = skins
    if gltf_animations:
        gltf_json["animations"] = gltf_animations
    if uses_emissive_strength:
        gltf_json["extensionsUsed"] = ["KHR_materials_emissive_strength"]

    json_bytes = bytearray(json.dumps(gltf_json, separators=(",", ":")).encode("utf-8"))
    pad4(json_bytes, b" ")

    total_length = 12 + 8 + len(json_bytes) + 8 + len(bin_blob)
    os.makedirs(os.path.dirname(os.path.abspath(filepath)), exist_ok=True)
    with open(filepath, "wb") as f:
        f.write(struct.pack("<III", 0x46546C67, 2, total_length))
        f.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        f.write(json_bytes)
        f.write(struct.pack("<II", len(bin_blob), 0x004E4942))
        f.write(bin_blob)

    return builder.stats()


# ---------------------------------------------------------------------------
# Blender (bpy) Native Scene, Armature Rig, Animation & GLB Exporter
# ---------------------------------------------------------------------------

def build_and_export_in_blender(out_dir: str) -> List[dict]:
    import bpy  # type: ignore

    os.makedirs(out_dir, exist_ok=True)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)

    bl_mats = {}
    for m_name, spec in MATERIALS.items():
        mat = bpy.data.materials.new(name=m_name)
        mat.use_nodes = True
        bsdf = mat.node_tree.nodes.get("Principled BSDF")
        if bsdf is not None:
            r, g, b_col = srgb_hex_to_linear(spec["hex"])
            bsdf.inputs["Base Color"].default_value = (r, g, b_col, 1.0)
            bsdf.inputs["Metallic"].default_value = float(spec.get("metallic", 0.0))
            bsdf.inputs["Roughness"].default_value = float(spec.get("roughness", 0.8))
            if "emissive_hex" in spec:
                er, eg, eb = srgb_hex_to_linear(spec["emissive_hex"])
                em_input = bsdf.inputs.get("Emission Color") or bsdf.inputs.get("Emission")
                if em_input is not None:
                    em_input.default_value = (er, eg, eb, 1.0)
                em_str = bsdf.inputs.get("Emission Strength")
                if em_str is not None:
                    em_str.default_value = float(spec.get("emissive_strength", 1.0))
        bl_mats[m_name] = mat

    root_objs = []
    summaries = []
    fps = 30.0
    bpy.context.scene.render.fps = int(fps)

    for model_name, build_fn in MODEL_BUILDERS:
        builder = build_fn()
        used_mats = [m for m, items in builder.tris_by_mat.items() if items]

        # glTF (X, Y-up, +Z-forward) -> Blender (X, -Z-forward(-Y), Z-up)
        bl_verts: List[Vec3] = []
        bl_faces: List[Tri] = []
        bl_jws: List[JointWeight] = []
        face_mat_indices: List[int] = []

        for slot_idx, m_name in enumerate(used_mats):
            for (p0, p1, p2), (jw0, jw1, jw2) in builder.tris_by_mat[m_name]:
                base_idx = len(bl_verts)
                bl_verts.extend([
                    (p0[0], -p0[2], p0[1]),
                    (p1[0], -p1[2], p1[1]),
                    (p2[0], -p2[2], p2[1]),
                ])
                bl_jws.extend([jw0, jw1, jw2])
                bl_faces.append((base_idx, base_idx + 1, base_idx + 2))
                face_mat_indices.append(slot_idx)

        mesh = bpy.data.meshes.new(f"{model_name}_Mesh")
        mesh.from_pydata(bl_verts, [], bl_faces)
        for m_name in used_mats:
            mesh.materials.append(bl_mats[m_name])
        for poly, m_idx in zip(mesh.polygons, face_mat_indices):
            poly.material_index = m_idx
            poly.use_smooth = False
        mesh.update()

        mesh_obj = bpy.data.objects.new(model_name if not builder.bones else f"{model_name}_Mesh", mesh)
        bpy.context.collection.objects.link(mesh_obj)

        export_targets = [mesh_obj]
        top_obj = mesh_obj

        if builder.bones:
            arm_data = bpy.data.armatures.new(f"{model_name}_Rig")
            arm_obj = bpy.data.objects.new(model_name, arm_data)
            bpy.context.collection.objects.link(arm_obj)
            bpy.context.view_layer.objects.active = arm_obj
            bpy.ops.object.mode_set(mode="EDIT")

            edit_bones = {}
            for bone in builder.bones:
                eb = arm_data.edit_bones.new(bone["name"])
                bx, by, bz = bone["pos"]
                eb.head = (bx, -bz, by)
                eb.tail = (bx, -bz, by + 0.10)
                eb.roll = 0.0
                if bone["parent"] is not None:
                    eb.parent = edit_bones[bone["parent"]]
                    eb.use_connect = False
                edit_bones[bone["name"]] = eb

            bpy.ops.object.mode_set(mode="OBJECT")

            mesh_obj.parent = arm_obj
            arm_mod = mesh_obj.modifiers.new(name="Armature", type="ARMATURE")
            arm_mod.object = arm_obj

            vgroups = [mesh_obj.vertex_groups.new(name=b["name"]) for b in builder.bones]
            for v_idx, (j4, w4) in enumerate(bl_jws):
                for j_i, w_val in zip(j4, w4):
                    if w_val > 1e-5:
                        vgroups[j_i].add([v_idx], float(w_val), "REPLACE")

            # Build Keyframe Actions & NLA Tracks for Blender -> glTF multi-clip export
            if builder.animations:
                arm_obj.animation_data_create()
                for anim in builder.animations:
                    action = bpy.data.actions.new(name=anim["name"])
                    arm_obj.animation_data.action = action
                    for pb in arm_obj.pose.bones:
                        pb.rotation_mode = "QUATERNION"
                        pb.location = (0.0, 0.0, 0.0)
                        pb.rotation_quaternion = (1.0, 0.0, 0.0, 0.0)

                    for tr in anim["tracks"]:
                        pb = arm_obj.pose.bones[tr["bone"]]
                        for k_idx, t_sec in enumerate(tr["times"]):
                            frame = round(t_sec * fps, 3)
                            if "rot_euler" in tr:
                                rx, ry, rz = tr["rot_euler"][k_idx]
                                # Map glTF (X, Y, Z) -> Blender bone local (+X, +Z_gltf->-Y_bl, +Y_gltf->+Z_bl)
                                qx, qy, qz, qw = quat_from_euler_xyz(rx, -rz, ry)
                                pb.rotation_quaternion = (qw, qx, qy, qz)
                                pb.keyframe_insert(data_path="rotation_quaternion", frame=frame)
                            if "trans_delta" in tr:
                                dx, dy, dz = tr["trans_delta"][k_idx]
                                pb.location = (dx, -dz, dy)
                                pb.keyframe_insert(data_path="location", frame=frame)

                    track = arm_obj.animation_data.nla_tracks.new()
                    track.name = anim["name"]
                    track.strips.new(anim["name"], 0, action)
                arm_obj.animation_data.action = None

            export_targets = [arm_obj, mesh_obj]
            top_obj = arm_obj

        bpy.ops.object.select_all(action="DESELECT")
        for ob in export_targets:
            ob.select_set(True)
        bpy.context.view_layer.objects.active = top_obj

        glb_path = os.path.join(out_dir, f"{model_name}.glb")
        bpy.ops.export_scene.gltf(
            filepath=glb_path,
            export_format="GLB",
            use_selection=True,
            export_yup=True,
            export_apply=False,
            export_skins=True,
            export_animations=True,
        )
        root_objs.append(top_obj)
        summaries.append(builder.stats())

    spacing = 1.6
    start_x = -spacing * (len(root_objs) - 1) * 0.5
    for idx, obj in enumerate(root_objs):
        obj.location = (start_x + idx * spacing, 0.0, 0.0)

    return summaries


def main() -> None:
    out_dir = os.path.dirname(os.path.abspath(__file__)) if "__file__" in globals() else os.getcwd()
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1:]
    else:
        argv = argv[1:]
    for i, arg in enumerate(argv):
        if arg == "--out-dir" and i + 1 < len(argv):
            out_dir = argv[i + 1]

    os.makedirs(out_dir, exist_ok=True)

    try:
        import bpy as _bpy  # type: ignore
        has_bpy = hasattr(_bpy, "ops")
    except ImportError:
        has_bpy = False

    if has_bpy:
        summaries = build_and_export_in_blender(out_dir)
    else:
        summaries = []
        for model_name, build_fn in MODEL_BUILDERS:
            builder = build_fn()
            glb_path = os.path.join(out_dir, f"{model_name}.glb")
            summaries.append(export_builder_to_glb(builder, glb_path))

    for s in summaries:
        w, h, d = s["size"]
        anims = ",".join(s["animations"]) if s["animations"] else "static"
        print(f"[OK] {s['name']}.glb | tris={s['triangles']} | bones={s['bones']} ({anims}) | size=({w:.2f}x{h:.2f}x{d:.2f}m)")


if __name__ == "__main__":
    main()
