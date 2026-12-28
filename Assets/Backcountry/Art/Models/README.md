# Backcountry Authored & CC0 3D Assets, Textures, and DEM Data

All v0.3 assets in `Assets/Backcountry/Art/` are either **100% original project-owned assets** (generated deterministically via local Python and Blender 5.3.1 scripts) or **public-domain / CC0 open datasets** fetched reproducibly by `Tools/fetch_cc0_assets.py`. Zero paid, restricted, or attribution-encumbered commercial assets are included.

## Asset Inventory & Provenance

| Asset Group | Location | Source / Generator | License |
| --- | --- | --- | --- |
| Photographic 2K PBR snow, granite cliff, pine bark & technical fabric maps (`snow_02`, `snow_03`, `cliff_side`, `rock_face_03`, `pine_bark`, `fabric_pattern_05`) | `Assets/Backcountry/Art/Textures/CC0/` | [Poly Haven](https://polyhaven.com) via `Tools/fetch_cc0_assets.py` | **CC0 1.0 Public Domain** |
| Real-world 16-bit Grand Teton Range elevation data (`GrandTetonDEM_512.bytes`, 2,236 m relief) | `Assets/Backcountry/Art/Terrain/` | USGS 3DEP / Mapzen Terrarium tiles (`s3.amazonaws.com/elevation-tiles-prod`) via `Tools/fetch_cc0_assets.py` | **Public Domain (USGS) / Open Data** |
| Decimated photogrammetry alpine boulders & cliff outcrops (`AlpineBoulderA`, `AlpineBoulderB`, `AlpineOutcrop` × LOD0/LOD1) | `Assets/Backcountry/Art/Models/Alpine*.fbx` | Poly Haven CC0 glTF scans (`boulder_01`, `rock_07`, `rock_face_01`) processed in Blender 5.3.1 via `Tools/build_winter_environment.py` | **CC0 1.0 Public Domain** |
| 3-layer snow-draped winter conifers (`SpruceTall`, `SpruceBroad`, `PineWindblown`, `FirSapling` × LOD0/LOD1/LOD2: Bark + Dark Evergreen Needles + Sculpted 3D Snow Blankets) & winter understory (`AlpineShrub`, `FallenLog`) | `Assets/Backcountry/Art/Models/*.fbx` | `Tools/build_winter_environment.py` (Blender 5.3.1) | Project-owned (original) |
| Continuous rigged skinned humanoid freeride skier (`Skier_Rigged.fbx`: split `Skier_Body` + `Skier_HeadCollar` sharing a 19-bone Armature for clipping-free first-person body/gloves), dual-material freeride skis (`Ski_Freeride.fbx` + `SkiTopsheetAlbedo.png`) & poles (`Pole_Freeride.fbx`) | `Assets/Backcountry/Art/Models/Skier/*.fbx` & `Assets/Backcountry/Art/Textures/SkiTopsheetAlbedo.png` | `Tools/build_skinned_skier.py` (Blender 5.3.1) | Project-owned (original) |
| Groomer corduroy, ice, snow micro/macro/sparkle normals, weathered wood sign textures & botanical spruce bough RGBA cutout | `Assets/Backcountry/Art/Textures/*.png` | `Tools/generate_textures.py` (NumPy + Pillow) | Project-owned (original) |
| Weathered wooden alpine trail junction signpost (`AlpineSign.fbx`) | `Assets/Backcountry/Art/Models/AlpineSign.fbx` | `Tools/build_blender_assets.py` (Blender 5.3.1) | Project-owned (original) |

## Rebuilding Assets

From the repository root:

```sh
python3 Tools/fetch_cc0_assets.py
python3 Tools/generate_textures.py
~/.local/bin/blender --background --python Tools/build_winter_environment.py
~/.local/bin/blender --background --python Tools/build_skinned_skier.py
/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod Backcountry.Editor.VisualsSetup.Run -logFile Logs/setup.log
```
