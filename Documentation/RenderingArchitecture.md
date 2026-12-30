# Backcountry Rendering Architecture & Artistic Direction (Q5 / v1.0)

This document records the rendering pipeline audit, artistic direction, shader and material architecture, post-processing calibration, scalable preset behavior, and measured Apple Silicon M5 Metal performance established during the Q5 lighting, snow, and atmospheric rendering reconstruction.

![Before and after Q5 rendering reconstruction across four 1080p first-person descent views](RenderingBeforeAfter.png)

## 1. Artistic Direction & Primary Reference Condition

Backcountry portrays an expansive, tranquil, high-alpine winter landscape surrounding an abandoned mountain resort gradually being reclaimed by winter weather and subalpine forest. The visual benchmark is naturalistic alpine photography and contemporary winter environments (*Steep*, *Shredders*, *Red Dead Redemption 2*) rather than stylized or generic Unity rendering.

Before introducing dynamic weather or multi-time-of-day cycling, Q5 locks one cohesive primary reference lighting condition: **Clear Cold Alpine Morning** (`AlpineAtmosphere.ClearColdMorning`).

- **Sun orientation**: `Quaternion.Euler(27°, -124°, 0°)` (`27°` elevation, `56°` NE bearing). Preserved verbatim so live cascaded shadows align exactly with the baked long-range mountain self-shadow channel in `WorldMaskmap.bytes`.
- **Direct sunlight**: Crisp 5500 K high-altitude morning sun (`_AlpineSunTint.rgb = (2.26, 2.10, 1.86)`), warm enough to give sunlit snow slopes and timber gentle vitality without turning granite cliffs brown or blowing out specular snow crests.
- **Indirect skylight & snowpack radiosity**: Three-zone hemisphere fill (`EvaluateAlpineAmbient` / `EvaluateAlpineAmbientRich` in `Atmosphere.hlsl`) combining deep cold alpine sky fill `(0.185, 0.335, 0.615)`, luminous horizon air `(0.265, 0.365, 0.505)`, and bright upward snow-reflected bounce `(0.355, 0.425, 0.535)` plus subtle anti-solar terrain bounce. Shadows stay cool, crisp, and fully readable rather than oversaturated cyan or crushed black.
- **Future weather & time-of-day architecture**: All outdoor shaders read six shared global vectors (`_AlpineSunTint`, `_AlpineSkyZenith`, `_AlpineSkyMid`, `_AlpineHorizonCool`, `_AlpineHorizonWarm`, `_AlpineWindParams`) published through `AlpineAtmosphere.ApplyProfile(in Profile)` with linear interpolation (`AlpineAtmosphere.Profile.Lerp`), allowing future sunrise/sunset, cloud inversion, snowfall, overcast flat-light, and nocturnal conditions to transition uniformly across terrain, sky, vegetation, rocks, architecture, and first-person gear.

## 2. Pipeline Evaluation (Why Unity 6 URP 17.7, Not HDRP)

Backcountry remains on **Unity 6000.7.1f1 / URP 17.7.0** on Apple Silicon Metal. An HDRP migration was evaluated and rejected for three documented engineering reasons:

1. **Fanless Apple Silicon M5 frame budget**: Backcountry targets locked `60 Hz` (`16.67 ms`, `VSync ÷2` on `120 Hz` displays) at `1920 × 1080` across an `8.2 × 8.2 km` open world with 1,000+ GPU-instanced conifers and `42 × 42 km` distant DEM peaks. URP forward+custom HLSL shaders execute in `6.6–8.5 ms` GPU on Adaptive/Performance and `6.8–11.9 ms` on High (`0` frames `> 25 ms`), leaving thermal headroom that HDRP's heavier G-buffer, volumetric fog grid, and compute lighting passes would erode.
2. **Unified custom alpine shading**: Every surface in Backcountry (snow, granite, conifer needles/snow/bark, architecture, equipment, ski tracks, spray, sky) shares one lightweight `Atmosphere.hlsl` library providing exact analytical height-fog integration, Cornette–Shanks Mie scattering, GGX specular, snow subsurface wrap, and micro-crystal glints with zero pipeline overhead.
3. **Full URP 17.7 post-processing coverage**: URP 17.7 natively supplies **AgX** tonemapping, `AfterOpaque` depth-based SSAO, **SMAA**, **TAA** with CAS, **FSR 1.0** upscaling, and `MotionBlurMode.CameraAndObjects` with per-object `MotionVectors` passes.

## 3. Baseline Audit Findings (Root Causes Fixed)

Auditing the pre-Q5 baseline (`895e288`) against live Metal captures identified eight primary sources of artificial/muddy appearance:

1. **Muddy CC0 snow source textures**: `snow_02_Albedo.jpg` / `snow_02_Normal.jpg` contained dark footprint potholes and `snow_03_Normal.jpg` read as coarse gravel/slush across groomed runs and open bowls.
2. **Fragmented lighting constants**: Terrain, conifers, rocks, distant pines, buildings, and skier equipment each carried divergent hardcoded sun colors and ambient fills (and `DISTANT_PINES` rendered unlit pale cyan wedges).
3. **Uniform gray-beige horizon haze & flat sky**: Old exponential fog washed distant valleys and peaks into muddy gray-brown instead of separating clear high-altitude Rayleigh air from shallow glacial valley mist.
4. **ACES highlight compression & crushed forest shadows**: Old ACES grading left sunlit snow dull (`P99 ~ 207–221 / 255`) while crushing spruce interiors (`1.4–4.0%` pixels `≤ 15 / 255`).
5. **Warm sandstone rock coloration & smooth cliffs**: CC0 cliff/rock albedos shifted warm tan-brown under morning sun, and single-scale rock normals mipmapped flat across 150 m – 3 km mountain walls.
6. **8 m trail-grid corduroy seams & Y-junction chevrons**: Nearest-neighbor sampling of the 8 m `WorldTrailmap.bytes` produced blocky snow patches (`env-07`, `world-03`) and sharp herringbone V-seams where runs converged.
7. **Conifer polka-dot snow holes & detached trunk bases**: High-frequency `6.2/m` noise punched speckled holes in bough snow while white trunk-base fade visually detached tree bases from the snow.
8. **First-person spray artifacts & ski-tip motion smear**: Close spray particles rendered opaque blue discs around the ski tips, and camera-only motion blur smeared moving skis and gloves at 60–90 km/h.

## 4. Reconstructed Systems

### Sky, Clouds & Analytical Atmospheric Perspective (`Atmosphere.hlsl`, `AlpineAtmosphere.cs`)
- **Sky dome (`EvaluateAlpineSky`)**: High-altitude clear-morning Rayleigh gradient (deep alpine sapphire zenith → cerulean mid-sky → steep `pow(1 - h, 4.2)` luminous glacial-azure / sunlit-ivory horizon belt), Cornette–Shanks wide/tight Mie solar corona, crisp solar disc, and windswept sunlit cirrus clouds with 1-step directional self-shadowing and silver-lining forward scatter.
- **Analytical exponential height-fog (`ApplyAlpineAtmosphere`)**: Closed-form vertical optical-depth integral separating high-altitude Rayleigh aerial perspective (`H = 3,100 m`) from shallow cold glacial valley mist (`yRef = -660 m` / `~2,460 m ASL`, `H = 260 m`), preserving crystal-clear sub-zero foreground air (`0–45 m` exact mathematical early-out; smooth onset `45–210 m`) while fading distant mountain layers into natural cool cerulean depth.
- **Volumetric depth cues**: Selective 3-tap Interleaved Gradient Noise (IGN) forest sunlight shafts in `SnowTerrain.shader` (gated to sunward sectors and `ShaderTier ≥ 1`) plus subtle crepuscular valley glow and sunlit airborne diamond-dust spindrift (`AlpineAtmosphere.cs`).

### Snow PBR Texture Reconstruction & Distinct Surfaces (`Tools/generate_textures.py`, `SnowTerrain.shader`)
- Replaced muddy CC0 snow maps with five cleanly synthesized tileable 1024 px RGBA normal+height PBR maps (`SnowMicroNormal.png`, `SnowMacroNormal.png`, `CorduroyNormal.png`, `IceNormal.png`, plus 512 px `SnowSparkleNoise.png`), imported uncompressed linear (`sRGBTexture = false`, `alphaSource = FromInput`).
- **Rotated anti-tiling dual-scale sampling**: Wind-aligned rotated macro sastrugi (`0.023` & `0.0085` world scale) and near micro-grain (`0.24` & `0.41`) eliminate visible repetition from 0.5 m under the skis to 8 km across the range.
- **Distinct physical-matching snow surfaces**:
  - *Fresh powder*: Luminous cool-white reflectance (`0.875, 0.900, 0.935`), soft roughness (`0.82`), warm backlit sastrugi subsurface rim scatter, and pinprick dual-octave micro-crystal sparkles.
  - *Groomed & partially reclaimed corduroy*: Realistic `~11.5 cm` corduroy rib pitch (`16` ribs / `1.85 m`), silky compacted roughness (`0.40–0.46`), organic wind-drift softening along outer shoulders (reflecting abandoned-resort reclamation), and symmetric matching-`trailId` bilinear interpolation + multi-trail Y-junction coherence blending (`WorldData.SampleTrailData`, `TerrainBlueprint.EvaluateWorldZone`).
  - *Windblown high-alpine ridge snow*: Elevation-modulated sleeker sastrugi normals and wind-glazed roughness (`0.58`) above timberline.
  - *Glacier & wind-scoured ice*: Translucent cool glacier-blue tint (`0.58, 0.74, 0.88`) laced with bright white ski-scrape striations (`IceNormal.png`), low glossy roughness (`0.11–0.28`), and Fresnel sky reflection.
  - *Sheltered forest snow*: Softer roughness (`0.86`) and canopy-shaded indirect fill beneath dense spruce stands.
  - *Shadow-side directional relief*: Shaded snow retains readable sastrugi/mogul curvature via subtle sky-normal tilt modulation (`shadowSlopeRelief`).

### Alpine Granite Cliffs, Sculpted 3D Buttresses, Boulders & Vegetation (`Tools/build_alpine_rocks.py`, `SnowTerrain.shader`, `AlpineRock.shader`, `InstancedForest.cs`, `Conifer*.shader`, `Alpine.shader`)
- **2K Photographic Alpine Granite PBR Suite (`Tools/generate_textures.py --rocks-only`)**: Fused CC0 Poly Haven 2K photogrammetry cliff & rock scans (`cliff_side` + `rock_face_03`) with exact periodic **2D FFT Poisson height integration** into three linear/sRGB 2048 px maps (`AlpineGraniteAlbedo.png`, `AlpineGraniteNormal.png` with integrated photographic height in `A`, and `AlpineGraniteDetailNormal.png` with close-range chipped granite micro-detail + cavity in `A`), replacing warm brown sandstone and flat cliff paint.
- **7 Sharp-Faceted Watertight 3D Granite Archetypes (`Tools/build_alpine_rocks.py`)**: Replaced smooth rounded boulders and melted voxel mounds with 7 planar-cleaved (`bmesh.ops.bisect_plane`), stratified, angle-split-normal (`34°–36°`) solid 360° watertight granite formations (0 boundary / 0 non-manifold edges, single connected component): `AlpineBoulderA` (4.0 m cleaved block), `AlpineBoulderB` (4.8 m stratified slab), `AlpineBoulderC` (3.8 m frost-shattered talus cluster), `AlpineCrag` (9.0 m jagged fin), `AlpineOutcrop` (16.0 m stepped bastion), plus two new mountain-scale cliff formations — **`AlpineCliffButtress` (27.0 m)** and **`AlpineRidgeSpire` (24.0 m)** — baking 4-channel geological vertex colors (`R` crevice AO, `G` ledge snow shelf, `B` ground collar, `A` convex ridge edge-wear).
- **4K Relief Shaders & Watertight Shadows (`AlpineRock.shader`, `SnowTerrain.shader`)**: Added triplanar height-based parallax offset (`< 90–140 m`), 1-tap sun-direction micro-relief self-shadowing (`hSun - hHere`), 3-scale rotated/fold-warped cliff mapping (eliminating horizontal brick striping), cool Teton slate-gray ambient calibration (preventing midnight-indigo shadow crush), convex quartz edge-wear highlighting, wall-embedded negative-`inst.a` snow-collar suppression, and zero-normal-extrusion `ShadowCaster` eliminating 4K split-edge shadow pinholes.
- **Geological Rock & Cliff Placement (`InstancedForest.cs`)**: Eliminated random isolated boulders scattered across open snow bowls and smooth mountain tops. Embedded slope-tilted monumental 3D `AlpineCliffButtress` and `AlpineRidgeSpire` formations along sheer mountain walls and rocky ridge skylines (visible out to `1.38 km`), stepped `AlpineOutcrop`/`AlpineCrag` ribs on rocky rims, and gravity-fed angular talus clusters strictly at the downhill bases of cliffs.
- **Conifers & distant pines**: Unified `AlpineSun` + `EvaluateAlpineAmbientRich` across `ConiferFoliage`, `ConiferSnow`, `ConiferBark`, and `Alpine` (`DISTANT_PINES`). Replaced polka-dot `6.2/m` bough noise with organic snow cushions, lifted living Engelmann spruce needle chroma with warm backlit needle translucency, grounded trunk bases with dark root-well AO (`0.46 → 1.0`), and upgraded `DISTANT_PINES` to dynamically lit organic snow-clumped crowns matching `LOD2` conifers seamlessly.
- **GPU efficiency in dense forests**: Distance-gated near-only noise, translucency, and GGX specular on far LOD2 conifers (`> 80–160 m`) plus exact `< 45 m` early-out in `ApplyAlpineAtmosphere`, recovering `1.2–2.1 ms` GPU in dense spruce glades with zero visual change.

![Before and after 4K alpine granite rock and mountain cliff reconstruction](RocksBeforeAfter4K.png)

![Native 4K close-up showcase of sculpted granite cliff buttresses, boulders, and clean alpine bowls](AlpineRocks4K.png)

### First-Person Equipment, Snow Spray & Motion Vectors (`EquipmentPBR.shader`, `SkiTopsheet.shader`, `SkiTracks.shader`, `SnowSpray.shader`, `SnowSprayAtlas.png`, `SkierView.cs`, `ChaseCamera.cs`, `SkiSound.cs`)
- Unified skier shell, leather gloves, freeride skis, bindings, poles, ski tracks, and spray onto the shared alpine lighting and snow-bounce fill, matching surrounding snow and conifer shadows seamlessly.
- Rebuilt snow displacement as a physically grounded dual-layer authored sprite system (`SnowSprayAtlas.png` 1024 px 4×4 RGBA sheet: top 2 rows feathery dry-snow powder plumes, bottom 2 rows crisp granular ski-edge crystal splashes) with `WholeSheet` per-particle birth-locked tile selection (zero mid-flight flicker, zero world-space noise swimming, zero spinning, zero mid-air camera spawns). In deep powder and hard carves, snow launches physically off the front ski shovels and outside cutting edges with realistic ballistic arcs, upright sunlit-crest / glacial-blue underside lighting under AgX, and smooth aerodynamic drag into a trailing roostertail, while staying spotless when cruising straight on groomers.
- Enhanced first-person tactile skiing immersion: deep-powder ski float/sink (`4.8–9.2 cm`) with rockered tip planing and dynamic topsheet snow accumulation (`_SnowCover`), deeper carved powder trenches with sunlit berms, turn-apex camera head lead, carving G-force / landing compression dip, distinct tactile feel on powder vs. corduroy vs. ice, and dual-band stereo billowing powder swoosh audio.
- Added `LightMode = "MotionVectors"` passes to `EquipmentPBR.shader` (supporting skinned `TEXCOORD4` `positionOld`) and `SkiTopsheet.shader` (supporting dynamic `FlexSki` deformation), enabled `MotionVectorGenerationMode.Object` on player gear, and switched `MotionBlur` to `MotionBlurMode.CameraAndObjects` (`Low = 0.065`, clamp `0.014`) so moving ski tips and gloves remain razor-sharp at 60–100 km/h while peripheral snow preserves subtle speed sensation.

![First-person deep powder bow wave and snow-dusted ski shovels](FirstPersonPowder.png)

### Shadows, Exposure, AgX Tonemapping, Cinematic Color Grades & Anti-Aliasing (`VisualsSetup.cs`, `GameSettings.cs`, `MenuSystem.cs`, `PC_RPAsset.asset`, `PC_Renderer.asset`, `DefaultVolumeProfile.asset`)
- **Shadows**: Tightened URP depth bias (`0.22 → 0.14`) and normal bias (`0.72 → 0.48`), refined 2- and 3-cascade splits (`0.16`, `0.10 / 0.34`, cascade border `0.20`) for crisp close-range tree/rock/skier grounding, and tuned `AlpineSSAO` (`Intensity 0.46`, `DirectLightingStrength 0.16`, `Radius 0.36`, `Falloff 85`) for clean contact creases without dark snow halos.
- **Exposure, AgX & 5 Selectable Cinematic Color Grades**: Migrated `DefaultVolumeProfile.asset` from ACES to URP 17.7 **AgX** (`ColorGradePreset`, configurable in **Settings → Graphics → Color Grade** or cycled live with **`G`** while skiing without affecting `V` amber goggle lens tint or quality presets):
  1. **Alpine Cinema** (Default) — Rich theatrical contrast, crisp cool glacial shadows, warm sunlit snow crests, and balanced alpine depth.
  2. **Crisp Natural** — Clean, restrained documentary alpine daylight faithful to pure winter photography.
  3. **Golden Morning** — Warmer golden-hour sun glow across snow crests with soft alpine-blue shadows.
  4. **Glacier Cold** — High-altitude crisp blue-steel winter air with stark sunlit snow highlights.
  5. **Kodak Film** — Subtle vintage 35 mm winter film look with warm highlights, soft filmic shadow lift, and fine organic grain.
- **Anti-aliasing & upscaling**: Added `AntiAliasingChoice.SMAA` (`Balanced` / `Adaptive` default, Medium quality on Tier 1 / High on Tier 2), calibrated URP `TAA` (`High`, `baseBlendFactor 0.84`, `CAS 0.22`, `mipBias -0.35`), kept `MSAA 4×` on `High`/`Ultra`, `FXAA` on `Performance`, and enabled `FSR 1.0` upscaling whenever `renderScale < 0.99`.

![Comparison of all five selectable cinematic Color Grade presets](ColorGrades.png)

## 5. Quantitative Photometric Verification (Before vs After)

Measured across identical `1920 × 1080` `GoldRun` and `1280 × 720` `WorldQA` frames (sRGB `0–255` luminance):

| Shot | Baseline Mean | Q5 Mean | Baseline P99 | Q5 P99 | Clip `≥ 253` (Base → Q5) | Crushed `≤ 15` (Base → Q5) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| `gold-01-summit-dropin` | 166.3 | **178.2** | 221.6 | **226.7** | 0.19% → **0.18%** | 0.02% → **0.00%** |
| `gold-04-juniper-forest` | 154.9 | **171.4** | 213.6 | **222.8** | 0.18% → **0.18%** | 1.69% → **0.14%** |
| `gold-06-cascade-headwall` | 125.5 | **151.0** | 214.7 | **223.7** | 0.15% → **0.15%** | 3.98% → **0.56%** |
| `gold-07-cascade-park-bench` | 155.9 | **182.6** | 207.3 | **226.0** | 0.18% → **0.18%** | 1.41% → **0.22%** |
| `gold-08-lower-timber-gorge` | 143.9 | **170.5** | 216.3 | **224.9** | 0.15% → **0.15%** | 2.09% → **0.21%** |
| `world-02-juniper-summit` | 169.8 | **184.5** | 218.1 | **222.5** | 0.19% → **0.19%** | 0.00% → **0.00%** |
| `world-14-juniper-base` | 160.6 | **185.0** | 215.9 | **223.0** | 0.00% → **0.00%** | 0.01% → **0.00%** |

Sunlit snow highlights sit cleanly in `222–227 / 255` (`~88%` display luminance) with **0.00% clipped terrain/sky pixels** (`0.15–0.19%` is exclusively HUD white typography), while crushed forest shadows fell **7×–12×** (`3.98% → 0.56%`, `1.69% → 0.14%`).

## 6. Scalable Graphics Presets & Measured Apple Silicon M5 Performance

All 24 `1920 × 1080` runs (`Tools/unity.sh perfbench 1920 1080 <preset>`, `60 Hz` `VSync ÷2` on `120 Hz` M5 MacBook Air) locked **59.8–59.9 FPS** with **zero frames `> 25 ms`** and **zero frames `> 33 ms`**:

| Preset | Render Scale / AA | Shadows / SSAO / Tier | FPS (6 routes) | 1% Low | `p95` ms | GPU Avg ms | Draws / Tris | Visual Tradeoff |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| **Performance (0)** | `0.85` FSR / FXAA | `1× 1024`, `145 m`, No SSAO, Tier 0 | **59.8–59.9** | 50.6–53.2 | 17.25–17.39 | **6.6–6.9** | 329–376 / 2.4–3.4M | Preserves full Q5 lighting, snow, cliffs, sky & equipment; softer mid shadows, single-octave micro-grain/sparkles, no SSAO/motion blur. |
| **Balanced (1)** | `0.92` FSR / SMAA Med | `2× 2048`, `185 m`, SSAO On, Tier 1 | **59.8–59.9** | 49.7–55.2 | 17.19–17.46 | **6.7–7.4** | 374–420 / 2.7–4.2M | Matches pre-Q5 baseline GPU cost while delivering full dual-octave snow, SSAO crevices, volumetric shafts, and SMAA clarity. |
| **Adaptive (4, Default)** | `0.96` FSR / SMAA Med | `2× 2048`, `200 m`, SSAO On, Tier 1 | **59.8–59.9** | 52.4–55.2 | 17.21–17.51 | **6.8–8.5** | 379–422 / 2.8–4.4M | Never downscaled (`0.96 → 0.96`, `ao = 1`) across all 6 routes; best sustained 1080p fidelity/headroom balance on fanless M5. |
| **High (2)** | `1.00` Native / MSAA 4× | `3× 2048`, `220 m`, SSAO On, Tier 2 | **59.8–59.9** | 51.8–57.6 | 16.89–17.56 | **6.8–11.9** | 396–459 / 3.0–5.0M | Native 1080p MSAA 4× crisp foliage, 3-cascade 220 m shadows, full detail budget; still 0 frames `> 25 ms` on M5 Air. |

Additional standalone verification:
- **Continuous 1080p Adaptive `goldrun` (330 s, 4,986 m, 1,577 m drop)**: **59.5 FPS**, `p50 16.69 ms`, `p95 17.80 ms`, `gpu 10.3 ms`, `cpu95 2.95 ms`, `436 MB` peak RAM, `2` frames `> 33 ms` over ~19,700 frames (recorded before the final `1.2–2.1 ms` conifer/atmosphere GPU pass).
- **720p `profile`**: Chase **59.81 FPS** (`p95 16.90 ms`, `3/900 > 20 ms`), First-person **59.85 FPS** (`p95 16.84 ms`, `1/900 > 20 ms`).
- **Automated tests**: `42/42` Edit Mode, `10/10` Play Mode, `codesign --verify --deep`, `10/10` smoke + `1,200`-tick Physics Lab replay (`0` magenta), zero Metal shader warnings.

### Measured Native 4K (`3840 × 2160`) Apple Silicon M5 Metal Performance (With 3D Granite Cliff Buttresses & 2K Rock Relief)

Fresh installs default to **Native** Borderless resolution (`GameSettings.resolutionIndex = 4`) so 4K 27-inch monitors launch razor-sharp out of the box, with `Adaptive` starting at `0.84` FSR 1.0 (`3225 × 1814 → 3840 × 2160`). Measured across all 6 `perfbench` routes at **`3840 × 2160`** (`60 Hz` `VSync ÷2` on `120 Hz` M5 Air):

| Preset (at 4K `3840 × 2160`) | Effective Scale / AA / SSAO | FPS (6 routes) | 1% Low | `p50` ms | `p95` ms | Frames `> 33 ms` | Notes |
| --- | --- | ---: | ---: | ---: | ---: | ---: | --- |
| **Performance (0)** | `0.85` FSR / FXAA / Off | **56.8–59.9** | 29.7–57.4 | 16.67–16.68 | 16.83–25.09 | 0–15 | Locked `59.9 FPS` on Ridge, Glacier Cirque & Chase; smoothest 4K cruising. |
| **Adaptive (4, Default)** | `0.78–0.84` FSR / SMAA / Auto | **50.7–59.9** | 31.8–56.4 | 16.67–17.05 | 16.88–25.28 | **0–1** | Crisp near-4K sharpness (`59.9 FPS` Glacier Cirque, `58.5–58.7` Summit/Chase, `50.7–55.4` dense forest). |
| **High (2, Native 4K MSAA 4×)** | `1.00` Native / MSAA 4× / On | **32.6–43.0** | 23.8–29.7 | 24.92–33.20 | 33.17–33.87 | 21–367 | Full 8.3M-pixel native 4K with 4× MSAA & SSAO; ultra-sharp scenic/screenshot tier. |

## 7. Known Limits & Future Extensions

- **Future dynamic weather & time-of-day**: Moving the directional light azimuth/elevation dynamically will require either runtime far-terrain horizon shadow marching or a time-of-day shadow lookup replacing the static `27° / 56°` `WorldMaskmap.bytes` terrain-shadow channel.
- **Abandoned resort integration**: The unified `AlpineSun` + `EvaluateAlpineAmbientRich` + `ApplyAlpineAtmosphere` shader contract is already wired into `AlpineBuilding.shader`, ready for future weathered lodges, frozen lift stations, snow-drifted interiors, and storytelling props without re-tuning world exposure.
- **Subtle distant cliff warmth at grazing sun**: On wide distant peaks (`> 1.5 km`) directly facing the warm morning sun, faint atmospheric warm scatter can still tint exposed rock slightly warm beige; acceptable and naturalistic, though worth revisiting when adding overcast/storm profiles.
