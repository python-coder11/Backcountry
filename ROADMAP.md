# Backcountry roadmap

## Completed milestones

### v0.1 — Initial prototype
Established the Unity 6 URP project, Git/LFS workflow, baseline Juniper Ridge descent, procedural prototype visuals, chase camera, and automated macOS build/capture verification.

### v0.2 — Skiing physics, Physics Lab & controls
Implemented the 120 Hz constrained carving/sidecut/pressure/slip model, surface profiles (groomed, powder, ice), analog gamepad and keyboard/mouse bindings, Physics Lab with 18 deterministic trials, A/B CSV/JSON telemetry, and procedural ski audio/spray.

### v0.3 — Open-world mountain visual foundation, articulated skier & traversal expansion
Delivered a cohesive photographic alpine visual overhaul and open-world exploration foundation while preserving all v0.2 physics regressions and 60 FPS performance on Apple Silicon M5:
- **Terrain & environment**: Continuous 1.04 km × 1.72 km interconnected **Juniper Massif** with eroded ridges, glacial cirque **West Powder Bowl**, **Juniper Boulevard**, narrow forested **Timberline Cut**, **Spruce Glades**, **Bumps Alley** moguls, backcountry ridge/valley base, reusable 16-bit DEM import hook, and seamless 360° eroded distant mountain ranges (`AlpineRange`).
- **PBR rendering & atmosphere**: HDR + Neutral filimic tonemapping, 3-cascade shadows (225 m), shared `Atmosphere.hlsl` sky/aerial perspective, dual-scale normal-mapped `SnowTerrain` shader (corduroy, wind sastrugi, micro-sparkle, ice sheen, triplanar granite cliffs), and configurable graphics quality presets (`F5`).
- **Blender asset pipeline & GPU-instanced forest**: 4 multi-LOD winter conifer archetypes with botanical needle cards and baked conical volume normals, 3 fractured granite rock/outcrop archetypes, wooden trail signs, rendered via frustum-culled `Graphics.RenderMeshInstanced`.
- **Skier, modular equipment & 2-bone IK animation**: Blender-authored alpine skier, parabolic rockered skis, bindings, 4-buckle boots, carbon poles, helmet/goggles, and backcountry pack driven by independent terrain-conforming skis, analytical 2-bone leg/arm IK, hip angulation, torso counter-rotation, and clean first-person ski-tip framing.
- **Open-world traversal foundation**: 360° fall-line skiing (`FreeExplore`), flat pole-push, low-speed pivoting/sidestepping, tight skid/jump turns, uphill **Ski Touring** (`B`), and **On-Foot Bootpacking** (`E`, skis mounted on backpack).

## Next priorities (v0.4+)

### Core skiing feel & human playtest sign-off
- Collect human playtest feedback on the upgraded v0.3 environment across keyboard, trackpad, and physical Xbox-compatible controllers (carve initiation, edge release, powder feel, mogul absorption, touring/bootpacking transitions, and camera comfort in glades).
- Refine physics defaults in `SkiTuning.asset` via Physics Lab A/B trials based on human feedback.

### Expanded backcountry & resort infrastructure
- Add skinning/bootpack camera & audio polish (footstep crunch, binding click, skin glide swish) and snow footprint decals in `OnFoot` mode.
- Add real-world alpine DEM terrain tile loader & chunk streaming for multi-square-kilometer mountain ranges.
- Stage one functional chairlift (safe boarding, riding state extending `TraversalMode`, unloading, return loop) and subtle resort base lodge / summit patrol hut architecture.
- Add dynamic weather & snow-state progression (clearing storm, light snowfall, overcast flat light, golden-hour sun angle, fresh powder accumulation).
- Expand modular equipment customization (freeride powder skis, carving skis, touring setups, apparel palettes) and full skinned-mesh character rigging when moving toward production art polish.
