# Backcountry Authored 3D Assets & Textures

All v0.3 3D models and PBR textures in `Assets/Backcountry/Art/Models/` and `Assets/Backcountry/Art/Textures/` are **100% original project-owned assets** deterministically generated via local Python and Blender 5.3.1 pipelines. No third-party paid, restricted, or unlicensed external assets are included.

## Asset Inventory & Provenance

| Asset Group | Location | Generator Script | License |
| --- | --- | --- | --- |
| Snow micro/macro/corduroy/ice/sparkle normals, alpine granite albedo+normal, conifer bark, weathered wood, botanical spruce bough RGBA+normal+snow mask | `Assets/Backcountry/Art/Textures/*.png` | `Tools/generate_textures.py` (NumPy + Pillow) | Project-owned (original) |
| Multi-LOD winter conifers (`SpruceTall`, `SpruceBroad`, `PineWindblown`, `FirSapling` × LOD0/LOD1/LOD2 with custom conical volume normals & vertex-color AO/wind/snow weights) | `Assets/Backcountry/Art/Models/*_LOD*.fbx` | `Tools/build_blender_assets.py` (Blender 5.3.1) | Project-owned (original) |
| Fractured alpine granite boulders & outcrops (`AlpineBoulderA`, `AlpineBoulderB`, `AlpineOutcrop` × LOD0/LOD1) and trail signpost (`AlpineSign`) | `Assets/Backcountry/Art/Models/Alpine*.fbx` | `Tools/build_blender_assets.py` (Blender 5.3.1) | Project-owned (original) |
| Articulated alpine skier parts & modular ski equipment (`Skier_Pelvis`, `Torso`, `Head`, `Thigh`, `Shin`, `UpperArm`, `Forearm`, `Glove`, `Boot`, `Ski_AllMountain`, `Pole_Alpine`) | `Assets/Backcountry/Art/Models/Skier/*.fbx` | `Tools/build_skier_assets.py` (Blender 5.3.1) | Project-owned (original) |

## Rebuilding Assets

From the repository root:

```sh
python3 Tools/generate_textures.py
~/.local/bin/blender --background --python Tools/build_blender_assets.py
~/.local/bin/blender --background --python Tools/build_skier_assets.py
/Applications/Unity/Hub/Editor/6000.7.1f1/Unity.app/Contents/MacOS/Unity \
  -batchmode -nographics -quit -projectPath "$PWD" \
  -executeMethod Backcountry.Editor.VisualsSetup.Run -logFile Logs/setup.log
```
