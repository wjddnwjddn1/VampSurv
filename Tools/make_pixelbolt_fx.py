"""
Deterministically compiles Pixelbolt 0.13.0 (C:/minidefence/ThirdParty/Pixelbolt)
pixelforge-fx recipes into Assets/Resources/Effects/*.png sprite sheets for Crystal Survivor.
Uses only Python standard library + Node.js Pixelbolt CLI.
"""
import copy
import json
import math
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
PIXELBOLT_DIR = Path(r"C:\minidefence\ThirdParty\Pixelbolt")
PIXELBOLT_BIN = PIXELBOLT_DIR / "bin" / "pixelbolt.js"
EXAMPLES_DIR = PIXELBOLT_DIR / "examples"
OUT_DIR = ROOT / "Assets" / "Resources" / "Effects"


def compile_and_export(recipe: dict, base_effect_name: str, additive: bool, workdir: Path, trim_to: int = 0) -> Path:
    stem = recipe["name"]
    src_path = workdir / f"{stem}.fx.json"
    compiled_path = workdir / f"{stem}.json"
    render_dir = workdir / f"{stem}-out"

    src_path.write_text(json.dumps(recipe, indent=2), encoding="utf-8")
    p = subprocess.run(
        ["node", str(PIXELBOLT_BIN), "compile", str(src_path), "--out", str(compiled_path)],
        capture_output=True,
        text=True,
    )
    if p.returncode != 0:
        raise RuntimeError(f"Compile failed for {stem}:\n{p.stdout}\n{p.stderr}")

    if trim_to > 0:
        compiled = json.loads(compiled_path.read_text(encoding="utf-8"))
        frames_list = compiled["frames"]
        f_count = len(frames_list)
        if f_count > trim_to:
            keep_indices = [round(i * (f_count - 1) / (trim_to - 1)) for i in range(trim_to)]
            kept_frames = [frames_list[idx] for idx in keep_indices]
            compiled["frames"] = kept_frames
            if "animations" in compiled:
                for anim in compiled["animations"].values():
                    anim["frames"] = [fr["name"] for fr in kept_frames]
            compiled_path.write_text(json.dumps(compiled, indent=2), encoding="utf-8")

    res = subprocess.run(
        ["node", str(PIXELBOLT_BIN), "render", str(compiled_path), "--out", str(render_dir)],
        check=True,
        capture_output=True,
        text=True,
    )

    atlas = json.loads((render_dir / f"{stem}.atlas.json").read_text(encoding="utf-8"))
    first_frame = next(iter(atlas["frames"].values()))
    fw = first_frame["sourceSize"]["w"]
    fh = first_frame["sourceSize"]["h"]
    sw = atlas["meta"]["size"]["w"]
    sh = atlas["meta"]["size"]["h"]
    cols = sw // fw
    rows = sh // fh
    total_frames = len(atlas["frames"])
    is_loop = any(anim.get("loop", False) for anim in json.loads(compiled_path.read_text(encoding="utf-8")).get("animations", {}).values())
    if is_loop and cols * rows != total_frames:
        raise RuntimeError(f"Looping {stem}: sheet grid {cols}x{rows} ({cols*rows}) != {total_frames} frames")

    suffix = "_add" if additive else ""
    out_filename = f"{base_effect_name}{suffix}_{cols}x{rows}.png"
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    dest = OUT_DIR / out_filename
    shutil.copy2(render_dir / f"{stem}.png", dest)
    print(f"Wrote {dest.name:30s} ({sw}x{sh}, {total_frames} frames = {cols}x{rows} @ {fw}x{fh})")
    return dest


def make_ground_zone_recipe(
    name: str,
    palette: dict,
    runes: int,
    points: int,
    spin_deg: int,
    seed: int,
    inward: bool = True,
) -> dict:
    return {
        "format": "pixelforge-fx",
        "version": 1,
        "name": name,
        "width": 96,
        "height": 96,
        "anchor": [48, 48],
        "palette": palette,
        "symbols": {
            "spark": [".W.", "WpW", ".W."],
            "mote": ["W"],
            "fleck": ["p"],
        },
        "effects": {
            name: {
                "frames": 16,
                "duration": 65,
                "loop": True,
                "seed": seed,
                "looks": {
                    "core": {"colors": ["d", "v", "m"], "thresholds": [0.18, 0.48, 0.78], "dither": 0.35},
                    "rune": {"colors": ["v", "m", "p", "W"], "thresholds": [0.12, 0.38, 0.65, 0.88], "dither": 0.45},
                    "rim": {"colors": ["m", "p", "W"], "thresholds": [0.22, 0.55, 0.84], "outline": "o"},
                },
                "cleanup": {"corners": True},
                "layers": [
                    {
                        "kind": "burst",
                        "look": "core",
                        "at": [48, 48],
                        "radius": 26,
                        "squash": [1, 1],
                        "noise": 0.55,
                        "scale": 5,
                        "boil": 8,
                    },
                    {
                        "kind": "glyph",
                        "look": "rune",
                        "at": [48, 48],
                        "frames": [0, 16],
                        "radius": 41,
                        "inner": 0.62,
                        "squash": [1, 1],
                        "runes": runes,
                        "double": True,
                        "points": points,
                        "step": 2 if points >= 5 else 1,
                        "spin": [0, spin_deg],
                        "glow": 1,
                        "power": 1.15,
                        "fill": 0.08,
                        "ease": "linear",
                    },
                    {
                        "kind": "aura",
                        "look": "rim",
                        "at": [48, 48],
                        "around": [18, 20],
                        "width": 4,
                        "rise": 1,
                        "noise": 0.65,
                        "scale": 4,
                        "boil": 10,
                    },
                ],
                "emitters": [
                    {
                        "at": [48, 48],
                        "ring": {"radius": [28, 40], "outward": not inward},
                        "angle": [0, 360],
                        "rate": 3.4,
                        "speed": [0.8, 1.4],
                        "life": [8, 13],
                        "attract": {"at": [48, 48], "strength": 0.22 if inward else -0.08, "swirl": 0.28},
                        "drag": 0.04,
                        "trail": {"color": "m", "length": 2},
                        "shapes": ["mote", "fleck"],
                    },
                    {
                        "at": [48, 48],
                        "area": [30, 30],
                        "rate": 0.85,
                        "life": [3, 5],
                        "speed": 0,
                        "shapes": ["spark"],
                    },
                ],
            }
        },
    }


def make_impact_burst_recipe(name: str, palette: dict, points: int, seed: int) -> dict:
    return {
        "format": "pixelforge-fx",
        "version": 1,
        "name": name,
        "width": 72,
        "height": 72,
        "palette": palette,
        "symbols": {
            "spark-big": [".W.", "WpW", ".W."],
            "spark": ["W"],
            "fleck": ["p"],
        },
        "effects": {
            name: {
                "frames": 12,
                "duration": {"from": 40, "to": 75, "ease": "in"},
                "seed": seed,
                "looks": {
                    "blast": {"colors": ["d", "v", "m", "p", "W"], "thresholds": [0.15, 0.32, 0.52, 0.72, 0.88]},
                    "shock": {"colors": ["m", "p", "W"], "thresholds": [0.25, 0.55, 0.82]},
                },
                "cleanup": {"corners": True, "strays": True},
                "layers": [
                    {
                        "kind": "ring",
                        "look": "shock",
                        "at": [36, 40],
                        "frames": [0, 9],
                        "radius": [6, 31],
                        "width": [6, 3, 1],
                        "squash": [1, 0.55],
                        "noise": 0.7,
                        "scale": 4,
                        "power": [1.35, 0.85, 0.2],
                    },
                    {
                        "kind": "star",
                        "look": "blast",
                        "at": [36, 38],
                        "frames": [0, 5],
                        "radius": [24, 9],
                        "points": points,
                        "width": [4, 2],
                        "ratio": 0.45,
                        "power": [1.4, 0.6],
                    },
                    {
                        "kind": "burst",
                        "look": "blast",
                        "at": [36, 38],
                        "frames": [0, 7],
                        "radius": [8, 18, 12],
                        "noise": 0.65,
                        "scale": 4,
                        "power": [1.4, 0.9, 0.25],
                    },
                ],
                "emitters": [
                    {
                        "at": [36, 38],
                        "burst": 14,
                        "start": 0,
                        "angle": [190, 350],
                        "speed": [1.4, 3.0],
                        "gravity": [0, 0.22],
                        "life": [6, 10],
                        "floor": 54,
                        "bounce": 0.35,
                        "shapes": ["spark-big", "spark", "fleck"],
                    }
                ],
            }
        },
    }


def make_arrow_volley_strike_recipe() -> dict:
    return {
        "format": "pixelforge-fx",
        "version": 1,
        "name": "volley-strike",
        "width": 72,
        "height": 88,
        "palette": {
            "d": "#0f2e4c",
            "v": "#1d6396",
            "m": "#3db5e6",
            "p": "#8ef0ff",
            "W": "#f2feff",
        },
        "symbols": {
            "shard": ["W", "p", "m"],
            "spark": ["W"],
        },
        "effects": {
            "volley-strike": {
                "frames": 12,
                "edges": ["top"],
                "duration": 45,
                "seed": 11,
                "looks": {
                    "beam": {"colors": ["v", "m", "p", "W"], "thresholds": [0.15, 0.38, 0.64, 0.86]},
                },
                "layers": [
                    {
                        "kind": "beam",
                        "look": "beam",
                        "at": [26, 2],
                        "to": [36, 68],
                        "frames": [0, 5],
                        "width": [2, 6, 1],
                        "reveal": 0.4,
                        "fade": 0.6,
                        "power": [1.3, 0.9, 0.3],
                    },
                    {
                        "kind": "beam",
                        "look": "beam",
                        "at": [48, 0],
                        "to": [40, 70],
                        "frames": [2, 7],
                        "width": [2, 5, 1],
                        "reveal": 0.4,
                        "fade": 0.6,
                        "power": [1.3, 0.9, 0.3],
                    },
                    {
                        "kind": "ring",
                        "look": "beam",
                        "at": [37, 70],
                        "frames": [2, 10],
                        "radius": [4, 24],
                        "width": [4, 2],
                        "squash": [1, 0.42],
                        "noise": 0.6,
                        "power": [1.25, 0.3],
                    },
                    {
                        "kind": "star",
                        "look": "beam",
                        "at": [37, 68],
                        "frames": [2, 6],
                        "radius": [16, 6],
                        "points": 6,
                        "width": [3, 1],
                        "ratio": 0.45,
                        "power": [1.35, 0.5],
                    },
                ],
                "emitters": [
                    {
                        "at": [37, 68],
                        "burst": 10,
                        "start": 2,
                        "angle": [200, 340],
                        "speed": [1.5, 2.8],
                        "gravity": [0, 0.28],
                        "life": [5, 9],
                        "floor": 74,
                        "bounce": 0.35,
                        "shapes": ["shard", "spark"],
                    }
                ],
            }
        },
    }


def main() -> None:
    if OUT_DIR.exists():
        for old in OUT_DIR.glob("*.png"):
            old.unlink()

    with tempfile.TemporaryDirectory(prefix="crystal-pixelbolt-") as tmp:
        workdir = Path(tmp)

        # 1. Five Looping Ground Attack Zones (96x96 x 16 frames)
        compile_and_export(
            make_ground_zone_recipe(
                "zone-arcane",
                {"o": "#1e0b38", "d": "#3b176b", "v": "#7532c9", "m": "#b45cff", "p": "#e7a6ff", "W": "#fff0ff"},
                runes=10,
                points=5,
                spin_deg=72,
                seed=5,
                inward=True,
            ),
            "zone_arcane",
            True,
            workdir,
        )
        compile_and_export(
            make_ground_zone_recipe(
                "zone-frost",
                {"o": "#0b243b", "d": "#144973", "v": "#2487c7", "m": "#56c7ff", "p": "#a8eeff", "W": "#f2fdff"},
                runes=12,
                points=6,
                spin_deg=60,
                seed=8,
                inward=True,
            ),
            "zone_frost",
            True,
            workdir,
        )
        compile_and_export(
            make_ground_zone_recipe(
                "zone-venom",
                {"o": "#0f2b14", "d": "#1c5424", "v": "#32993c", "m": "#68db58", "p": "#b8ff85", "W": "#f4ffe6"},
                runes=8,
                points=4,
                spin_deg=45,
                seed=13,
                inward=False,
            ),
            "zone_venom",
            True,
            workdir,
        )
        compile_and_export(
            make_ground_zone_recipe(
                "zone-magma",
                {"o": "#330e0a", "d": "#6e1d14", "v": "#ba3c1a", "m": "#ff7b24", "p": "#ffd047", "W": "#fffbe0"},
                runes=8,
                points=8,
                spin_deg=45,
                seed=21,
                inward=False,
            ),
            "zone_magma",
            True,
            workdir,
        )
        compile_and_export(
            make_ground_zone_recipe(
                "zone-arrow",
                {"o": "#0d2638", "d": "#174b6e", "v": "#2b88ba", "m": "#59ccfa", "p": "#adffff", "W": "#f5ffff"},
                runes=12,
                points=4,
                spin_deg=90,
                seed=34,
                inward=True,
            ),
            "zone_arrow",
            True,
            workdir,
        )

        # 2. Arcane Meteor Impact (from upstream meteor.fx.json recolored to arcane violet-magenta, trimmed to 16 frames = 8x2)
        meteor_src = json.loads((EXAMPLES_DIR / "meteor.fx.json").read_text(encoding="utf-8"))
        meteor_arcane = copy.deepcopy(meteor_src)
        meteor_arcane["name"] = "meteor-arcane"
        meteor_arcane["palette"] = {
            "r": "#4c1d95",
            "o": "#9333ea",
            "y": "#e879f9",
            "W": "#fdf4ff",
            "s": "#3b1f5e",
            "g": "#6b3fa0",
            "l": "#b589e8",
            "k": "#24103d",
        }
        meteor_arcane["effects"] = {"meteor-arcane": meteor_arcane["effects"]["meteor"]}
        compile_and_export(meteor_arcane, "meteor_arcane", True, workdir, trim_to=16)

        # 3. Upstream Pixelbolt Combat Impacts
        fire_exp = json.loads((EXAMPLES_DIR / "fire-explosion.fx.json").read_text(encoding="utf-8"))
        compile_and_export(fire_exp, "explosion", False, workdir)

        lightning = json.loads((EXAMPLES_DIR / "lightning-strike.fx.json").read_text(encoding="utf-8"))
        compile_and_export(lightning, "lightning", True, workdir)

        heal_circle = json.loads((EXAMPLES_DIR / "healing-circle.fx.json").read_text(encoding="utf-8"))
        compile_and_export(heal_circle, "heal", True, workdir, trim_to=16)

        # 4. Elemental Tick & Burst Impacts
        compile_and_export(
            make_impact_burst_recipe(
                "rift-burst",
                {"d": "#3b146e", "v": "#762ec9", "m": "#b85cff", "p": "#eba8ff", "W": "#fff2ff"},
                points=8,
                seed=41,
            ),
            "rift",
            True,
            workdir,
        )
        compile_and_export(
            make_impact_burst_recipe(
                "frost-burst",
                {"d": "#124269", "v": "#247dba", "m": "#57c4ff", "p": "#aef0ff", "W": "#f5fdff"},
                points=6,
                seed=42,
            ),
            "frost",
            True,
            workdir,
        )
        compile_and_export(
            make_impact_burst_recipe(
                "venom-burst",
                {"d": "#194d21", "v": "#2f9439", "m": "#65db56", "p": "#bcff85", "W": "#f5ffe6"},
                points=5,
                seed=43,
            ),
            "venom_hit",
            True,
            workdir,
        )
        compile_and_export(make_arrow_volley_strike_recipe(), "volley", True, workdir)


if __name__ == "__main__":
    main()
