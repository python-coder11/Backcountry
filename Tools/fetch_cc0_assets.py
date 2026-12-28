#!/usr/bin/env python3
"""Fetch 100% CC0 Poly Haven 3D models/PBR textures and open AWS Terrarium DEM tiles
for Backcountry v0.3. Uses system curl (macOS TLS keychain) for reliable downloads.

Downloaded third-party raw sources are cached under Tools/Cache/ (gitignored) and processed
into Unity-ready assets under Assets/Backcountry/Art/ with full provenance in Models/README.md.
"""
import json
import math
import subprocess
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
CACHE = ROOT / "Tools/Cache"
TEX_OUT = ROOT / "Assets/Backcountry/Art/Textures/CC0"
DEM_OUT = ROOT / "Assets/Backcountry/Art/Terrain"
for d in (CACHE, TEX_OUT, DEM_OUT):
    d.mkdir(parents=True, exist_ok=True)


def curl_json(url: str) -> dict:
    raw = subprocess.check_output(["curl", "-fsSL", "-A", "BackcountryDev/0.3", url], timeout=30)
    return json.loads(raw.decode("utf-8"))


def curl_download(url: str, dest: Path):
    if dest.exists() and dest.stat().st_size > 100:
        return
    dest.parent.mkdir(parents=True, exist_ok=True)
    subprocess.check_call(["curl", "-fsSL", "-A", "BackcountryDev/0.3", "-o", str(dest), url], timeout=60)
    print(f"Downloaded {dest.relative_to(ROOT)} ({dest.stat().st_size // 1024} KB)")


def download_polyhaven_model(name: str, res: str = "1k"):
    """Download GLTF + binary + textures for a CC0 Poly Haven 3D model."""
    manifest = curl_json(f"https://api.polyhaven.com/files/{name}")
    gltf_block = manifest.get("gltf", {}).get(res, {}).get("gltf")
    if not gltf_block:
        # Fallback to 2k if 1k absent
        for alt in ("2k", "4k"):
            gltf_block = manifest.get("gltf", {}).get(alt, {}).get("gltf")
            if gltf_block:
                res = alt
                break
    if not gltf_block:
        print(f"WARN: No glTF found for {name}")
        return
    base = CACHE / "models" / name
    gltf_path = base / f"{name}_{res}.gltf"
    curl_download(gltf_block["url"], gltf_path)
    for rel, info in gltf_block.get("include", {}).items():
        curl_download(info["url"], base / rel)


def download_polyhaven_texture(name: str, res: str = "2k"):
    """Download Diffuse, OpenGL Normal, and Roughness PNG/JPG maps for a CC0 texture."""
    manifest = curl_json(f"https://api.polyhaven.com/files/{name}")
    for map_key, out_suffix in (("Diffuse", "Albedo"), ("nor_gl", "Normal"), ("Rough", "Roughness")):
        block = manifest.get(map_key, {})
        res_block = block.get(res) or block.get("1k") or block.get("2k")
        if not res_block:
            continue
        fmt_info = res_block.get("jpg") or res_block.get("png")
        if not fmt_info:
            continue
        ext = ".jpg" if "jpg" in res_block else ".png"
        dest = TEX_OUT / f"{name}_{out_suffix}{ext}"
        curl_download(fmt_info["url"], dest)


def fetch_grand_teton_dem():
    """Fetch real-world AWS Mapzen Terrarium elevation tiles centered on the Grand Teton Range
    (43.741 N, -110.802 W, zoom 12, 4x4 tiles = 1024x1024 covering ~28 km x 28 km of rugged alpine spires).
    Saves a 16-bit normalized heightfield (.bytes + preview PNG) for Unity's AlpineRange.
    """
    lat, lon, zoom = 43.741, -110.802, 12
    n = 2 ** zoom
    lat_rad = math.radians(lat)
    cx = int((lon + 180.0) / 360.0 * n)
    cy = int((1.0 - math.asinh(math.tan(lat_rad)) / math.pi) / 2.0 * n)

    grid = 4
    half = grid // 2
    stitched = np.zeros((grid * 256, grid * 256), dtype=np.float32)

    for dy in range(grid):
        for dx in range(grid):
            tx = cx - half + dx
            ty = cy - half + dy
            tile_path = CACHE / "dem" / f"teton_{zoom}_{tx}_{ty}.png"
            url = f"https://s3.amazonaws.com/elevation-tiles-prod/terrarium/{zoom}/{tx}/{ty}.png"
            curl_download(url, tile_path)
            arr = np.array(Image.open(tile_path).convert("RGB"), dtype=np.float32)
            # Mapzen Terrarium encoding: meters = (R * 256 + G + B / 256) - 32768
            elev = (arr[:, :, 0] * 256.0 + arr[:, :, 1] + arr[:, :, 2] / 256.0) - 32768.0
            stitched[dy * 256:(dy + 1) * 256, dx * 256:(dx + 1) * 256] = elev

    e_min = float(stitched.min())
    e_max = float(stitched.max())
    print(f"Grand Teton DEM stitched {stitched.shape}: elev {e_min:.1f} m .. {e_max:.1f} m (relief {e_max - e_min:.1f} m)")

    # Downsample cleanly to 512x512 uint16 binary asset via exact 2x2 block average
    arr_f = stitched.reshape(512, 2, 512, 2).mean(axis=(1, 3))
    norm = np.clip((arr_f - e_min) / max(1.0, e_max - e_min), 0.0, 1.0)
    arr512 = np.round(norm * 65535.0).astype(np.uint16)

    # Save little-endian raw 16-bit heights as Unity TextAsset (.bytes) + metadata JSON + visual preview
    (DEM_OUT / "GrandTetonDEM_512.bytes").write_bytes(arr512.astype("<u2").tobytes())
    (DEM_OUT / "GrandTetonDEM_meta.json").write_text(json.dumps({
        "source": "AWS Mapzen Terrarium Open Elevation Tiles (Grand Teton Range, WY)",
        "license": "Open public elevation data (USGS 3DEP / SRTM via Mapzen Terrarium)",
        "size": 512,
        "minElevationMeters": round(e_min, 2),
        "maxElevationMeters": round(e_max, 2),
        "reliefMeters": round(e_max - e_min, 2),
        "spanMeters": 28000.0
    }, indent=2))

    # Shaded relief preview for visual QA
    h = arr512.astype(np.float32) / 65535.0 * (e_max - e_min) / 55.0
    gx = np.gradient(h, axis=1)
    gy = np.gradient(h, axis=0)
    nx, ny, nz = -gx, -gy, np.ones_like(h)
    inv = 1.0 / np.sqrt(nx * nx + ny * ny + nz * nz)
    lx, ly, lz = 0.55, -0.55, 0.62
    shade = np.clip((nx * lx + ny * ly + nz * lz) * inv, 0.05, 1.0)
    Image.fromarray((shade * 255.0).astype(np.uint8), mode="L").save(ROOT / "Captures/dem_teton_preview.png")
    print("Saved GrandTetonDEM_512.bytes and Captures/dem_teton_preview.png")


def main():
    models = [
        ("fir_tree_01", "1k"),
        ("pine_tree_01", "1k"),
        ("fir_sapling", "1k"),
        ("fir_sapling_medium", "1k"),
        ("rock_face_01", "1k"),
        ("rock_face_02", "1k"),
        ("boulder_01", "1k"),
        ("rock_07", "1k"),
    ]
    for name, res in models:
        download_polyhaven_model(name, res)

    textures = [
        ("snow_02", "2k"),
        ("snow_03", "2k"),
        ("cliff_side", "2k"),
        ("rock_face_03", "2k"),
        ("pine_bark", "1k"),
        ("fabric_pattern_05", "1k"),
    ]
    for name, res in textures:
        download_polyhaven_texture(name, res)

    fetch_grand_teton_dem()
    print("All CC0 assets & Grand Teton DEM downloaded successfully.")


if __name__ == "__main__":
    main()
