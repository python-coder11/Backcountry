# Backcountry roadmap

## Completed milestones

### v0.1 — Initial prototype
Established the Unity 6 URP project, Git/LFS workflow, baseline Juniper Ridge descent, procedural prototype visuals, chase camera, and automated macOS build/capture verification.

### v0.2 — Skiing physics, Physics Lab & controls
Implemented the 120 Hz constrained carving/sidecut/pressure/slip model, surface profiles (groomed, powder, ice), analog gamepad and keyboard/mouse bindings, Physics Lab with 18 deterministic trials, A/B CSV/JSON telemetry, and procedural ski audio/spray.

### v0.3 — Open-world mountain visual foundation, continuous skinned skier & traversal expansion
Delivered a cohesive photographic alpine visual overhaul and open-world exploration foundation while preserving all v0.2 physics regressions and ~60 FPS performance on Apple Silicon M5:
- **Terrain & real-world DEM**: Continuous 1.04 km × 1.72 km interconnected **Juniper Massif** with eroded ridges, glacial cirque **West Powder Bowl**, **Juniper Boulevard**, narrow forested **Timberline Cut**, **Spruce Glades**, **Bumps Alley** moguls, backcountry ridge/valley base, reusable 16-bit DEM import hook, and an 18.4 km distant alpine panorama built from real USGS 3DEP / Mapzen Terrarium 16-bit **Grand Teton Range** elevation data (`AlpineRange`).
- **PBR rendering & atmosphere**: HDR + **ACES Filmic** tonemapping, Split Toning, solar bloom, blazing low alpine sun-in-frame with starburst/Mie scattering (`Atmosphere.hlsl`), 3-cascade shadows (235 m), CC0 Poly Haven 2K PBR snow/cliff/bark/fabric textures (`SnowTerrain`), and configurable graphics quality presets (`F5`).
- **Blender asset pipeline & GPU-instanced forest**: 4 multi-LOD 3-layer snow-draped winter conifer archetypes (CC0 pine bark + dark shadowed needles + sculpted 3D snow blankets across LOD0/LOD1/LOD2), 3 decimated CC0 Poly Haven photogrammetry alpine boulders/outcrops, wooden trail signs, rendered via frustum-culled `Graphics.RenderMeshInstanced`.
- **Continuous skinned skier, graphic freeride equipment & 2-bone bone IK**: Blender-rigged continuous `SkinnedMeshRenderer` humanoid skier (`Skier_Rigged.fbx`), glossy graphic rockered freeride skis (`Ski_Freeride.fbx`, `SkiTopsheet.shader`), bindings, 4-buckle boots, freeride poles, helmet/iridium goggles, and backcountry pack driven by independent terrain-conforming skis, world-space 2-bone analytical bone IK, hip angulation, torso counter-rotation, and clean first-person ski-tip framing.
- **Open-world traversal foundation**: 360° fall-line skiing (`FreeExplore`), flat pole-push, low-speed pivoting/sidestepping, tight skid/jump turns, uphill **Ski Touring** (`B`), and **On-Foot Bootpacking** (`E`, skis strapped diagonally to pack).

### v0.4 — Comprehensive visual, first-person immersion & game presentation overhaul
Elevated Backcountry from a visual prototype into a cohesive, launch-ready first-person-primary alpine skiing experience while maintaining ~60 FPS on Apple Silicon M5 and 100% test compatibility:
- **URP rendering, SSAO, Motion Blur & clear winter morning atmosphere**: Added URP depth-based `AfterOpaque` Screen-Space Ambient Occlusion (`AlpineSSAO` on `PC_Renderer.asset`), restrained camera Motion Blur, dynamic speed Vignette, a global alpine sky `ReflectionProbe`, drifting animated clouds, crepuscular sun-shaft aerial scattering, physically informed upward snow-bounce indirect fill (`Atmosphere.hlsl`), rotated anti-tiling snow micro-normals (`SnowTerrain.shader`), and sunlit airborne diamond-dust/spindrift particles (`AlpineAtmosphere.cs`).
- **Winter understory & close-range detail**: Added Blender-authored frosted alpine winter shrubs (`AlpineShrub.fbx`) and snow-blanketed fallen deadfall logs (`FallenLog.fbx`) scattered via GPU instancing along forest margins, boulder rims, and glade clearings, plus canopy-density queries for forest wind audio.
- **First-person-primary experience reconstruction**: Made first-person the primary interactive perspective with eye-level attachment to the skier's physical head/body rig, spring-damped vertical terrain absorption, carving bank, independent free-look (including glancing down at boots & skis), configurable dynamic FOV, and split-mesh skinned rigging (`Skier_HeadCollar` vs `Skier_Body`) so freeride gloves, gauntlet cuffs, jacket sleeves, skis, and legs stay visibly connected without collar clipping.
- **Multi-layered stereo procedural alpine audio (`SkiSound.cs`)**: Rebuilt audio synthesis into a non-repetitive stereo soundscape featuring ambient high-altitude air, forest canopy breeze, speed-responsive wind, distinct groomed corduroy chatter, steel-edge carving ring, powder cushion billow, icy scrape, landing impact crunch, pole-plant clicks, climbing-skin touring swish, and bootpack snow footsteps.
- **Full game presentation & persistent scalability (`MenuSystem.cs`, `GameSettings.cs`, `RunHud.cs`)**: Built a live cinematic Main Menu (Continue, Free Ski, Mountain Selection, Settings, Quit), an interactive Mountain Selection screen with a procedurally rendered topographic contour mini-map and clickable drop pins, a 4-tab persistent Settings panel (Graphics, Camera, Audio, Controls) with keyboard/mouse/gamepad navigation, a minimal compass/elevation/speed HUD with Hide-HUD (`H`) and separated Developer Diagnostics (`F3`), and a functional Pause Menu.

### v0.5 — Trees, rocks and environmental collision reconstruction
Reconstructed winter conifer snow realism, alpine rock geometry/shaders, and physical environmental collisions while preserving locked ~60 FPS on Apple Silicon M5 and 100% test compatibility:
- **Feathered conifer snow & canopy realism**: Replaced flat opaque submesh-2 snow sheets with crossed 3D botanical spruce fronds, dark woody inner limbs, a 2K packed snow-clump/height/AO branch mask (`ConiferBranchSnowMask.png`), `SV_IsFrontFace` + close-range underside suppression, and alpine snowpack ground-bounce illumination (~24% fewer triangles and one fewer instanced draw pass per tree).
- **Watertight 360° alpine rocks & Whiteout triplanar shading**: Replaced broken open-shell rock scans with 5 strictly verified watertight manifold granite archetypes (`AlpineBoulderA/B/C`, `AlpineCrag`, `AlpineOutcrop`, `0` boundary / `0` non-manifold edges across all LODs), Ben Golus Whiteout world-space triplanar normal mapping, snow-bounce fill, upper-ledge snow caps, base snow-drift collars, and natural talus clustering.
- **Spatial-hashed swept environmental collisions (`ObstacleField.cs`)**: Added an O(1) 12 m spatial-hash 3D tapered-capsule collision system covering every tree trunk (never outer foliage), boulder, crag, outcrop, jumpable fallen log, and signpost, with continuous sub-stepped glancing deflection, direct speed bleed & smooth recovery across `AlpineSkiing`, `SkiTouring`, and `OnFoot`.
- **Dedicated Environmental Test Area (`Tools/unity.sh envqa`)**: Added a repeatable side-by-side comparison clearing for tree snow methods, underside canopy views, 360° rock gallery checks, and PlayMode obstacle collision verification.

### v0.6 — Free ski movement playtest & Adaptive Performance / LOD Reconstruction
- **Free ski movement**: Full-circle traverses, skid pivots, sideslip and uphill steps, loaded takeoffs, rate-controlled spins and flips, grab pose, switch landings and graded recovery. Free ski controls are standard on all practice courses.
- **Unified zero-pop conifer LODs & IGN cross-fading**: Rebuilt all four conifers in Blender from a single shared deterministic branch/snow skeleton across `LOD0`/`LOD1`/`LOD2`, cutting `LOD0` geometry by ~5.5× (`108.8K → 19.6K` tris on `SpruceTall`) while preserving full crown density and closed snow volumes on `LOD2` (`1,022` tris), paired with per-instance directional hysteresis and Interleaved Gradient Noise (IGN) screen-space cross-fading for trees and rocks.
- **GPU/shader/terrain optimization & frame pacing**: Guarded cliff FBM sampling in `SnowTerrain.shader`, added selective steep-chunk shadow casting in `Mountain.cs`, added dynamic `_BackcountryShadowFade` and fast 2-octave cloud shading at lower atmosphere quality, clamped `Maximum Allowed Timestep` to `0.05 s`, and clamped interpolation in `SkiRun.LateUpdate()`.
- **Adaptive Performance & differentiated presets**: Introduced `PerformanceMonitor`, `AdaptivePerformanceController` (GPU-vs-CPU bottleneck classification, smooth render-scale/shadow/atmosphere/SSAO/LOD-bias scaling, hysteresis, cooldowns, gradual recovery), five meaningfully differentiated presets (`Performance`, `Balanced`, `High`, `Ultra`, `Adaptive` default), Target FPS + Adaptive Graphics + SSAO toggles in Settings, an upgraded `F3` Developer Diagnostics panel with a live 174-frame bar graph, and repeatable standalone benchmarks (`Tools/unity.sh bench`, `Tools/unity.sh lodqa`).

## Next priorities (v0.7+)

### Movement validation
- Compare assisted and manual landings on changing grades. Check grab reach, reverse visibility, head clearance during flips and high-speed impacts in dense trees.
- Extend F4 traces with trick input and orientation. Add full per-action rebinding, separate left/right grips and dedicated switch poses after controller playtesting.

### Human playtest sign-off & ski feel refinement
- Collect human playtest feedback across keyboard, trackpad, and physical Xbox-compatible controllers on first-person comfort, carving feel, mogul absorption, touring/bootpacking transitions, and audio balance.
- Refine `SkiTuning.asset` defaults via Physics Lab A/B trials based on playtest feedback.

### Expanded mountain world, infrastructure & dynamic weather
- Add interactive ski-map zoom/pan, custom waypoints, and real-world DEM chunk streaming for multi-square-kilometer alpine regions.
- Add recessed bootprint decals in `OnFoot` mode and interactive binding/input rebinding UI inside Settings -> Controls.
- Stage one functional chairlift (boarding, riding state extending `TraversalMode`, unloading, return loop) and subtle summit/base alpine shelter architecture.
- Add dynamic weather & time-of-day presets (clearing storm, active snowfall, overcast flat light, golden alpenglow, fresh powder accumulation).
- Expand modular equipment customization (freeride powder skis, carving skis, touring setups, apparel palettes) and authored animation blends over the v0.4 skinned rig.
