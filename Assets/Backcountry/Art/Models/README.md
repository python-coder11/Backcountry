# Backcountry Authored & CC0 3D Assets, Textures, and DEM Data

All v0.3 assets in `Assets/Backcountry/Art/` are either **100% original project-owned assets** (generated deterministically via local Python and Blender 5.3.1 scripts) or **public-domain / CC0 open datasets** fetched reproducibly by `Tools/fetch_cc0_assets.py`. Zero paid, restricted, or attribution-encumbered commercial assets are included.

## Asset Inventory & Provenance

| Asset Group | Location | Source / Generator | License |
| --- | --- | --- | --- |
| Photographic 2K PBR snow, granite cliff, pine bark & technical fabric maps (`snow_02`, `snow_03`, `cliff_side`, `rock_face_03`, `pine_bark`, `fabric_pattern_05`) | `Assets/Backcountry/Art/Textures/CC0/` | [Poly Haven](https://polyhaven.com) via `Tools/fetch_cc0_assets.py` | **CC0 1.0 Public Domain** |
| Real-world 16-bit Grand Teton Range elevation data (`GrandTetonDEM_512.bytes`, 2,236 m relief) | `Assets/Backcountry/Art/Terrain/` | USGS 3DEP / Mapzen Terrarium tiles (`s3.amazonaws.com/elevation-tiles-prod`) via `Tools/fetch_cc0_assets.py` | **Public Domain (USGS) / Open Data** |
| Watertight 360° alpine boulders, fractured granite crags & stratified cliff outcrops (`AlpineBoulderA`, `AlpineBoulderB`, `AlpineBoulderC`, `AlpineCrag`, `AlpineOutcrop` × LOD0/LOD1 — all verified `0` boundary / `0` non-manifold edges) | `Assets/Backcountry/Art/Models/Alpine*.fbx` | Poly Haven CC0 glTF scans (`namaqualand_boulder_04`, `boulder_01`) + Blender 5.3.1 voxel-remeshed stratified granite formations via `Tools/build_winter_environment.py` | **CC0 1.0 Public Domain** & Project-owned |
| Winter conifers (`SpruceTall`, `SpruceBroad`, `PineWindblown`, `FirSapling` × LOD0/LOD1/LOD2 + `SpruceTall_CandA_LOD0` comparison mesh: all 3 LODs built from one shared deterministic branch/snow skeleton so height, crown base, silhouettes, and closed 3D snow volumes remain consistent across distances — `SpruceTall` `19,624 / 4,048 / 1,022` tris) & winter understory (`AlpineShrub`, `FallenLog`) | `Assets/Backcountry/Art/Models/*.fbx` | `Tools/build_winter_environment.py` (Blender 5.3.1) | Project-owned (original) |
| Skier, skis and poles | `Assets/Backcountry/Art/Models/Skier/*.fbx` | `Tools/build_skinned_skier.py` (Blender 5.3.1) | Project-owned (original) |
| Ripstop fabric detail and mountain print | `Assets/Backcountry/Art/Textures/ShellDetail.png` and `SkiTopsheetAlbedo.png` | `Tools/build_skinned_skier.py` | Project-owned (original) |
| Groomer corduroy, ice, snow micro/macro/sparkle normals, weathered wood sign textures & 2K botanical spruce bough RGBA cutout + packed snow coverage (R), tangent-space snow slope (GB) and needle occlusion (A) map (`ConiferBranchSnowMask.png`) | `Assets/Backcountry/Art/Textures/*.png` | `Tools/generate_textures.py` (NumPy + Pillow) | Project-owned (original) |
| Weathered wooden alpine trail junction signpost (`AlpineSign.fbx`) | `Assets/Backcountry/Art/Models/AlpineSign.fbx` | `Tools/build_blender_assets.py` (Blender 5.3.1) | Project-owned (original) |
| Pacific-Northwest timber-and-stone snow-roofed alpine resort architecture kit (`AlpineLodge`, `AlpineChalet`, `BackcountryCabin`, `LiftTerminal`, `LiftTower`, `TrailMapKiosk`, `MaintenanceBarn` — deep `-1.8 m .. -2.4 m` foundation skirts, vertex-color `AlpineBuilding.shader` + `ConiferSnow` roofs) | `Assets/Backcountry/Art/Models/Architecture/*.fbx` | `Tools/build_alpine_architecture.py` (Blender 5.3.1) | Project-owned (original) |
| 8.2 × 8.2 km Juniper–Cascade Alpine Range binary terrain data (`WorldHeightmap.bytes`, `WorldMaskmap.bytes`, `WorldTrailmap.bytes`, `WorldMasterPlan.json`, `WorldTopoMap.png`) | `Assets/Backcountry/Art/Terrain/World*` | `Tools/build_alpine_world.py` (NumPy + Pillow + USGS Grand Teton DEM micro-geology) | Project-owned / Public Domain DEM |

## Rebuilding Assets

From the repository root:

```sh
python3 Tools/fetch_cc0_assets.py
python3 Tools/generate_textures.py
python3 Tools/build_alpine_world.py
~/.local/bin/blender --background --python Tools/build_winter_environment.py
~/.local/bin/blender --background --python Tools/build_alpine_architecture.py
~/.local/bin/blender --background --python Tools/build_skinned_skier.py
/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod Backcountry.Editor.VisualsSetup.Run -logFile Logs/setup.log
```
