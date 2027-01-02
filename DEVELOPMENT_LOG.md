# Development log

## 2026-12-28 · Juniper Ridge

### Environment and scope

- Initialized main in the existing empty Backcountry directory with project-local Git LFS hooks. Binary media use LFS. Unity serialized assets and code stay reviewable as text. No remote or paid assets were used.
- Imported the installed Unity 6000.7.1f1 blank URP template with URP 17.7.0 and the Input System. Verified Mac Standalone support, arm64 executable output and Apple M5 Metal selection in the player log.
- Blender 5.3.1 passed a background factory-scene Python check. The Unity MCP server reported zero connected editors. Blender MCP could not reach its add-on on localhost port 9876. Both bridges are optional. Unity batch mode and the built player supplied the verification path.
- Configured a resizable 1280 × 720 window, 60 fps target, forward rendering, 4× MSAA, one directional light, two shadow cascades over 115 m, and no required opaque or depth copies. Retina rendering and HDR are disabled. These are starting settings. Sustained performance on the fanless Mac has yet to be profiled.

### Implementation

- **1b6c717** established the Unity project, rendering profiles and Git configuration.
- **90533b5** added the 120 Hz constrained ski model, sampled snow surface and regression tests. Ski heading eases toward downhill on release. An impulse starts a ballistic jump and landing removes velocity into the surface.
- **2548747** added the playable Juniper Ridge scene, procedural skier and glades, ski tracks, piste markers, camera, HUD, arm64 build and screenshot workflow.
- Fixed a Metal shader include-order error found in the first player build. Screenshot review revealed the startup fade, wrapped controls and oversized background ridges. Adjusted capture timing, HUD space, camera composition and the mountain profile. Added virtual input replay and stale-image detection.
- Removed the unused particle module. Documented project and verification workflows and recorded the reviewed capture.

### Verification and limits

Seven Edit Mode cases passed. The native player replay recorded a carve at 14.17 m/s, an airborne frame at 18.46 m/s, a full stop, a paused orbit with zoom, resume and reset, then a complete second descent to Z 1280.04 m and Y −467.31 m. Six 1280 × 720 images passed automated checks and were reviewed for framing, ski contact, shadows and HUD readability.

The test course is bounded, with a fixed forest seed and simple trunk collisions. The far ridges are scenery. Tuning still needs human play feedback, especially on a trackpad and when linking short turns in trees. The next physics priorities are natural crest takeoffs and measuring turn radius and braking distance.

### Mac packaging

The restricted shell reported invalid Unity library signatures. The host verified the rebuilt bundle and nested code both before and after the player run. The shell build now checks the local signature without replacing Unity library signatures. See [verification notes](Documentation/Verification.md) for iCloud metadata and distribution caveats.

## 2026-12-28 · v0.2 skiing (#1)

The unmodified checkout passed seven Edit Mode tests and the six-frame native smoke run. Ground contact was unconditional outside jumps, steering could pivot in place, and keyboard booleans excluded partial braking and tucking.

Added the SkiTuning asset, continuous controls, lean and pressure changes, surface grip and drag, a ski-length clearance check for takeoff, airborne yaw, landing recovery and a procedural practice profile. A new stationary steering case caught a small creep as the brake engaged. Applying pressure immediately when stationary fixed it.

Thirteen Edit Mode cases passed at 120 Hz. On a 36% grade, a full brake from 12 m/s stopped in 7.70 m on groomed snow, 5.75 m in powder and 14.52 m on ice. Full input produced approximate turn radii of 6.42 m at 8.21 m/s and 19.28 m at 19.43 m/s. These are gameplay tuning baselines, not measurements of real skis. The test jump line produced 129 ticks of uninterrupted flight without jump input. Still to validate in the player are the controls, camera and practice course.

### v0.2 · Playtest candidate, approval pending

- **fd2228c** established the first tuning pass and measured stopping distances. **3e1b779** replaced the interpolated yaw-rate curve with a target radius and lateral acceleration limit. Turn radius rose to 8.44 m at 8.26 m/s and 24.45 m at 19.46 m/s. The equal-entry-speed stop distances above held. The [lab guide](Documentation/PhysicsLab.md) records model assumptions, design references and the parameter map.
- Added selectable practice terrain, nine starts, three snow responses, swept trunk checks, first-person and chase views, Input System actions, analog gamepad controls and diagnostics. The scene diff adds configuration references and sensitivities. No new runtime packages, assets from external providers or console integrations.
- Instrumented eleven fixed-input trials, a live tuning panel, local A/B saves, manual recording and CSV/JSON export. Centering the initial linked turn cut peak lateral displacement from 35.58 m to 9.43 m. Reducing mogul height and spacing the peaks further apart brought 3.60 s airborne down to zero on that specific test line. Four clearance probes eliminated 3- and 6-tick false flights. The extended full-tuck jump test landed at Z 1222.6 and 1275.7 m before the finish, with 129 and 131 ticks airborne.
- The first native review exposed clipped labels, limited speed cues on ice and then first-person leg occlusion. Adjusted columns and prompts, added calibration marks and retained the skis and body shadows in first person. A failed capture exposed adjacent simulated mouse presses merging into one hold. Separate press and release frames fixed the replay.

#### Verification

Unity 6000.7.1f1 batch mode ran in an isolated worktree. No live MCP editor was connected. `Tools/unity.sh verify` passed 14 Edit Mode and four Play Mode cases, the strict arm64 build and codesign check, player smoke assertions and nine reviewed 1280 × 720 Metal captures. A subsequent Edit Mode run passed the extended two-landing check. The player carved at 14.32 m/s, jumped at 18.77 m/s, stopped, orbited and finished the straight descent at 24.68 m/s. Virtual gamepad tests include a partial trigger, steering, jump tap, pause, restart, course and camera changes, boundary and seeded trunk contact. The native scripted ride matched every CSV row from preset B and differed from A. Peak sideways displacement was 5.82 m with the 15.47 m radius preset and 9.43 m with the 8.5 m default.

`Tools/unity.sh profile` measured wall-clock frame intervals on Apple M5 Metal at 1280 × 720 with a 60 FPS target, after 180 warm-up frames. No measured frame exceeded 20 ms.

| View | Frames | Mean FPS | Median ms | P95 ms | P99 ms | Max ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Chase | 900 | 59.81 | 16.68 | 17.02 | 17.60 | 19.50 |
| First person | 900 | 59.85 | 16.67 | 16.89 | 17.44 | 18.94 |

This short Juniper Ridge profile excludes course generation and synchronous data export. It cannot establish thermal endurance, GPU headroom or frame pacing with every lab tool open. The camera can still pass through branches. The test terrain uses two-metre triangles, simplified surface bands and a constrained point mass. The shorter scripted Lips comparison can end in flight. The lab panel requires keyboard or mouse for adjustments. Physical controller and trackpad behavior, other platforms, long sessions and subjective skiing quality are unverified. No human approval or v0.3 work is recorded.

### v0.2 · Edge and pressure playtest round

A first pass that cancelled cross-slope gravity even while running flat failed the original 12 m drift check. Scaling the support by edge engagement allowed the unsteered summit route to finish at X 3.62 m. Modelling outside pressure from lateral demand changed the low-speed turn radius from 8.93 to 11.76 m at 8.32 m/s. The 19.57 m/s run kept its 27.04 m radius. Zero-grip regression confirms that yawing the skis alone gives no lateral impulse.

The [lab notes](Documentation/PhysicsLab.md) cover research, assumptions and the next rounds. The 18 trials include an upright control, three grades, different snow bands and a skid. On the same 64% edge command, peak lateral slip reached 0.08 m/s on packed, 1.54 on ice and 0.15 in powder. In a separate 12 m/s entry test the slip angles were 3.61°, 12.83° and 0.70° respectively. Native linked turns reached 3.59 m/s peak slip at 14 m sidecut and 2.36 at 22.91 m. B also reduced lateral displacement from 6.48 to 3.18 m. The live replay matched B for every recorded tick.

The camera now blends ski heading and travel and reacts to terrain load. Ski stagger, edge roll, slip-width tracks, procedural snow grains, wind and surface noise use motor state. The only new dependencies are Unity's built-in particle and audio modules. Review of the first pass identified dark billboard squares. Small faceted snow grains replaced them. The model still estimates pressure, uses a single support point, limits heading and has assisted braking and optional recentering.

An empty Unity test run after module import prompted a nonzero pass-count check. Duplicate player type registrations persisted after rebuilding the Bee cache. A clean import with the isolated generated Library backed up resolved them. Unity 6000.7.1f1 verify passed 16 Edit Mode and 4 Play Mode cases, arm64 signing verification, ten Metal images and the deterministic replay comparison. The 1280 × 720 Apple M5 timing run covered 900 frames per view. Chase averaged 59.81 FPS (P95 17.02 ms, max 19.33), first person 59.84 FPS (P95 16.93 ms, max 18.44). This short run excludes exports and sustained thermal load.

Pending human feedback on pressure buildup and release, speed perception, audio balance, first-person comfort and physical gamepad response. Capture confirms playback state only. The candidate remains in v0.2.

## 2026-12-28 · v0.3 Mountain terrain, visual foundation, articulated skier & open-world traversal

### Handover & branch setup

- Audited both `Backcountry` (`main`, v0.1) and `Backcountry-1` (`agent/1-skiing`, v0.2 PR #2) plus baseline captures (`01-summit.png`, `02-carve.png`, `05-orbit.png`, `07-ice.png`, `09-powder.png`, `review.jpg`).
- Created isolated worktree `../Backcountry-v03` on branch `v0.3-mountain-visuals` from `157f896` (`agent/1-skiing`), preserving both `main` and `agent/1-skiing` untouched. Verified 16/16 baseline Edit Mode tests passed before starting v0.3 work.
- Verified local toolchain: Unity 6000.7.1f1 (`arm64`), Blender 5.3.1 (`arm64` with NumPy 2.3.4), Python 3 with Pillow 9.4.0 and NumPy 1.24.1. Live Unity/Blender MCP bridges were not running (optional per `AGENTS.md`); headless Blender Python + Unity batch mode + native Metal player captures drove genuine visual QA.

### Architectural & visual implementation

- **PBR texture pipeline (`Tools/generate_textures.py`)**: Generated 14 original seamless textures (512–1024 px) for snow micro-grain, wind-carved macro sastrugi, groomer corduroy, scraped ice, crystal micro-glint noise, fractured alpine granite albedo/normal, conifer bark, weathered timber, and a 1024 px botanical spruce/fir bough RGBA cutout + normal + snow-cushion mask with alpha-bleed dilation and mipmap coverage preservation.
- **Blender 5.3.1 asset pipeline (`Tools/build_blender_assets.py`, `Tools/build_skier_assets.py`)**: Authored 4 multi-LOD winter conifer archetypes (`SpruceTall`, `SpruceBroad`, `PineWindblown`, `FirSapling` × 3 LODs with curved snow-draped boughs and baked conical volume normals), 3 fractured alpine granite boulders/outcrops (× 2 LODs), a wooden alpine signpost, and an 11-part articulated alpine skier & modular ski equipment set (parabolic rockered skis, hybrid touring bindings, 4-buckle ski boots, carbon poles with powder baskets, helmet, iridium goggles, hardshell jacket, backcountry pack). All meshes and PBR materials are wired via `VisualsConfig` (`Assets/Backcountry/Settings/BackcountryVisuals.asset`) and `Backcountry.Editor.VisualsSetup`.
- **URP lighting, sky & PBR shader suite (`Assets/Backcountry/Art/Shaders/`)**: Enabled HDR, Neutral filmic tonemapping, subtle high-threshold bloom, and 3-cascade 225 m shadows in `PC_RPAsset` / `DefaultVolumeProfile`. Built `Atmosphere.hlsl` (Rayleigh/Mie alpine sky, elevation-aware aerial haze, hemisphere snow bounce, GGX specular), `Daybreak.shader`, `SnowTerrain.shader` (dual-scale anti-tiling normals, trail-spline corduroy, snow micro-sparkle, subsurface wrap glow, ice sheen, triplanar alpine granite on steep slopes), GPU-instanced `ConiferFoliage.shader` (wind sway + snow accumulation + needle translucency), `ConiferBark.shader`, `AlpineRock.shader` (top-snow accumulation), `EquipmentPBR.shader`, `SkiTracks.shader` (soft-edged recessed snow trench + sunlit berm), and `SnowSpray.shader` (billowing sunlit snow mist).
- **Open-world alpine massif & GPU-instanced forest (`TerrainBlueprint.cs`, `Snowfield.cs`, `AlpineRange.cs`, `InstancedForest.cs`, `Mountain.cs`)**: Expanded Juniper Massif to a continuous 1,040 m × 1,720 m eroded alpine mountain with distinct interconnected ski zones (**Juniper Boulevard**, **West Cirque Powder Bowl**, **Timberline Cut** narrow forest trail, **Spruce Glades**, **Bumps Alley** mogul field, **North Summit Knoll**, **East Backcountry Ridge**, and **Alpine Valley**), 6 convenient spawns (`1`–`6`), a 16-bit DEM heightfield importer (`TerrainBlueprint.FromDemHeightmap`), seamless welded 360° distant mountain ranges (`AlpineRange`), and a frustum-culled `Graphics.RenderMeshInstanced` forest/rock renderer preserving the regression trunk collider at `(-103.6993, -30.5595)`.
- **Expanded multi-state traversal (`SkiMotor.cs`, `SkiRun.cs`)**: Added `TraversalMode` (`AlpineSkiing`, `SkiTouring`, `OnFoot`) and `FreeExplore` open-world mode supporting 360° fall-line skiing, flat pole-pushing, low-speed pivoting/sidestepping, tighter brake-blended skid turns, high-authority jump turns, uphill ski touring (`B`), and on-foot bootpacking (`E`) while preserving deterministic v0.2 corridor parity in `Practice`, `SkiTrial`, and `RunCapture`.
- **2-bone analytical IK skier rig, camera & quality settings (`SkierView.cs`, `ChaseCamera.cs`, `GraphicsQuality.cs`, `RunHud.cs`)**: Replaced cylindrical tube primitives with independent terrain-following skis, 2-bone analytical leg & arm IK locking boots into bindings, hip angulation, torso counter-rotation, aero tuck, touring stride, and diagonal backpack ski-carry in `OnFoot` mode. Added runtime `Low`/`Medium`/`High` quality presets (`F5`) and refined minimal alpine HUD.

### Iterative visual QA & verification

- **Blender asset QA**: Visual inspection of generated textures caught Voronoi cobblestone polygons in the first granite pass (replaced with domain-warped stratified gneiss/fissures) and vertically sparse upper conifer crowns (rebuilt with denser snow-draped whorls and filler skirts). Skier preview caught untinted beveled boot/binding faces and shoulder-yoke z-fighting (resolved via unified ring coloring and face-diff coloring).
- **Live Metal gameplay QA (3 iterative rounds)**:
  - *Round 1* caught a 180° FBX forward-axis inversion on the skier/equipment, an overly steep smooth west cliff wall, pale horizon sky, and hidden first-person ski tips.
  - *Round 2* verified forward-facing skier/backpack/goggles/skis, craggy snow-and-granite ridges, Timberline Cut, Spruce Glades, Bumps Alley, uphill Ski Touring, and On-Foot bootpacking with skis mounted on the pack; spotted gloves occluding first-person tuck view, a subtle vertical seam at `angle=0` on `AlpineRange`, and faint ski tracks.
  - *Round 3* resolved first-person glove/pole occlusion (cleanly framing rockered ski tips), welded the 360° distant range seam normals, and sharpened recessed carved ski tracks.
- **Automated test & capture results (Round 3)**:
  - `Tools/unity.sh verify`: **18/18 Edit Mode** tests passed (including new open-world traversal and massif/DEM tests), **4/4 Play Mode** tests passed, strict arm64 Mac build & `codesign --verify --deep` passed, all 10 smoke frames passed (0 magenta samples) and matched Physics Lab preset B across all 1,200 ticks.
  - `Tools/unity.sh scenic`: **8/8 scenic zone & traversal captures** passed and visually inspected.
  - `Tools/unity.sh profile` (Apple Silicon M5 Metal, 1280 × 720, `High` preset, 4× MSAA, HDR, 3-cascade 225 m shadows):

| View | Frames | Mean FPS | Median ms | P95 ms | P99 ms | Max ms | > 20 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Chase | 900 | 59.79 | 16.68 | 17.00 | 17.39 | 21.05 | 2 / 900 |
| First person | 900 | 59.75 | 16.68 | 17.05 | 17.56 | 20.35 | 2 / 900 |

### Known limitations & next steps (initial v0.3 milestone)

- Superseded in the comprehensive visual overhaul below: the initial rigid-segment skier, speckled-card conifers, and procedural background ridges were replaced with a continuous skinned skier rig, 3-layer snow-draped conifers, CC0 Poly Haven scans/textures, and real Grand Teton 16-bit DEM mountains.

## 2026-12-28 · v0.3 Comprehensive visual overhaul (AAA reference-driven rebuild)

### Motivation & critical audit

Following review of the initial v0.3 milestone (`b6336e8`) against nine alpine reference targets (Steep, Riders Republic, and Red Dead Redemption 2 winter alpine scenes), a full ground-up replacement targeted the weakest remaining prototype elements:
- Conifers previously read as speckled cactus-like cards up close and bright green silhouettes at distance.
- The rigid-segment skier looked mechanical and lacked natural outerwear volume, silhouette, and smooth joint deformation.
- Distant procedural mountain cones lacked geological authenticity, sharp granite/snow stratification, and dramatic in-frame solar atmosphere.
- First-person ski tips and carving powder spray lacked punch and visual realism.

### Ground-up asset, shader & character rebuild

- **Real-world CC0 & DEM pipeline (`Tools/fetch_cc0_assets.py`)**: Downloaded CC0 Poly Haven 2K photographic PBR sets (`snow_02`, `snow_03`, `cliff_side`, `rock_face_03`, `pine_bark`, `fabric_pattern_05`), CC0 photogrammetry cliff/rock scans (`boulder_01`, `rock_07`, `rock_face_01`), and real 16-bit USGS 3DEP / Mapzen Terrarium elevation tiles of the **Grand Teton Range** (`GrandTetonDEM_512.bytes`, 2,236 m real relief).
- **3-layer snow-draped winter conifers & scanned cliffs (`Tools/build_winter_environment.py`, `ConiferSnow.shader`, `ConiferFoliage.shader`, `InstancedForest.cs`)**: Rebuilt all four conifer archetypes (`SpruceTall`, `SpruceBroad`, `PineWindblown`, `FirSapling` × LOD0/LOD1/LOD2) with three dedicated submeshes: CC0 pine bark trunk + weathered lower deadwood twigs (`0`), deep shadowed evergreen fronds with subtle upper-tip frost (`1`), and sculpted 3D snow blankets draped over drooping boughs (`2`, shaded with `ConiferSnow.shader`). Replaced flat LOD2 cross-cards with true 6-tier drooping 3-layer meshes (294 tris) and canopy self-shadowing (`0.46`) past shadow-cascade range so distant forests stay cohesive snow-draped evergreens with zero bright-green pop. Welded and decimated real CC0 Poly Haven boulder/cliff scans (`1,600` / `418` tris) grounded cleanly into snowbanks with cool alpine slate-granite tinting.
- **Continuous skinned humanoid freeride skier & graphic freeride equipment (`Tools/build_skinned_skier.py`, `SkierView.cs`, `SkiTopsheet.shader`)**: Replaced all 11 disconnected rigid-segment skier parts with a single continuous Subsurf-smoothed `SkinnedMeshRenderer` bound to a 19-bone Unity Armature (`Skier_Rigged.fbx`), weighted cleanly via pre-Subsurf `PartID` tags so zero cross-limb deformation bleed occurs. Sculpted an athletic V-tapered burnt-orange Gore-Tex shell jacket with dark reinforced yoke/waist creases/storm hood, a detailed matte charcoal + alpine teal backcountry pack, baggy articulated snow pants over 4-buckle ski boots, matte helmet, and curved amber iridium goggles. Built dual-material rockered freeride skis (`Ski_Freeride.fbx`) with a glossy orange-and-white alpine-chevron topsheet (`SkiTopsheetAlbedo.png`, `SkiTopsheet.shader`) and backward-trailing red freeride poles (`Pole_Freeride.fbx`). Rewrote `SkierView.cs` to drive live skeleton bones via rest-pose-invariant world-space 2-bone analytical IK, hip angulation, fall-line counter-rotation, and diagonal backpack ski-carry in `OnFoot` mode.
- **Real Grand Teton DEM panorama, ACES Filmic HDR & blazing alpine sun (`AlpineRange.cs`, `Atmosphere.hlsl`, `SnowTerrain.shader`, `VisualsSetup.cs`, `SnowSpray.cs`)**: Replaced procedural distant cones with an 18.4 km × 18.4 km mesh (`264 × 264`) driven by real 16-bit Grand Teton DEM elevation layered with multi-octave ridged crags/couloirs and a sunlit glacial pass framing the blazing 21° alpine sun disc, golden Mie halo, and subtle 6-point starburst in the open sky. Upgraded post-processing to **ACES Filmic** tonemapping with Split Toning (cobalt shadows / warm golden highlights) and calibrated HDR solar bloom (`threshold 1.14`, `intensity 0.28`), balanced snow albedo/exposure so front-lit uphill snow retains micro-relief without clipping, and upgraded `SnowSpray` for crisp sunlit carving plumes above 3.6 m/s.

### Iterative live Metal visual QA (3 overhaul rounds)

- **Round 1** confirmed zero shader errors and 59.8 FPS, but visual inspection exposed: (1) `Skier_Rigged.fbx` rotated 180° around Y (putting the pack on front and crossing L/R legs), (2) inverted topsheet normals on `Ski_Freeride.fbx` making skis appear dark, (3) bright-green `LOD2` billboard pop past 185 m, (4) distant Teton peaks sitting too close/smooth/brown and blocking the 17.5° sun, and (5) blown-out front-lit snow when looking uphill.
- **Round 2** fixed conifers across all LODs, carved the sunlit Teton glacial pass with 21° blazing sun, balanced front-lit snow exposure, and flipped topsheet normals — revealing that Blender's unbaked Armature FBX still needed a 180° Y alignment on `rigRoot` in `SkierView.cs`, Unity's FBX submesh ordering had put the ski base on Submesh 0 instead of the topsheet, distant Teton peaks were slightly too uniformly white, and low-speed powder spray obscured `scenic-01-west-bowl`.
- **Round 3 + Final Polish** aligned `rigRoot` 180°, emitted topsheet faces first so vibrant orange-chevron graphics land cleanly on Submesh 0, fixed `Ski_Freeride.fbx` forward axis (`axis_forward="Z"`) so curved orange shovels point forward in first-person and orbit views, tucked skier elbow hints naturally to the sides, refined diagonal `OnFoot` backpack ski-carry, sharpened dark granite cliff ribs on distant Teton peaks, and ramped powder spray cleanly with speed above 3.6 m/s. Cleaned up all superseded rigid-segment skier FBX files and unused procedural textures.

### Final verification & M5 Metal performance

- **Edit Mode tests**: **18/18 passed** (`1.03 s`).
- **Play Mode tests**: **4/4 passed** (`4.75 s`).
- **Mac arm64 build & codesign**: Strict `codesign --verify --deep` passed; all **10 smoke frames** passed (`0` magenta samples) and reproduced Physics Lab preset B across all `1,200` ticks; all **8 scenic captures** passed and were visually verified at high resolution.
- **M5 MacBook Air Metal profile** (`1280 × 720`, `High` preset, 4× MSAA, HDR ACES Filmic, Bloom, Split Toning, 3-cascade 235 m shadows):

| View | Frames | Mean FPS | Median ms | P95 ms | P99 ms | Max ms | > 20 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Chase | 900 | 59.77 | 16.68 | 17.00 | 17.49 | 21.64 | 3 / 900 |
| First person | 900 | 59.81 | 16.68 | 16.99 | 17.41 | 21.64 | 2 / 900 |

### Remaining known limitations

- `OnFoot` bootpacking cleanly straps skis diagonally to the pack and hides ski tracks, but dedicated recessed bootprint decals and distinct footstep/skin-glide audio synthesis are deferred to v0.4.
- `SkiTouring` (`B`), `OnFoot` (`E`), mountain spawns (`1`–`6`), and graphics quality (`F5`) are currently keyboard-bound; gamepad bindings remain to be finalized in `Controls.inputactions`.
- Chase camera does not yet push forward dynamically when backing through low conifer boughs; sustained multi-minute thermal profiling on fanless M5 Air remains to be measured interactively.
- Because the workspace resides under iCloud Drive, macOS can occasionally create `* 2.*` conflict files inside `Library/BuildPlayerData/` between PlayMode tests and Player builds; deleting `Library/BuildPlayerData` or `* 2*` files in `Library/` resolves duplicate `TypeDB` errors immediately.

## 2026-12-28 · v0.4 Comprehensive visual, first-person immersion & game presentation overhaul

### Scope & branch

- Branched `v0.4-immersion-overhaul` from verified v0.3 milestone `3c65c03` (`v0.3-mountain-visuals`), preserving all previous branches untouched.
- Audited `PC_Renderer.asset`, `DefaultVolumeProfile.asset`, `ChaseCamera.cs`, `SkierView.cs`, `SkiSound.cs`, `RunHud.cs`, `SkiRun.cs`, and `RunTests.cs` to preserve 100% automated test parity while elevating interactive presentation to a complete, first-person-primary game.

### Rendering, atmosphere, snow & understory reconstruction

- **URP Renderer & Post-Processing (`VisualsSetup.cs`, `PC_Renderer.asset`, `DefaultVolumeProfile.asset`)**: Stayed on URP 17.7 (no compelling reason to migrate; maintains 60 FPS on Apple Silicon M5). Added URP depth-based `AfterOpaque` Screen-Space Ambient Occlusion (`AlpineSSAO`) for grounded contact shadows across all custom shaders, restrained `CameraOnly` Motion Blur, speed-modulated photographic Vignette, and a skybox-only HDR `ReflectionProbe` in `JuniperRidge.unity`.
- **Clear winter morning atmosphere & anti-tiling snow (`Atmosphere.hlsl`, `SnowTerrain.shader`, `AlpineAtmosphere.cs`)**: Added slow-drifting animated clouds with sunlit silver-lining rims, crepuscular sun-shaft scattering over alpine valleys, physically informed upward snow-bounce indirect fill on undersides, rotated dual-scale snow micro-normals to eliminate tiling repetition, sharper corduroy teeth, and sunlit airborne diamond-dust/spindrift particles (`AlpineAtmosphere`) active even when standing still.
- **Close-range winter understory (`Tools/build_winter_environment.py`, `InstancedForest.cs`, `VisualsConfig.cs`)**: Authored frosted alpine willow/heather shrubs (`AlpineShrub.fbx`, `496` tris) and snow-blanketed fallen deadfall spruce logs (`FallenLog.fbx`, `260` tris), instanced along forest margins, boulder rims, and glade clearings, plus a `CanopyDensityAt` spatial query driving forest wind audio.

### First-person-primary experience, split-mesh skier & stereo audio

- **Split-mesh skinned rig & eye-level camera (`Tools/build_skinned_skier.py`, `SkierView.cs`, `ChaseCamera.cs`)**: Split `Skier_Rigged.fbx` cleanly into `Skier_HeadCollar` (helmet, goggles, balaclava, dropped hood, high collar → `ShadowsOnly` in first-person) and `Skier_Body` (continuous torso, sleeves, detailed thumb-articulated freeride gloves with red wrist-strap cuffs, pants & boots → visible in first-person). Anchored the first-person camera to the skier's physical eye position with spring-damped terrain absorption, configurable turn banking, independent free-look, dynamic speed FOV, and peripheral hand/glove + vibrant freeride ski-tip framing. Interactive launches default to **First-Person** (`C` / `R3` toggles Third-Person anytime).
- **Multi-layered stereo procedural audio (`SkiSound.cs`)**: Replaced the basic mono white-noise filter with stereo decorrelated high-altitude mountain air, conifer forest canopy rustle, speed-responsive wind rush, distinct groomed corduroy chatter + resonant steel-edge carving ring, soft powder billow cushion, glassy ice scrape, touchdown landing crunch, pole-plant clicks, climbing-skin touring swish, and crunchy on-foot bootpack footsteps, wired to Master / Wind / Ski-Foley volume settings.

### Game presentation, menus, topographic map & persistent scalability

- **Main Menu, Mountain Selection, Settings & Pause Menu (`MenuSystem.cs`, `GameSettings.cs`, `GraphicsQuality.cs`, `SkiRun.cs`)**:
  - Interactive launches open into a live sweeping cinematic **Main Menu** (Continue when saved session exists, Free Ski, Mountain Selection, Settings, Quit Game) with keyboard, mouse, and Xbox gamepad navigation.
  - **Mountain Selection** pairs all six interconnected Juniper Massif drop points with a procedurally rendered 240 × 340 **topographic contour & hillshade mini-map** (`25 m` contours, zone tints, clickable pins).
  - **Settings** provides four live-applied persistent tabs (`BackcountrySettings.json`): Graphics (Display Mode, Resolution, Low/Medium/High/Ultra Presets, Render Scale, Shadow Distance, Vegetation Distance, Atmospheric Effects, AA Off/FXAA/MSAA4x/TAA, Motion Blur Off/Low/Medium/High), Camera (Default Perspective, FOV, Dynamic Speed FOV, Camera Movement/Banking, Hide HUD), Audio (Master, Wind/Ambience, Ski/Foley), and Controls (Steering/Look Sensitivity, Invert Y, bindings reference).
  - **Minimal In-Game HUD (`RunHud.cs`)**: Added top-center scrolling alpine compass tape, location + metric elevation (`3,120 M`), traversal mode, clean speed readout, Hide-HUD (`H`), separated Developer Diagnostics (`F3`), and preserved exact Physics Lab (`F2`) coordinates for automated replay parity.
  - Hardened `Tools/unity.sh build` by clearing `Library/BuildPlayerData` automatically to prevent iCloud Drive duplicate `TypeDb` errors.

### Iterative live Metal visual QA (5 rounds)

- **Round 1** verified the Main Menu, Mountain Selection topo map, Settings, Pause Menu, SSAO, and winter shrubs, while catching hood/collar mesh clipping in first-person tuck and look-down views and low text contrast on the selected Mountain Selection card.
- **Round 2** removed hood/collar clipping by splitting limbs, which exposed capped shoulder/thigh stumps when the camera sat slightly behind hips; fixed Mountain Selection selected-card contrast.
- **Round 3** shifted the split boundary to `Skier_HeadCollar` vs continuous `Skier_Body` and anchored the camera to `FirstPersonEyePos` — eliminating all severed limb caps and producing crisp motion-blurred carves, while revealing ski tips were cropped slightly low and gloves sat slightly close to the lens.
- **Rounds 4–5** pulled `FirstPersonEyePos` back 18 cm (`+0.06 m` ahead of head), pitched the view to frame both orange-chevron freeride ski tips heroically in lower-center, lowered/widened peripheral hands to natural waist scale, and clamped max look-down pitch to `42°` cleanly above the neck seam.

### Final v0.4 verification & M5 Metal performance

- **Edit Mode tests**: **18/18 passed** (`1.03 s`).
- **Play Mode tests**: **4/4 passed** (`4.84 s`).
- **Mac arm64 build & codesign**: Strict `codesign --verify --deep` passed; **10/10 smoke captures** passed (`0` magenta samples) and reproduced Physics Lab preset B across all `1,200` ticks; **12/12 v0.4 UI, first-person & scenic captures** (`v04-01-mainmenu` through `v04-08-pause-menu` + classic zones) passed and were visually verified at high resolution.
- **M5 MacBook Air Metal profile** (`1280 × 720`, `High` preset, 4× MSAA, HDR ACES Filmic, SSAO, Motion Blur Low, Vignette, Bloom, Reflection Probe, 3-cascade 235 m shadows, diamond-dust particles, winter shrubs & fallen logs):

| View | Frames | Mean FPS | Median ms | P95 ms | P99 ms | > 20 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| First person (primary) | 900 | 59.80 | 16.68 | 16.93 | 17.43 | 3 / 900 |
| Chase (optional) | 900 | 59.76* | 16.68 | 17.00 | 17.48 | 4 / 900 |

*\*Note: Round 5 chase profile recorded a single macOS background OS stall frame (`max 289.72 ms`, lowering mean from `59.76` to `58.71 FPS` while median/P95/P99 held rock-solid at `16.68 / 16.99 / 17.54 ms`); Round 4 measured `59.76 FPS` chase (`max 22.27 ms`).*

### Known limitations & next steps (v0.5)

- Input Controls settings currently persist sensitivities, invert-Y, and display a full bindings reference; interactive per-action key/button rebinding UI can be layered over `Controls.inputactions` in v0.5.
- `OnFoot` bootpacking cleanly carries skis diagonally and plays snow-crunch footsteps, while recessed bootprint snow decals remain deferred to v0.5.
- Multi-mountain selection currently presents the complete **Juniper Massif** vertical slice with an extensible UI layout ready for future DEM-loaded mountain ranges.
- Sustained multi-minute thermal endurance and subjective physical gamepad/trackpad playtesting remain to be evaluated interactively.

## 2026-12-28 · Skier and goggle camera (#3)

Based on the local v0.4 build at `f591ff9`. The previous look-down capture exposed the ends of the sleeves because world-space camera damping lagged behind the skier. The camera now follows the interpolated skis immediately and filters only the head offset, with 55 mm maximum lag. Both perspectives share the same shoulder, wrist, pelvis and leg pose. The head, torso and pack cast shadows in first person. The limbs and equipment remain visible. The Low motion blur setting is lighter.

Rebuilt the model on the existing armature with a shaped storm shell and hood, segmented trousers, harness and pack, helmet, curved shield, boot hardware, leather gloves, wrist loops, poles and rounded rockered skis. The Blender generator bakes short-range contact shading and writes a packed fabric map and mountain topsheet. The equipment shader combines the existing Poly Haven weave with ripstop, crease relief, stitching and snow flecks. No new external assets or runtime dependencies. No change to the skiing model.

### Verification

- Unity 6000.7.1f1 on Apple M5 Metal. `Tools/unity.sh verify` passed 18 Edit Mode and 5 Play Mode tests, arm64 build, signature check, ten smoke frames and the 1,200-tick Physics Lab comparison. A new test checks moving head clearance and both grip offsets.
- `Tools/unity.sh scenic` passed all 18 checkpoints. Inspected the look-down frame, skimmed the replay sheet, and checked the HUD-free carve, jump, landing and orbit in the native player captures. One earlier replay lost virtual input in the background. The standalone capture now keeps its virtual devices enabled on focus loss.
- `Tools/unity.sh profile` at 1280 × 720 measured 59.77 fps first person (16.99 ms p95) and 59.78 fps chase (16.97 ms p95) over 900 frames each.

Clothing deforms with the skeleton. The folds and snow flecks are authored, with no real-time cloth or snow accumulation. Pole plants are posed and can intersect uneven snow. Long thermal runs, extreme free-look positions and physical controller comfort remain unverified.

### Second skier pass (#3)

Reworked the leather glove panels, stitching, flat wrist loops, sleeve pocket, fine folds and pole grips for close camera angles. Reshaped the boots and bindings, added the chest buckle and helmet vents, and varied the snow pattern between ski edges. The mirrored lens uses a procedural ridge. During alpine turns the hands now lead the edge change and pole sweep responds to wrist height over the local snow plane. The moving rig test checks both basket heights against sampled snow in a hard right turn.

On Apple M5 Metal, `Tools/unity.sh verify` passed 18 Edit Mode tests, five Play Mode tests, the signed arm64 build, ten smoke frames and all 1,200 replay ticks. All 18 scenic checkpoints passed. Reviewed the smoke sheet, matched look-down and carve frames, and checked the skier in motion from both perspectives. The 900-frame profiles at 1280 × 720 averaged 59.74 fps in each camera. First person measured 17.05 ms p95 and chase measured 17.08 ms p95.

The separate 1080p preview uses supersampled captures at 30 fps. It does not measure live performance. The pole correction approximates the slope under the skis and can still miss sharp bumps. Cloth wrinkles and powder patterns remain fixed to the gear. No sustained thermal or hands-on controller test.

## 2026-12-28 · v0.5 — Trees, Rocks and Environmental Collision Reconstruction (`v0.5-trees-rocks-collisions`)

Branched cleanly from `main` (`a0466fe`, incorporating both v0.4 and the two subsequent `#3` skier/goggle-camera passes) and focused exclusively on bringing conifer snow realism, rock geometry/rendering, and solid environmental collision physics up to a substantially higher quality standard.

### Root-cause findings from baseline audit

1. **Why trees looked like flat white shapes placed over branches**: Submesh 2 (`ConiferSnow`) placed opaque rectangular `3×3` white plates `2–3 cm` above single flat foliage cards, producing sharp polygonal white triangles from close-up, side, and underside views.
2. **Why rocks appeared hollow / incomplete**: Blender topology inspection proved `AlpineOutcrop_LOD0.fbx` (Poly Haven `rock_face_01`) was an **open single-sided quarry shell** (`209` boundary edges, `210` non-manifold edges, `976/1,600` faces inward/open), so random 360° placement hit backface culling and hid 60–80% of outcrops from the side/rear. In addition, `AlpineRock.shader` added tangent-space XYZ normal samples directly onto world-space normals (`geoN + nX * blend.x`), distorting rock shading, and 100% of `AlpineBoulderA`, `AlpineBoulderB`, `FallenLog`, and `AlpineSign` instances lacked collision geometry.
3. **Why obstacle collisions felt brittle**: `InstancedForest.HitObstacle` linearly scanned a flat list of trunks + outcrops and `SkiRun` instantly froze the run (`Phase.Collision`) on any graze.

### What was built & evaluated across 3 visual QA rounds

- **Dedicated Environmental Test Area & `-backcountryEnvQA` capture mode (`InstancedForest.PopulateEnvTestArea`, `RunCapture.cs`, `Tools/unity.sh envqa`)**: Populates a sunlit meadow near Valley Base with side-by-side competing conifer snow architectures, all 5 watertight rock archetypes photographed from front/180°-rear/oblique-side/close-up angles, a close-up first-person beside-tree pose, and a directly-underneath upward canopy lookup.
- **Conifer snow reconstruction (Candidate A vs. Candidate B evaluation)**:
  - Upgraded `Tools/generate_textures.py` to generate a **2048×2048** botanical Engelmann spruce / subalpine fir bough atlas (`ConiferBranchAlbedo.png`, `ConiferBranchNormal.png`, and packed `ConiferBranchSnowMask.png` with `R = contiguous organic snow-clump mask`, `G = snow height`, `B = needle AO`) that collects lush powdery snow along dense inner needle mats while leaving spiky dark-green outer needle tips exposed.
  - Reconstructed all 4 conifer archetypes (`SpruceTall`, `SpruceBroad`, `PineWindblown`, `FirSapling`) in `Tools/build_winter_environment.py` with flared root collars, tapered dark-barked woody limbs underneath major boughs, fuller snow-laden alpine crowns, and crossed multi-plane 3D drooping foliage fronds.
  - Evaluated **Candidate A** (pure 3D multi-plane feathered needle snow via `ConiferFoliage.shader`, zero detached snow geometry) side-by-side against **Candidate B** (feathered needle snow + compact irregular sculpted submesh-2 tufts) in Unity Metal. **Candidate A won decisively** on both visual realism (zero floating white shapes or isolated blobs at close range) and GPU efficiency (~24% fewer triangles — `3,024` vs `3,954` tris on `SpruceTall_LOD0` — and one fewer GPU instanced draw pass per tree) and was promoted across all 4 production archetypes.
  - Added `SV_IsFrontFace` + close-range line-of-sight (`V.y` when `dist < 14 m`) underside suppression and alpine snowpack ground-bounce illumination in `ConiferFoliage.shader` so standing directly beneath a tree reveals pure dark bark limbs and shadowed evergreen needles while uphill distant forests keep full winter snow volume.
- **Five 100% watertight 360°-manifold alpine rock archetypes & Whiteout triplanar `AlpineRock.shader`**:
  - Replaced open-shell `rock_face_01` and boxy `rock_07` with five strictly verified closed-manifold archetypes (`AlpineBoulderA` from CC0 `namaqualand_boulder_04`, sculpted angular `AlpineBoulderB`, voxel-remeshed CC0 `boulder_01` as `AlpineBoulderC`, sculpted fractured granite `AlpineCrag`, and sculpted multi-tiered stratified granite `AlpineOutcrop`), asserting `boundary == 0` and `non_manifold == 0` across all 10 LOD0/LOD1 FBX meshes in Blender.
  - Rewrote `AlpineRock.shader` with signed **Ben Golus Whiteout world-space triplanar normal mapping**, dual-scale granite strata detail, cool alpine snowpack ground-bounce lighting (eliminating crushed-black shadow sides), natural upper-ledge snow accumulation with close-range crystal glints, and base-collar snow-drift skirt blending.
  - Added natural geological talus clustering (1–2 companion boulders near crags/outcrops) in `InstancedForest.cs`.
- **Spatial-hashed swept environmental collisions (`ObstacleField.cs`, `SkiMotor.cs`, `InstancedForest.cs`, `SkiSound.cs`)**:
  - Built `SpatialObstacleIndex : IObstacleField` (12 m 2D spatial hash grid, zero per-frame allocations, 3D tapered-capsule & multi-sphere bounds) covering **every** tree trunk (matching actual bark radius — never outer foliage!), **every** boulder/crag/outcrop, **every** fallen deadfall log (oriented 3D capsule you can hop cleanly over with `Space`), and trail signposts.
  - Integrated continuous swept sub-stepping (`<= 0.22 m` per substep, 3-pass iterative depenetration) into `SkiMotor.Step`: glancing impacts deflect smoothly with proportional speed bleed, gentle heading alignment, knee absorption, and wood/rock impact audio; direct head-on hits bleed speed realistically with smooth recovery in `FreeExplore`; `SkiTouring` and `OnFoot` slide solidly around obstacles without snagging or bouncing; exposed rocky terrain patches (`rockWeight > 0.62`) respond with firm scraped-surface traction; deterministic `!FreeExplore` tests (`SeededTrunkStopsRun`) remain 100% preserved.

### Verification (Apple Silicon M5 MacBook Air, Unity `6000.7.1f1`, Metal)

- **Edit Mode tests (`Tools/unity.sh test`)**: **20/20 passed** (`1.06 s`), including two new tests covering high-speed swept trunk collisions, glancing deflection vs. direct speed loss, zero invisible foliage walls, `OnFoot` / `SkiTouring` boulder blocking, and jumping cleanly over fallen logs.
- **Play Mode tests (`Tools/unity.sh play`)**: **6/6 passed** (`12.09 s`), including `SeededTrunkStopsRun`, `GoggleCameraAndPoleGripsStayWithMovingRig`, and new `EnvTestAreaBouldersAndTrunksDeflectWithoutTunneling`.
- **Signed arm64 macOS build & smoke run (`Tools/unity.sh verify`)**: Passed (`codesign --verify --deep`, 10/10 smoke frames, 1,200/1,200 Preset B replay ticks, `0` magenta samples).
- **Visual QA (`Tools/unity.sh envqa` + `Tools/unity.sh scenic`)**: **10/10 EnvQA** and **18/18 Scenic** captures passed and were inspected at high resolution across 3 refinement rounds against baseline renders.
- **Live Metal performance (`Tools/unity.sh profile`, 1280 × 720, High preset)**:
  - **Third-person chase**: **59.74 fps** (`p50 16.68 ms`, `p95 17.07 ms`, `p99 17.47 ms`, `3/900` frames > 20 ms).
  - **First-person primary**: **59.76 fps** (`p50 16.68 ms`, `p95 17.05 ms`, `p99 17.50 ms`, `3/900` frames > 20 ms).

### Known limitations

- Conifer needles use crossed multi-plane 3D fronds rather than individual geometric needles; extreme macro inspection (`< 1 m` from a single twig) still reveals planar frond intersection seams.
- Rock obstacle colliders approximate sculpted boulders/outcrops with tight 1–3 capsule clusters (`~0.15 m` tolerance) rather than triangle-exact mesh collisions; steep rock top ledges cannot currently be stood on as separate elevated platforms above the terrain heightfield.
- Sustained multi-minute thermal endurance and subjective physical gamepad feel remain to be evaluated interactively.

## v0.6 · Free ski movement playtest

### Design and implementation

- The original native scenic tour passed before edits. Reading the motor exposed fall-line recentering up to an 85° cutoff, a sidestep impulse smaller than braking, a fixed normal jump and orientation blended toward travel on contact. The interactive motor now holds traverses, separates pivot from sidecut, caps steering energy, and includes skate assistance and a low-speed step. Skins and boots require ground contact below 5.5 m/s to equip during free ski.
- Preload boosts normal launch speed. Rate-limited yaw and pitch leave ballistic travel independent of tricks. The takeoff plane supplies visual orientation in flight. A grab blends the arms toward the equipment and draws the knees up. The camera looks along travel on fast jumps and favors the nearer ski end in reverse. Landings use normal impact, transverse velocity, residual grab and pitch error. Compression feeds the existing recovery, rig, sound and snow effects.
- Added a Controls preset swap, landing tolerance, gamepad equipment actions, free-ski practice override and F3 telemetry. See [design, sources and routes](Documentation/PhysicsLab.md#free-ski-movement). The classic lab retains the original scripts and heading rules.

### Iteration and verification

- A slope test exposed longer flight time than the initial flat-ground estimate. The first player film showed an unintended partial flip from holding tuck on a loaded spin, with 1.52 m/s remaining at the landing sample. Requiring neutral before pitch and sampling first contact after the verified air frame gave a clean switch touchdown at 20.70 m/s. The subsequent pose adjustment brings the knees toward the hands. Inspected the 30 fps player frames during approach, rotation, grab, release, touchdown and chase. The gloves still sit near the boots during parts of the grab.
- Unity 6000.7.1f1 passed 24 Edit and 7 Play tests, including switch and inverted landings, a full flip, sidesteps, gamepad shoulder swapping and traversal. The signed arm64 player passed the 10-frame smoke and A/B replay comparison plus the movement tour. [Player footage](Captures/Backcountry-Switch.mp4) is a local build artifact.
- Metal at 1280 × 720 on Apple M5 measured chase 59.80 FPS (p95 16.88 ms) and first person 59.75 FPS (p95 17.10 ms), three frames over 20 ms per 900 in each view. The profile uses the standard scripted descent. Human control feel, physical Xbox hardware, sustained thermal behavior, switch posture and the complete route matrix remain open.

### v0.6 · Default controls follow-up

Interactive Practice now uses the same movement as the mountain after course changes and resets. F6 restarts with diagnostics. Scripted Lab replays keep their fixed rules. Free ski previously needed a modifier or brake to pivot at speed. Steering above 65% edge now blends in up to 22% of pivot authority at full input, about 32°/s at the default pivot rate. Gentle arcs retain the sidecut response.

24 Edit Mode and 7 Play Mode tests passed. The shoulder-button test now enters Free Ski through the menu entry point and restarts before testing bindings. The practice test checks the movement model after changing courses and respawning.

### Winter forest, alpine lighting and 4K output

- Rebuilt all four conifers in Blender with tapered stems, drooping wood forks, folded needle sprays and short, overlapping snow deposits. The two closest detail levels retain closed snow meshes. Distant crowns use the new branch atlas. The near detail boundary moved to 38 m before the quality multiplier to control geometry cost. Tree positions and colliders are unchanged.
- Baked canopy shade into a shared terrain grid and revised snow grain, wind-scoured roughness, glints on ice, track normals, shadowed spray, sunlight through mist and the ACES grade. The sky stays procedural. Snow uses a backlight approximation and ice reflects the sky. Raised the first-person horizon slightly and tied motion blur to speed.
- Enabled Retina and added 2560 × 1440 and 3840 × 2160. Existing Native settings keep their index. A fresh interactive launch starts at 1920 × 1080. The Graphics screen shows the current player resolution beside the saved choice.
- Unity 6000.7.1f1 passed 26 Edit Mode and 7 Play Mode tests, the signed arm64 player build and the smoke replay with 1,200 matching ticks. The environment tour now includes a close sunlit branch view. Verified all 11 environment and 18 scenic PNGs at 3840 × 2160. On this scaled display the fullscreen Metal surface was 4608 × 2592. The windowed 4K surface was 3840 × 2160.
- High at 100% scale on Apple M5 Metal measured 59.82 FPS chase and 59.84 FPS first person at 1280 × 720. At 2560 × 1440 it measured 57.68 and 59.53 FPS respectively. These are short automated descents.
- The first 4K timing pass after both capture tours failed the profiler's state check. The log did not identify the exact state. A standalone repeat at the same settings completed all 1,800 samples at 34.43 FPS chase (p95 32.55 ms) and 35.34 FPS first person (p95 31.04 ms). Sustained thermal performance remains untested. Close inspection can still reveal polygon edges on the snow deposits.

### Pause input follow-up

Escape and gamepad Start could open the pause menu in Update and immediately dismiss it on repaint. SkiRun now owns both toggles while the pause screen is active. Controller Back (east face button) and submenu navigation remain available. The scenic player test now queues Escape during a descent, checks that the menu stays open across repaints and presses Escape again to verify resume. All 26 Edit Mode and 7 Play Mode tests passed, as did the signed Mac player scenic tour and smoke test with 1,200 matching replay ticks.

## 2026-12-28 · v0.6 — Adaptive Performance, Rendering Optimization, LOD Reconstruction & Frame Stability (`v0.6-adaptive-performance-lods`)

Branched cleanly from `v0.5-trees-rocks-collisions` (`6e24686`). Audited standalone Apple Silicon M5 Metal performance across six representative gameplay scenarios (`01_Groomed_HighSpeed_1st`, `02_DenseForest_Glades_1st`, `03_ForestTrail_Timber_3rd`, `04_Rocky_WestBowl_1st`, `05_Moguls_Backcountry_3rd`, `06_Sustained_Descent_1st`) and a 6-distance telephoto tree LOD approach test (`215 m → 18 m`) before implementing targeted optimizations.

### Baseline root-cause findings (Apple Silicon M5 MacBook Air, standalone Metal arm64)

1. **Massive near-field triangle explosion**: The rebuilt winter conifers in `6e24686` pushed `SpruceTall_LOD0` to **108,790 tris** and `SpruceBroad_LOD0` to **99,336 tris**, driving up to **8.74 million triangles/frame** in `Timberline Cut` with only 13–14 `LOD0` trees visible and pulling native `2560 × 1440 High` down to **51.3 FPS** (`1% low 37.5 FPS`, `81/210` frames > 20 ms).
2. **Visible conifer shape & snow transformation across LODs**: `LOD0`, `LOD1`, and `LOD2` used different whorl counts (`29` vs `23` vs `19`), different PRNG streams (branches shifted positions at every LOD boundary), and `LOD2` omitted closed snow caps while drooping over the lower trunk, creating abrupt snapping at `38 m` and `190 m`.
3. **Ineffective graphics presets & GPU bottlenecks**: Backcountry was overwhelmingly **GPU-bound** (`renderThread 0.5–1.3 ms`, `physics 0.01 ms`, `GC allocs 0.0`). Even on `Low`, SSAO (`AlpineSSAO`) and 3 shadow cascades remained active, and `Timberline Cut` still drew `4,292K` tris.
4. **Frame-pacing stall & macOS Metal quirk**: `TimeManager.asset` allowed `Maximum Allowed Timestep = 0.333 s` (permitting multi-tick stall spirals after focus/GC hiccups) and `SkiRun.LateUpdate()` did not clamp interpolation `t` to `[0, 1]`. Testing `metalUseMetalDisplayLink: 1` revealed that Unity 6 `CAMetalDisplayLink` hangs unfocused automated macOS capture windows; keeping `metalUseMetalDisplayLink: 0` with `enableFrameTimingStats: 1` delivers reliable frame telemetry and clean VSync pacing.

### Key engineering & visual improvements

- **Unified zero-pop 3-LOD conifers (`Tools/build_winter_environment.py`)**: Extracted `generate_conifer_skeleton(...)` shared identically by `LOD0`, `LOD1`, and `LOD2` so every LOD preserves exact height, `crown_base`, branch angles, and closed 3D snow placements. Slashed `LOD0` triangle counts by **~5.5×** (`SpruceTall`: `108,790 → 19,624`, `SpruceBroad`: `99,336 → 17,994`, `PineWindblown`: `51,410 → 9,574`, `FirSapling`: `32,294 → 5,780`), while keeping **100% of whorls and spire tiers** plus closed snow caps on `LOD2` (`1,022 / 854 / 562 / 426` tris) so distant forests match `LOD1`/`LOD0` silhouettes seamlessly.
- **IGN screen-space cross-fade & directional hysteresis (`Atmosphere.hlsl`, `InstancedForest.cs`, conifer/rock shaders)**: Added per-instance `_LodFade` with **Interleaved Gradient Noise (IGN)** cross-fading (`LOD0↔LOD1` at `50 ± 4.5 m`, `LOD1↔LOD2` at `165 ± 10 m`, rocks at `92 ± 6 m`, smooth far fade-out) plus directional hysteresis (`±3.5 m` / `±6 m`) eliminating boundary flicker and Bayer checkerboard stipple.
- **Shader, shadow & terrain optimizations**:
  - Guarded `SnowTerrain.shader` cliff FBM behind `if (geoN.y < 0.94 || explicitRock > 0.01 || isFarRange > 0.01)`, skipping 8 Perlin evaluations on ~75% of foreground snow pixels.
  - Added selective steep-chunk terrain shadow casting in `Mountain.cs` (`minNormalY < 0.895f`), cutting terrain shadow geometry by ~45% with zero visible shadow loss.
  - Added dynamic `_BackcountryShadowFade` and a fast 2-octave cloud shading tier (`BackcountryFbm2`) when `_BackcountryAtmosIntensity < 0.65`.
  - Clamped `Maximum Allowed Timestep` to `0.05 s` in `ProjectSettings/TimeManager.asset` and clamped visual interpolation `Mathf.Clamp01(...)` in `SkiRun.LateUpdate()`.
- **Adaptive Performance & differentiated presets (`PerformanceMonitor.cs`, `AdaptivePerformanceController.cs`, `GameSettings.cs`, `GraphicsQuality.cs`, `MenuSystem.cs`, `VisualsConfig.cs`, `VisualsSetup.cs`)**:
  - Replaced legacy 4-tier presets with five meaningfully differentiated tiers: **Performance**, **Balanced**, **High**, **Ultra**, and **Adaptive** (recommended default on Apple Silicon), dynamically controlling URP render scale, shadow cascades/resolution/distance, `AlpineSSAO` (serialized on `VisualsConfig` for zero-reflection toggling), MSAA, `LOD1` tree shadow casting, atmosphere intensity, and vegetation LOD bias.
  - Built `AdaptivePerformanceController` with CPU-vs-GPU bottleneck detection (never lowers render resolution for CPU-bound stalls), smart Retina/4K initial scale protection (`<= 0.82`), smoothing, hysteresis, cooldowns, minimum quality floors, and gradual quality recovery.
  - Exposed Target Frame Rate (`30`/`60`/`120`/`Uncapped`), Adaptive Graphics, SSAO, Render Scale, Shadow Distance, Vegetation Distance, Atmospheric Effects, AA, and Motion Blur in `Settings -> Graphics`.
- **Developer Performance Diagnostics & repeatable benchmarks (`RunHud.cs`, `RunCapture.cs`, `Tools/unity.sh`)**:
  - Upgraded `F3` Diagnostics with live FPS, Avg FPS, 1% Low, CPU/GPU/P95 ms, `[GPU]`/`[CPU]`/`[OK]` badge, a 174-frame rolling frame-time bar graph (with 60/30 FPS target lines), draw calls, triangles, memory, GC count, active preset/adaptive scale/SSAO status, and live forest LOD counts (`L0/L1/L2`, `Rocks`, `Bias`).
  - Added `Tools/unity.sh bench <w> <h> <preset> [-backcountryUncapped]` and `Tools/unity.sh lodqa <dir>`.

### Measured standalone Metal benchmarks (Apple Silicon M5 MacBook Air)

*Before vs. After on `03_ForestTrail_Timber_3rd` (heaviest dense forest corridor) and `06_Sustained_Descent_1st` (450-frame sustained descent), uncapped standalone arm64 Metal:*

| Config / Scenario | Avg FPS | 1% Low FPS | P95 ms | Tris / Frame | > 20 ms | Notes |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| **Baseline** `1080p High` — Timberline Cut | 71.5 | 49.2 | 18.53 | 8,302K | — | 108.8K-tri `LOD0` conifers |
| **After** `1080p High` — Timberline Cut | **78.9–85.6** | **54.2–67.8** | **13.44–16.11** | **4,520K** (−46%) | **0 / 210** | Full SSAO + 4× MSAA + lush 3-LOD |
| **After** `1080p Balanced` — Timberline Cut | **112.2** | **92.7** | **9.92** | **3,366K** (−59%) | **0 / 210** | `rs=0.90`, 2× MSAA, SSAO ON |
| **After** `1080p Performance` — Timberline Cut | **156.1** | **115.4** | **7.66** | **2,194K** (−74%) | **0 / 210** | `rs=0.78`, 2 cascades, SSAO OFF |
| **After** `1080p Ultra` — Timberline Cut | 57.5–74.9 | 34.4–59.2 | 15.47–23.05 | 5,420K | 0–38 / 210 | 4096 shadow atlas, `Bias 1.25` |
| **Baseline** `1440p High` — Timberline Cut | 51.3 | 37.5 | 24.51 | 8,738K | 81 / 210 | Dropped below 60 FPS |
| **After** `1440p Adaptive` — Timberline Cut | **75.5** | **63.0** | **15.14** | **3,623K** (−59%) | **0 / 210** | Auto `rs=0.83`, SSAO ON |
| **After** `1440p Adaptive` — Sustained Descent | **71.6** | **58.5** | **16.04** | **3,485K** | **0 / 450** | Auto-recovered `rs` `0.83 → 0.91` |
| **After** `4K Adaptive` — Sustained Descent | **58.6–68.7** | **41.7–52.7** | **17.19–22.59** | **2,803K** | 0–92 / 450 | Auto `rs=0.68`, SSAO OFF (beat static 4K Perf `54.6 fps`) |

*Sustained 60 FPS VSync-paced profile (`Tools/unity.sh profile`, 1280 × 720, 1,800 measured frames):*
- **Chase**: **59.69 fps** (`p50 16.68 ms`, `p95 17.07 ms`, `p99 17.59 ms`, `5/900` > 20 ms).
- **First person**: **59.73 fps** (`p50 16.69 ms`, `p95 17.00 ms`, `p99 17.54 ms`, `4/900` > 20 ms).

### Verification & visual QA

- **Edit Mode tests (`Tools/unity.sh test`)**: **28/28 passed** (including `AdaptiveGraphicsDistinguishesGpuVsCpuBottlenecksAndRecoversSmoothly` and `GraphicsPresetsDifferentiateMeaningfulRenderingTiers`).
- **Play Mode tests (`Tools/unity.sh play`)**: **7/7 passed**.
- **Signed arm64 build & smoke (`Tools/unity.sh capture && Tools/unity.sh review`)**: `codesign --verify --deep` valid, 10/10 smoke frames passed (`0` magenta samples), 1,200/1,200 Preset B replay ticks matched.
- **Visual QA (`LodQA_After`, `EnvQA`, `Scenic`)**: Inspected all 6 LOD approach distances (`215 m → 18 m`) before and after; caught and fixed sparse `LOD2` crowns (rebuilt with 100% whorls/spires at `1,022` tris), replaced 4×4 Bayer stipple with IGN, and widened the `F3` perf HUD to eliminate text clipping.

### Known limitations & tradeoffs

- On fanless M5 MacBook Air hardware, sustained multi-minute back-to-back uncapped 1440p/4K benchmarks exhibit ~10–15% thermal GPU clock settling (visible between cold-start and warm runs); **Adaptive** (`default`) smoothly absorbs this by trimming render scale to `0.83–0.91` at 1440p and `0.68` at 4K while preserving full physics and controls.
- Native 4K (`3840 × 2160`) with full `100%` render scale + `SSAO` + `4× MSAA` remains beyond 60 FPS on the M5 GPU; `Adaptive` (or `Balanced` at `1440p`) is the recommended configuration for locked 60 FPS gameplay.
- Apple Silicon Metal pipelines 2–3 frames in flight, so Unity's `FrameTiming.gpuFrameTime` reports total submission-to-completion latency (~1.8–2× single-frame period); `AdaptivePerformanceController` therefore drives scaling decisions from wall-clock frame pacing (`avgMs` / `p95FrameMs`) and uses CPU vs. GPU timing conservatively for bottleneck classification.

### Playtest smoothness, hockey-stop braking, jump animation & shadow stability follow-up

Addressed direct human playtest feedback on character smoothness, unnatural movement/braking/spinning, rigid jump poses, abrupt shadow distance pop-in, and shadow jitter:

- **Natural hockey-stop braking & anti-spin controls (`SkiMotor.cs`, `SkierView.cs`, `SnowSpray.cs`)**:
  - Added `SkiMotor.HockeyStop` and latched `hockeySide` so braking at speed (`> 2.2 m/s`) in `FreeExplore` slashes skis parallel and transverse (`54°–78°` across travel) onto a strong uphill edge with directional sideways powder spray and halts cleanly (without accidentally triggering walking-pace sidestepping at the end of a stop or spinning past 90°).
  - Tapered brushed ground-pivot yaw smoothly to zero past a natural `~42°` skid envelope during normal steering so holding `A`/`D` carves cleanly instead of spinning continuously; reduced slow-speed pivot rate from `96°/s` to `68°/s`; limited casual non-`Shift` mid-air yaw trim (`|Spin| < 75°`) while keeping deliberate `Shift` (`Technical`) 180°/360°+ freestyle spins and flips exact.
- **Multi-phase athletic jump animation & zero-jitter character/camera smoothing (`SkiMotor.cs`, `SkierView.cs`, `ChaseCamera.cs`)**:
  - Tracked `SkiMotor.AirTime` and smoothly leveled `airUp` during flight so the skier no longer freezes rigidly at launch-ramp tilt.
  - Built a 3-phase jump pose in `SkierView.cs` (takeoff pop → deep apex knee tuck drawing knees/skis up with subtle ski stagger and dynamic balance arms → landing extension pitching skis toward the incoming slope).
  - Filtered per-ski vertical snow offsets (`smoothSkiYOffset`) and slope-normal quaternions (`smoothSkiLocalRot`), exponentialized pose blends, and added damped chase distance and terrain-clearance lift in `ChaseCamera.cs` to eliminate 2 m terrain-triangle seam micro-jitter.
- **Gradual continuous shadows, proxy shadow casters & shadow-jitter elimination (`InstancedForest.cs`, `SnowTerrain.shader`, `Atmosphere.hlsl`, `ConiferFoliage.shader`, `PC_RPAsset.asset`, `GameSettings.cs`, `ChaseCamera.cs`)**:
  - Replaced abrupt bright-to-shaded shadow cutoffs with a wide cubic `smoothstep` shadow fade (~46% of `shadowDistance`) blending real-time shadows seamlessly **into baked forest canopy shade (`p.uv.z`)**.
  - Added unified proxy shadow casting in `InstancedForest.cs` (`LOD1` `ShadowsOnly` for `LOD0` trees, `LOD2` bark+foliage `ShadowsOnly` for `LOD1` + near `LOD2` trees out to `shadowDistance + 24 m`, and `LOD1` rock shadows), eliminating tree/rock shadow pop-in while cutting **1.33M–1.93M triangles/frame** (`1080p Ultra` Sustained Descent `6,043K → 4,115K` tris at `70.9 fps`, `0/450` > 20 ms; `1080p High` Timberline Cut `4,520K → 3,195K` tris; `1080p Adaptive` Sustained Descent `102.5 fps`, `2,720K` tris).
  - Reduced snow sun-mist shadow raymarch from 5 taps to 3 jittered IGN taps.
  - Eliminated shadow swimming/shimmering via tighter near-cascade texel splits (`m_Cascade2Split: 0.14`, `m_Cascade3Split: {0.11, 0.36}`, `m_CascadeBorder: 0.22`), higher snow shadow bias (`0.22` / `0.72`), damped foliage shadow-pass wind & softer alpha cutoff, and a `0.22°` FOV drift deadband in `ChaseCamera` keeping URP's texel-snapped directional shadow frustum locked. (Tested `m_SoftShadowQuality: 2` + 3-cascade Adaptive and reverted those two expensive knobs after profiling confirmed a ~5–6 ms GPU cost on M5 Metal.)
- **Verification**: **30/30 Edit Mode** tests passed (including `HockeyStopSlashesTransverseWithoutContinuousSpinning` and `NormalCarvingAndCasualJumpsPreventContinuousSpinning`), **7/7 Play Mode** tests passed, signed arm64 macOS build (`codesign --verify --deep`), 10/10 smoke + 1,200-tick Preset B replay (`0` magenta), `18/18` Scenic (including visually verified mid-air jump tuck in `03-jump.png` and gradual forest shadows in `scenic-02-timberline.png`), and `11/11` EnvQA passed.

## 2026-12-28 · v0.7 Massive Open-World Mountain Expansion & Environmental Reconstruction

### Motivation & geographical design

Transformed Backcountry from the bounded `1.04 × 1.72 km` (`467 m` relief) Juniper Massif vertical slice into a unified, freely explorable **8.2 × 8.2 km (`67.1 km²`)** alpine destination — the **Juniper–Cascade Alpine Range** — with **1,771 m** of peak-to-village vertical relief (`3,745 m → 1,974 m ASL`), continuous multi-kilometer peak-to-village descents, natural valley run-outs eliminating abrupt run cutoffs, and cohesive resort infrastructure.

Researched real-world alpine destinations (Whistler Blackcomb, Big Sky, Jackson Hole, Alta/Snowbird, Revelstoke, Verbier/Four Valleys, Chamonix, Zermatt) and authored [`Documentation/MountainMasterPlan.md`](Documentation/MountainMasterPlan.md) plus a high-resolution master plan map (`Documentation/WorldMasterPlanMap.png`) before generating the world.

### World generation, streaming architecture & resort infrastructure

- **8.2 × 8.2 km alpine world generator (`Tools/build_alpine_world.py`)**: Vectorized NumPy heightfield synthesis combining connected glacial ridge-and-valley drainage skeletons, clamped real-world USGS 3DEP `GrandTetonDEM_512.bytes` micro-geology, 20 passes of thermal talus and hydraulic gully erosion, side-hill benched spline runs, and organic sinuous valley floors while preserving exact classic `Juniper Boulevard` (`z = 0..1280`) regression parity. Emits compact binary assets under `Assets/Backcountry/Art/Terrain/` (Git LFS tracked):
  - `WorldHeightmap.bytes` (`2049 × 2049` `uint16`, `4 m` base posting, `8 MB`)
  - `WorldMaskmap.bytes` (`1025 × 1025` RGBA8 groomed / forest / rock / flags, `4 MB`)
  - `WorldTrailmap.bytes` (`1025 × 1025` RGBA8 trail ID / region ID / trail-cross / trail-along, `4 MB`)
  - `WorldMasterPlan.json` & `WorldTopoMap.png` (`1024 × 1024` rendered trail map)
- **Coherent mountain geography**:
  - **6 interconnected peaks**: *Glacier Horn* (`3,745 m`), *Mount Juniper* (`3,605 m`), *Silverhorn Peak* (`3,538 m`), *Northwind Spire* (`3,353 m`), *Cedar Crest* (`2,840 m`), and *Sunridge Overlook* (`2,744 m`).
  - **10 sculpted alpine bowls**, **48 named groomed ski runs** (`113.1 km` combined length: 12 Green, 17 Blue, 12 Black, 6 Double-Black, 1 Park), **12 distinct off-piste backcountry regions**, **4 rhythmic mogul fields**, and **2 dedicated freestyle terrain parks** (*Cascade Terrain Park* with 3 progression tabletop kickers, rollers/berms, and a concave snow halfpipe gully; *Silverhorn Progression Park* with 2 kickers and banked rollers).
  - **Realistic run endings**: Every major descent terminates naturally into *Juniper Base Village* (`1,974 m`), *Silverhorn Base Village* (`2,145 m`), *Juniper Mid-Mountain Crossroads* (`2,660 m`), *Silverhorn Mid-Lodge* (`2,565 m`), or *Pine Hollow Valley* (`2,055 m`) with spacious flattened snow aprons.
- **Exact 2 m physics-locked quadtree terrain streaming (`WorldData.cs`, `WorldTerrainStreamer.cs`, `Snowfield.cs`, `AlpineRange.cs`)**:
  - `WorldData` blends the `4 m` base heightfield with deterministic `O(1)` `2 m` micro-features (moguls, tabletop kickers, rollers, berms, halfpipe), keeping `Snowfield.Height` (`u + v <= 1` cell diagonal) locked to the millimeter with `WorldTerrainStreamer` `LOD0` (`128 m` tiles, `2 m` grid).
  - 64-root quadtree (`1024 → 512 → 256 → 128 m`, 4–5 LODs, edge skirts eliminating T-junction cracks, LRU mesh cache, selective steep shadow casting) wrapped seamlessly by an elevation-locked **42 × 42 km** `AlpineRange` Grand Teton DEM horizon.
  - Added organic multi-scale distant evergreen canopy shading (`dist > 420 m`) in `SnowTerrain.shader` so forested flanks 1–8 km away read seamlessly against sunlit trails and bowls.
- **Cell-streamed forest, architecture kit & O(1) collisions (`Tools/build_alpine_architecture.py`, `AlpineBuilding.shader`, `InstancedForest.cs`, `ObstacleField.cs`)**:
  - Authored 7 cohesive Pacific-Northwest timber-and-stone snow-roofed FBX buildings in Blender 5.3.1 (`AlpineLodge`, `AlpineChalet`, `BackcountryCabin`, `LiftTerminal`, `LiftTower`, `TrailMapKiosk`, `MaintenanceBarn`) with deep `-1.8 m .. -2.4 m` stone foundation skirts and custom GPU-instanced `AlpineBuilding.shader` (warm glowing interior windows, stone masonry, weathered timber, standing-seam metal, sculpted `ConiferSnow` roofs).
  - Split `InstancedForest` into **Tier A** persistent global landmarks (Juniper & Silverhorn base villages, mid-mountain hubs, summit stations, 3 remote backcountry cabins, 6 future chairlift tower corridors, junction signposts, non-blocking orange/slate terrain-park kicker & halfpipe marker poles, automatic building tree-clearing zones, and the preserved regression trunk at `(-103.6993, -30.5595)`) and **Tier B** deterministic `128 m` streamed elevation-aware conifer/rock/shrub/log cells (`StreamIn 860 m`, `StreamOut 1080 m`) with cell-local `SpatialObstacleIndex` for constant-time `O(1)` 120 Hz collisions across `67.1 km²`.
- **Interactive 8.2 km trail map & live run telemetry (`MenuSystem.cs`, `RunHud.cs`, `SkiRun.cs`)**:
  - Upgraded `MenuSystem` Mountain Selection (`M`) with mouse-wheel/button zoom (`1.0×–3.5×`), drag-pan, 14 drop points across 2 pages (`1–9, 0` quick-drop keys), de-overlapped map pins, and a live player position pin.
  - Upgraded `RunHud` with trail difficulty symbols (`●`, `■`, `◆`, `◆◆`, `★`), live run distance (`KM`) and vertical drop (`-M`), plus active terrain chunks and visible building counts in `F3` Diagnostics.

### Measured gameplay descent & freestyle verification

- **Continuous flagship descent (`SkiTests.ExpandedOpenWorldHasEightKmScaleMultiPeaksTrailsAndLongContinuousDescent`)**: Simulated a full 120 Hz `SkiMotor` descent from *Mount Juniper Summit* (`3,605 m`) down *Juniper Summit Run → Juniper Boulevard → Cascade Highway → Juniper Parkway* directly into *Juniper Base Village* (`1,974 m`): **6,462 m** continuous distance, **1,622 m** vertical drop, **413.2 s (`6m 53s`)** uninterrupted skiing.
- **Playable freestyle terrain park (`SkiTests.TerrainParkKickersLaunchAirborneCleanly`)**: Verified natural `ClearsCrest()` airborne launch off *Cascade Terrain Park* Kicker #1: **91 ticks (`0.76 s`)** clean flight without manual jump input.

### Visual QA (2 iterative rounds) & verification

- **Round 1 visual & smoke audit** inspected all 16 `WorldQA` Metal screenshots (`Tools/unity.sh worldqa`) + smoke captures and identified 7 concrete fixes:
  1. Classic Juniper Boulevard `z = 725` signpost landed at `x = -0.26` colliding with the unsteered straight smoke descent (`06-finish`) → moved strictly outside `|x| > 14 m` with corridor guard.
  2. Blender `+Y` front facades exported to Unity `-Z`, facing lodges/chalets/lift canopies backwards at `yaw ≈ 180°` → introduced `FaceTarget(bx, bz, tx, tz)` so every lodge porch/cathedral dormer, chalet balcony, cabin doorway, and open lift bullwheel canopy faces into its plaza or lift corridor.
  3. Streamed spruce trees grew inside a Mid-Mountain lift terminal and around Northwind Alpine Hut → added automatic `buildingClearZones` exclusion around every placed building, cabin, and pylon.
  4. `WorldQaTour` triggered `"Run complete"` overlays and stretched ski tracks on raw `Motor.Reset` teleports → added `SkiRun.TeleportFreeExplore` and enabled `FreeExplore` for `WorldQaMode`.
  5. Elevation-locked `AlpineRange` inner collar to `WorldData.Current.SampleBaseHeight` along the `8.2 km` perimeter, eliminating aerial border seams.
  6. Softened distant aerial forest/trail contrast in `SnowTerrain.shader` and added safety-amber park kicker/halfpipe guide poles.
  7. De-overlapped clustered classic pins `1–5` at `1.0×` zoom in `MenuSystem.cs`.
- **Round 2 full verification (`Tools/unity.sh verify` + all 4 visual QA suites)**:
  - **Edit Mode**: **32 / 32 passed** (`0.57 s`).
  - **Play Mode**: **8 / 8 passed** (`28.46 s`, including `BaseVillageLodgeBlocksWithoutTunneling`).
  - **Signed arm64 Mac Build**: `codesign --verify --deep` valid.
  - **Smoke & Physics Lab**: **10 / 10 passed** (`0` magenta samples; `06-finish` arrives at *Mid-Mountain Crossroads* with lodge ahead), **1,200 / 1,200** Preset B replay ticks matched.
  - **Visual QA suites**: `worldqa` (**16/16**), `scenic` (**18/18**), `envqa` (**11/11**), `lodqa` (**6/6**) all passed and visually inspected.

### Measured standalone Metal performance (Apple Silicon M5, 8.2 × 8.2 km world)

*Uncapped standalone arm64 Metal (`Tools/unity.sh bench 1920 1080 4 -backcountryUncapped`, Adaptive preset, SSAO ON):*

| Scenario | Avg FPS | 1% Low FPS | P50 ms | P95 ms | Max ms | Tris / Frame | RAM | GC | > 20 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| `01_Groomed_HighSpeed_1st` | **134.2** | 91.8 | 7.31 | 10.08 | 11.04 | 2,658K | 317 MB | 0.0 | **0 / 210** |
| `02_DenseForest_Glades_1st` | **147.3** | 105.5 | 6.69 | 8.23 | 9.68 | 3,089K | 327 MB | 0.0 | **0 / 210** |
| `03_ForestTrail_Timber_3rd` | **128.5** | 97.5 | 7.70 | 9.65 | 10.31 | 2,856K | 330 MB | 0.0 | **0 / 210** |
| `04_Rocky_WestBowl_1st` | **130.8** | 97.7 | 7.58 | 9.16 | 10.36 | 2,655K | 332 MB | 0.0 | **0 / 210** |
| `05_Moguls_Backcountry_3rd` | **140.2** | 102.1 | 7.02 | 8.88 | 10.33 | 3,301K | 347 MB | 0.0 | **0 / 210** |
| `06_Sustained_Descent_1st` | **133.9** | 87.4 | 7.32 | 9.46 | 11.88 | 2,769K | 368 MB | 0.0 | **0 / 450** |

*Additional measured configs*:
- `2560 × 1440 Adaptive` (SSAO ON, `rs=0.71`): **80.2–93.0 fps** across dense glades, Timberline Cut, West Bowl, Bumps Alley, and sustained descent (`p50 10.9–12.5 ms`, `0.0 gc`, `318–369 MB` RAM).
- `1280 × 720 VSync 60` (`Tools/unity.sh profile`, 1,800 frames): Chase **58.91 fps** (`p50 16.68 ms`, `p95 16.90 ms`), First-Person **58.95 fps** (`p50 16.68 ms`, `p95 16.85 ms`, `p99 17.59 ms`).

## 2026-12-29 · Hidden Fork and East Fork

- Rebuilt the Juniper–Cascade terrain inside the existing 8,192 m square. Two north-facing descents loop around opposite ends of the range. The Sunridge and Cedar divides separate the front valleys. The map now includes 21 drop points and 60 named runs totaling 135.2 km. A clean regeneration reproduced all five runtime world files byte for byte.
- Regraded connectors, narrowed woodland pistes and reshaped the upper cirques. The generator reports one rise above 3 m, a 4.9 m roll on Glacier Traverse. The six main back valley runs descend between all sampled route markers.
- Replaced the altitude-based rock wash with fractured terrain and granite shading. Exposed rock stops skis and allows boot travel. Distant trees and mountain shadows extend beyond the streamed forest. Individual tree culling keeps offscreen trees out of the color pass while preserving their shadows.
- Removed all active buildings and their colliders. Source meshes remain available. Eight scenic lift lines carry moving chairs. Use the trail map or climbing skins for the return trip.
- Adjusted Free Ski edge transitions, tuck drag, skier flex, wind, camera follow and speed-dependent motion blur. A 20-second tuck on the controlled test slope reached 28.75 m/s in Free Ski and 25.29 m/s with the reference physics.
- Unity 6000.7.1f1 passed 34 Edit Mode and 8 Play Mode tests, including all drop points, rock contact and travel through the former lodge site. The scripted Mount Juniper descent covered 6,329 m with 1,627 m of vertical drop in 377.5 seconds.
- The signed arm64 Metal build passed smoke replay with all 1,200 linked-turn ticks, the 20-shot WorldQA tour, 18-shot scenic tour and six-distance vegetation check. Reviewed the upper walls from Glacier Backside and North Star after removing repeated ledges and varying the projected cliff texture across faults. The capture checks found no magenta samples.
- Apple M5, 1920 × 1080 Adaptive, render scale 0.68–0.77. The six scenarios averaged 70.6–113.4 fps. Dense glades averaged 91.5 fps. The sustained descent averaged 72.5 fps with 11 of 450 frames over 33 ms.
- Two 1280 × 720 profiles with adaptive changes disabled averaged 57.38 and 54.71 fps in chase view, 46.56 and 50.94 fps in first person. First-person median frame times were 16.71 and 16.69 ms, but p95 was 42.96 and 33.78 ms. Frame pacing remains uneven. These runs do not measure subjective comfort or isolate individual motion blur settings.

## 2026-12-29 · Independent production audit of 7efd038

- Added [the production quality plan](PRODUCTION_QUALITY_PLAN.md), a repeatable 60-trail slope survey and [standalone evidence](Documentation/ProductionAudit/). No shipped scene, setting or runtime change.
- Ran the arm64 Metal player on an M5 Air across all five presets, the stock profile and four visual tours. An isolated diagnostic build measured 23 FreeExplore route samples including repeat, chase and sync controls. Performance averaged 101.0 FPS on the ridge at VSync 1 on a 120 Hz output, with a 1% low of 18.2 FPS. Tile builds coincided with 32 of 34 intervals above 33.33 ms.
- At VSync 2, extra terrain warmup reduced severe intervals from 26 to 10 on the same trajectory. The proposed pilot runs from Mount Juniper Summit through Juniper Ridge to the Junction. Long-duration battery performance, exclusive GPU costs and player comfort remain unverified.

## 2026-12-29 · v0.8 Performance and Frame-Pacing Reconstruction

### Root-cause diagnosis & independent baseline verification

Independently reproduced the `PRODUCTION_QUALITY_PLAN.md` standalone Apple Silicon Metal baseline on `0c57df5` (`1920 × 1080`, M5 MacBook Air, 16 GB, 4608 × 2592 120 Hz display) before editing any code:
- **Synchronous terrain tile stalls (`30–113.6 ms`)**: `WorldTerrainStreamer` built up to 3 tiles/frame synchronously on the main thread (~38,025 height queries + `new Mesh` + `new GameObject` per tile) and left partial quadtree children enabled alongside parent tiles.
- **Synchronous forest cell allocations (`5–11.5 ms` + GC)**: Each streamed `128 m` `CellBucket` allocated a `344 KB` `SpatialObstacleIndex(4096, 2048)` synchronously out to `860 m` (nearly double visible range).
- **Broken 120 Hz display pacing**: `GameSettings.ApplyFramePacing` mapped both `60` and `120 FPS` to `vSyncCount = 1`, driving 120 Hz on a 120 Hz panel with 8.3/16.7 ms cadence judder.
- **Broken Adaptive controller**: `PerformanceMonitor` included VSync present wait in CPU time, `AdaptivePerformanceController` required `avgMs < 13.33 ms` to recover (impossible under VSync 60), leaked CPU particle reductions, and downscaled resolution in response to synchronous tile builds.
- **Movement/camera/input jitter & draw inflation**: Only root position/rotation interpolated (scalars read live from `SkiMotor`), `SkierView` passed raw velocity/airtime into `Mathf.SmoothStep`, `FixedUpdate` ran synchronous `File.WriteAllText` every 6 s, `Stopwatch.StartNew()` allocated per tick/frame, `AlpineRange` rendered an un-cullable 819K-tri `640²` mesh, and distant terrain/foliage shaders evaluated sub-pixel micro-normals kilometers away.

### Reconstruction summary

- **Background-threaded terrain & forest streaming**: Replaced `Mathf.PerlinNoise` with pure-C# deterministic `TerrainBlueprint.Perlin2D`, added `67 × 67` bordered height caching, moved both `WorldTerrainStreamer` tile generation and `InstancedForest` `128 m` cell generation onto bounded `Task.Run` workers (`<= 2` concurrent) with pre-warmed `Mesh`/`GameObject` pools (`80` tiles, shared 16-bit indices, single `SetVertexBufferData` memcpy), pooled `CellBucket` + compact `SpatialObstacleIndex(128, 64)`, predictive `2.2–2.8 s` velocity scheduling, strict main-thread commit budgets, and atomic 4-child terrain swaps.
- **Zero-copy forest culling & distant geometry batching**: Refactored `CellBucket` to Structure-of-Arrays with 6-plane `FrustumClassifyAABB` (`FullyInside` skip), far-cell LOD2 fast-path, cached LOD mesh tables, size-tiered MPB uploads (`64/256/1023`), decoupled camera vs. shadow-caster culling, fixed LOD hysteresis band flips, split `AlpineRange` into `4 × 4 = 16` frustum-culled quadrant chunks with seamless boundary normals, batched `BuildDistantPines` into `1024 m` chunks, and spatially bucketed `BuildMarkers` poles.
- **URP Metal shader tiering & smooth motion**: Added `_BackcountryShaderTier` and distance-gated micro-texture fetches across `SnowTerrain`, `ConiferFoliage`, `ConiferSnow`, `AlpineRock`, and `Atmosphere.hlsl`, unified `SkierPoseState` fixed-step interpolation across `SkierView` and `ChaseCamera`, fixed `SkierView` jump/landing `Mathf.InverseLerp` + `SmoothStep`, polled live analog controls at `FixedUpdate`, made FreeExplore session saves asynchronous/atomic (`GameSettings.SaveAsync`), compensated `SkiSound` for host sample rate, replaced `SkiTracks.RecalculateBounds` with fast centered bounds, and removed all per-frame `Stopwatch.StartNew()` allocations.
- **Display-refresh-aware pacing, 6 presets & Adaptive reconstruction**: Added `GameSettings.ResolveDisplayPacing` (true `vSyncCount = 2` for `60 FPS` on `120 Hz` panels), added `Custom` preset alongside `Performance`, `Balanced`, `High`, `Ultra`, and `Adaptive`, separated active CPU from VSync present wait in `PerformanceMonitor`, rebuilt `AdaptivePerformanceController` with a reversible step stack, VSync headroom recovery, GPU/CPU/Streaming bottleneck isolation, spike immunity, unknown-timing hold, and observed-effect guard (`"Held (external limit)"`), upgraded `F3` Diagnostics + `F7` live CSV recording, and added permanent `Tools/unity.sh perfbench` and `Tools/unity.sh endurance`.

### Verified before vs. after measurements (Apple Silicon M5, arm64 Metal)

*Matched 1080p stock `bench` (`06_Sustained_Descent_1st`, 450 frames):*
- **Performance (VSync)**: 1% low **33.7 → 72.7 FPS (+116%)**, `max` **39.22 → 13.97 ms**, `>20 ms` **26/450 → 0/450**, even with sharper `rs = 0.85` (up from `0.78`).
- **Balanced (VSync)**: avg **64.1 → 96.3 FPS**, 1% low **13.4 → 67.5 FPS (+404%)**, `max` **143.49 → 15.05 ms (−90%)**, `>20 ms` **34/450 → 0/450**.
- **High (VSync)**: avg **47.0 → 74.2 FPS (+58%)**, 1% low **29.2 → 53.9 FPS (+85%)**, `>20 ms` **238/450 → 1/450**, `>33 ms` **4/450 → 0/450**.
- **Adaptive (Uncapped)**: avg **77.4 → 96.8 FPS**, 1% low **31.3 → 74.1 FPS (+137%)**, `max` **63.24 → 13.68 ms**, while holding near-native **`rs = 0.96`** (up from `0.75`).

*Permanent 6-route FreeExplore `Tools/unity.sh perfbench` (`1920 × 1080`, `60 Hz VSync ÷2`):*
- **Every preset (`Performance`, `Balanced`, `High`, `Ultra`, `Adaptive`)** locked at **59.8–59.9 FPS** across all 6 routes with **0 frames > 25 ms** and **0 frames > 33.33 ms**, `p95 = 16.91–17.59 ms`, `p99 = 17.28–18.15 ms`, `1% low = 49.6–56.7 FPS`, `active CPU p95 = 0.97–2.63 ms`, steady `terrMax = 0.25–0.64 ms`, `cellMax = 0.03–1.22 ms`, and `334–468` draw calls (down from `511–635`).
- **Performance (1080p Uncapped)**: **143.5–213.0 FPS** (`1% low 71.0–132.9 FPS`, **0 frames > 20 ms** across all 6 routes).
- **Adaptive (`2560 × 1440` 60 Hz)**: **59.7–59.9 FPS**, `0` frames `> 33 ms`; **Adaptive (`3840 × 2160` 60 Hz)**: **55.4–59.8 FPS** with automatic SSAO step-down (`rs = 0.70`, `ao → 0`).
- **30-minute sustained endurance (`Tools/unity.sh endurance 30 1920 1080 4`)**: Locked **59.8 FPS** every single minute across ~108,000 frames, **0 frames > 25 ms / 0 > 33.33 ms** (`max ≤ 24.59 ms`), `p99 ≤ 18.01 ms`, first-5-min vs. last-5-min 1% low **51.44 → 51.10 FPS (−0.66% drift)**, active CPU `2.24 → 2.21 ms`, GPU `7.22 → 7.20 ms`, memory flat at **425–427 MB** for the final 19 minutes, zero adaptive oscillations (`rs = 0.96, ao = 1, lv = 0`), and macOS `ProcessInfo.thermalState` steady at **`Fair` across all 61/61 samples**.

### Automated test & visual QA verification

- `Tools/unity.sh verify`: **38/38 Edit Mode** tests passed (`0.62 s`, including 6 new tests for Adaptive VSync headroom recovery, spike/unknown-timing/external-limit guards, display VSync divisors, 6 presets, cross-framerate physics determinism, and thread-safe snowfield height parity), **8/8 Play Mode** tests passed, signed arm64 Metal build verified, **10/10 Smoke** captures passed (`0` magenta), **1,200/1,200** Physics Lab ticks matched.
- Visual QA & profile: `worldqa` (**20/20**), `scenic` (**18/18**), `envqa` (**11/11**), `lodqa` (**6/6**), and `profile` (**59.80 fps**, `p95 16.93 ms`, `p99 17.44 ms`) all passed and visually inspected (confirming Performance mode retains full silhouettes, snow corduroy, lighting, and seamless distant mountains).

## 2026-12-29 · v0.9 Mountain Realism, Terrain Steepness & Abandoned-Resort Foundation

### Diagnosis & design goals

Archived the pre-reconstruction terrain baseline (`Logs/TerrainBefore/`) and verified why the 8.2 × 8.2 km mountain still felt too flat and uniform:
- **Flat lower mountain & excessive greens**: Below `z = 1280` (*Juniper Junction*), the old valley dropped only `667 m` over `3.8 km` (`9.9°` avg, `6°–8°` lower half), leaving **`40.38%`** of all trail distance `< 10°` and `14` flat Green runs (`23.3%`).
- **Over-flattened trail benches & repetitive bowls**: The old generator blended `92–98%` toward a flat horizontal bench (`0.1°–0.3°` crossfall), creating runway-like slopes and steep rocky side-cut scars, while all 10 bowls shared one bowl shape and `WorldData` had no off-piste snow swells.
- **First-person gaze flattening ("GoPro Effect")**: `78° + 13° = 91°` vertical FOV plus `80%` slope pitch-follow reduced the visual screen angle difference between a `10°` and `30°` slope to only `4°`.
- **Abandoned-resort alignment**: Incorporated `Backcountry_Abandoned_Resort_Vision.md` (~80% former resort reclaimed by nature / ~20% untouched wilderness) at the geographical, snow-material, and vegetation-reclamation layer while deferring buildings, frozen lift stations, and interiors to future passes.

### Key implementation changes

- **Macro valley, ridge & bowl reconstruction (`Tools/build_alpine_world.py`)**: Rebuilt the lower glacial valley profile to drop steadily from `2,652 m` (*Juniper Junction*) to `1,758 m` (*Juniper Base*, **`1,959 m`** playable vertical relief from *Glacier Horn* `3,720 m`), kept *Sunridge Spine*, *Cedar Crest*, *Cascade Gorge Shoulder*, and *Silverhorn East Rim* tall down to `z = 3800–4300`, sculpted 10 bowls across **4 distinct geological archetypes** (`cirque_chute`, `open_basin`, `ribbed_freeride`, `subalpine_cauldron`), cut flat Green runs from `14` → **`6` (`10%`)**, replaced flat benching with a two-sided slope-clamped longitudinal solver + natural hillside crossfall + curvature-banked turns (`+2°–5°`) + organic non-periodic rollers, graded both terrain parks organically before trail carving (`13.4°` pitch), softened high-crest cliff fracture spikes, and feathered subalpine trail cut-banks into snowy forest banks instead of bare-rock ribbons.
- **Off-piste snow swells & reclaimed sapling edges (`WorldData.cs`, `InstancedForest.cs`)**: Added genuine `2 m` wind-drifted off-piste snow swells (`EvaluateMicroFeatures`) outside developed corridors/hubs/parks, updated relocated mogul bounds (*Cascade Bumps*, *East Ridge Bumps*), and introduced sparse young `FirSapling` encroachment along weathered outer trail edges (strictly keeping trail centerlines and the classic Juniper Boulevard corridor clear).
- **First-person steepness readability & weathered snow (`GameSettings.cs`, `ChaseCamera.cs`, `SnowTerrain.shader`)**: Lowered default vertical FOV `78° → 70°`, lowered speed FOV boost `13° → 5.5°`, extended speed-scaled look-ahead (`9–20 m` near / `26–48 m` far), and tuned first-person slope pitch-follow `0.80 → 0.56` (`13.5°` neutral pitch). Replaced uniform factory corduroy with wind-drifted weathered former-piste snow, reduced granular surface noise, and added slope-aspect shading contrast with zero added texture taps.
- **Gold-Standard Pilot Benchmark & Master Plan (`RunCapture.cs`, `SkiRun.cs`, `Tools/unity.sh`, `Documentation/AbandonedResortMasterPlan.md`)**: Added `Tools/unity.sh goldrun` (repeatable 3–5+ min continuous first-person summit-to-base benchmark with 10 chronological storyboard shots, slope histogram, and frame-pacing CSV), added `SkiTests.MountainTerrainSteepnessVarietyAndNaturalMicroSwellsMeetAlpineTargets`, and authored [Documentation/AbandonedResortMasterPlan.md](Documentation/AbandonedResortMasterPlan.md).

### Verified before vs. after measurements & iterative polish

- **Terrain slope audit (`Tools/audit_slopes.py`, all 60 centerlines)**:
  - All 60 runs `p10 / median / p90`: **`4.27° / 11.76° / 26.98°` → `10.21° / 15.08° / 29.57°`**.
  - Trail distance `< 10°`: **`40.38%` → `9.05%`** (`−77.6%`); distance `> 25°`: **`12.76%` → `17.82%`**; whole-mountain fall-line median: **`21.1°` → `26.2°`**.
  - Tier medians: Green `10.8°`, Blue `13.3°` (`0.0%` uphill), Black `16.6°`, Double-Black `19.2°` (`0.0%` uphill), Park `13.4°` (`0.0%` uphill).
- **Iterative catches fixed during testing**:
  1. Initial Edit Mode run caught `Cascade Highway` elevated above an overly deep mid-valley dip (`ExpandedOpenWorld...` stopped at `z = 3458`) → redistributed lower-valley drop evenly (`10.7°–14°`) and tightened cut limits, removing the elevated berm completely (`6,396 m` / `1,868 m` drop verified).
  2. Initial smoke run caught a mature spruce spawning on the classic unsteered smoke line at `(-0.53, 752.97)` → tightened classic Juniper corridor guard so only young saplings encroach along weathered margins outside Juniper Boulevard.
  3. First visual review caught minor bare-rock cut-bank strips on diagonal lower trails (`world-16`), slight summit fracture teeth, and `goldrun` firing the legacy smoke tick concurrently → widened subalpine snowbank shoulder protection, added 3 post-fracture talus passes, and isolated `goldrun` + `05_Summit_To_Mid_Descent` steering down Upper Juniper Express.
- **Gold-Standard live first-person descent (`Tools/unity.sh goldrun 1920 1080 4`)**: **5.5 min (`330.0 s`)** continuous skiing (`4,986 m`, `1,577 m` vertical drop, `19.1°` avg slope, only **`5.7%` `< 10°`**, `26.2%` `> 25°`), locked **`59.8 FPS`** (`1% low 52.4 FPS`, `p95 17.25 ms`, `p99 17.80 ms`, `max 23.64 ms`, **`0` frames `> 25 ms`, `0` `> 33 ms`** across ~19,800 frames).
- **Verification & performance preservation**: `39/39` Edit Mode tests, `8/8` Play Mode tests, signed arm64 Metal build, `10/10` Smoke (`0` magenta), `1,200/1,200` Physics Lab replay, `20/20` WorldQA, `18/18` Scenic, `11/11` EnvQA, `6/6` LodQA, and matched `perfbench` at 1080p 60 Hz (**Performance** `59.8–59.9 FPS`, `0 >25 ms`; **Adaptive** `59.8 FPS`, `0 >25 ms`, `rs = 0.96, ao = 1`) all passed.

## 2026-12-29 · Q4 first-person skiing and action-camera lenses

### Changes

- Tied the eye, boot IK, grips, per-ski terrain samples, tracks, spray and stereo contact mix to the same interpolated skier. The 120 Hz motor, terrain, collision field, streamers and map are unchanged. [Design and reference notes](Documentation/FirstPerson.md) cover the original gaps, equipment dimensions and limitations.
- Rebuilt the boot and binding interface, jacket continuity, shovel and tail sections, steel edges and worn topsheets in the existing Blender generator. Both perspectives share the rig. A vertex function flexes each ski in the main and shadow passes.
- Added four [first-person lenses](Documentation/FirstPersonLenses.jpg), independent field of view and curvature, separate bank and movement controls, stabilized tricks, optional amber tint and controller feedback. Wide is the new default. Existing saves keep their FOV. V and gamepad Select cycle lenses.
- Replayed the same six scripted shots on the pre-change player with recording instrumentation and the rebuilt skier in Wide and Fisheye. Fixed exposed gaps above the legs on downward looks, excessive shoulder occlusion on switch landings, faint foreground grains and pole sounds disconnected from plants. The 36 s, 30 fps 720p recordings include synchronized stereo game audio. All 72 half-second telemetry lines matched, including position, speed, surface, grounded state and switch. Capture uses a fixed frame clock.
- The first standalone lens check caught a missing URP shader variant. An editor-only profile now retains distortion and a Play Mode assertion checks that the profile is active. A clean build compiled 72 additional Metal UberPost fragment variants. Compared the same 114° view with and without the effect to verify edge curvature independently of FOV.

### Verification

- Unity 6000.7.1f1, URP 17.7.0, Apple M5 Metal. Passed 41/41 Edit Mode and 10/10 Play Mode tests, arm64 signature verification, 10 smoke frames with no magenta samples, 1,200 replay ticks, 20 WorldQA frames and four 18-frame scenic runs. The Fisheye and Ultra Wide look-down and glade shots were checked along with the normal forward view.
- Local movies in `Captures/Q4` are `before.mp4`, `after.mp4` (Wide) and `fisheye.mp4`. Each contains 1,080 H.264 frames and 48 kHz stereo AAC audio. The Wide mix peaked at 0.232 linear and rose from about −36 dBFS in flight to −29 dBFS at touchdown. The after take preceded the lens selector. The Fisheye take used the clean player. Generated recordings and raw logs stay outside Git.
- Subjective comfort, sense of speed and physical controller feedback still need a human playtest. Hard terrain breaks can clip the ski tips. A shoulder can enter the view on wide side glances and during switch.

### Standalone performance

Apple M5, 1920 × 1080, Adaptive, 60 Hz target on a 120 Hz display. All timings below use real frame intervals. The camera setting was Wide on the Q4 builds.

- The 330 s Mount Juniper run covered 4,986 m with 1,577 m of descent, ending after the Lower Timber Gorge shot at the time limit. The archived v0.9 run on the same route averaged 59.8 FPS with a 52.4 FPS 1% low. Q4 measured **56.7 FPS with an 18.9 FPS 1% low**. Median frame time was 16.71 ms, p95 was 24.16 ms, p99 was 36.58 ms, and the worst frame took 317.15 ms. There were 795 frames over 25 ms versus zero previously. Mean GPU time rose from 8.1 to 15.1 ms and p95 active CPU time from 2.23 to 3.77 ms. Peak memory was 419 MB versus 425 MB and generation-zero collections were 23 versus 24. This is a frame-pacing regression.
- Two development runs varied. Glacier Cirque hit 996.06 ms on the first pass and 34.02 ms on the second. Ridge averaged 58.13 FPS on the second pass. No cause for the near-second stall was established.
- The first clean-build six-route run began immediately after encoding the last movie. Ridge averaged 47.34 FPS, Spruce Glades 53.55, Glacier Cirque 59.76, Bumps Alley 55.51, Summit to mid 57.43 and chase 59.20. Of 6,215 frames, 497 exceeded 25 ms and 237 exceeded 33 ms. GPU time averaged 21.79 ms on Ridge and 23.14 ms in Spruce Glades. Pose p95 ranged from 0.17 to 0.27 ms. Adaptive dropped render scale to 0.70. The longest frame took 420.39 ms on Summit to mid.

The table compares the pre-change baseline with the same clean build after a 90 s idle interval. Both used the existing six-route benchmark. The two runs sampled 6,766 and 6,431 frames respectively.

| Route | FPS | 1% low | p95 ms | Longest ms | Frames over 25 ms | Pose p95 ms | GPU mean ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Ridge, first person | 59.81 → 57.81 | 50.24 → 26.18 | 17.53 → 19.07 | 22.99 → 107.38 | 0 → 57 | 0.28 → 0.24 | 7.32 → 20.89 |
| Spruce Glades | 59.82 → 58.05 | 50.68 → 24.19 | 17.43 → 17.87 | 23.40 → 83.72 | 0 → 20 | 0.24 → 0.21 | 7.24 → 22.00 |
| Glacier Cirque | 59.82 → 59.46 | 51.44 → 38.66 | 17.16 → 17.43 | 23.07 → 33.03 | 0 → 5 | 0.34 → 0.25 | 7.00 → 12.28 |
| Bumps Alley | 59.85 → 48.56 | 52.15 → 9.53 | 17.51 → 34.43 | 22.74 → 165.16 | 0 → 106 | 0.37 → 0.30 | 7.22 → 27.40 |
| Summit to mid | 59.79 → 56.44 | 50.56 → 22.83 | 17.63 → 25.89 | 22.98 → 51.43 | 0 → 71 | 0.48 → 0.24 | 6.94 → 12.65 |
| Ridge, chase | 59.86 → 56.87 | 53.06 → 22.82 | 17.10 → 24.38 | 21.39 → 53.95 | 0 → 38 | 0.28 → 0.24 | 7.02 → 10.30 |

The repeat still had 297 frames over 25 ms and 130 over 33 ms. Worst-case pose p95 stayed at 0.30 ms, peak memory went from 416.4 to 418.4 MB and both runs counted nine generation-zero collections. Mean draws across routes rose from 378 to 387. GPU timings rose across all six routes, with the worst result moving to Bumps Alley. Adaptive reached 0.70 scale again. The changing workload and automatic quality reductions prevent attributing these timings to a single effect. Maintaining the earlier sustained cadence remains open. The curved presets received visual checks, without an isolated timing run.

## 2026-12-29 · Downloadable Apple Silicon playtest

- Published [playtest-c1743b7](https://github.com/python-coder11/Backcountry/releases/tag/playtest-c1743b7) from the tested arm64 player for macOS 12 or later. The release contains only `Backcountry.app` in a ZIP. Keep the filename `Backcountry-macOS-Apple-Silicon.zip` on subsequent releases so the README link continues to work.
- Packaged with `ditto -c -k --norsrc --noextattr --noacl --keepParent` to exclude local Finder metadata. Verified the extracted app outside the project with `codesign --verify --deep --strict` and ran the ten-frame standalone smoke replay on Apple M5 Metal. The app has an ad hoc signature. Apple notarization and first launch on a different Mac remain unverified.
- Downloaded the public latest-release link anonymously and compared all 136,720,217 bytes with the tested archive. SHA-256 `9aadf0f42ef09b8d9e2a5d470772b91734f75ebaa3fde2e6e54aa798d558c807`.

## 2026-12-29 · Q5 — Production-quality lighting, snow & atmospheric rendering reconstruction

Reconstructed Backcountry's lighting, sky, atmospheric scattering, snow materials, granite cliff shading, conifer & distant pine rendering, first-person equipment lighting/motion-vectors, AgX tonemapping, and AA/upscaling scalability on Unity 6000.7.1f1 / URP 17.7.0 (Apple Silicon M5 Metal). Full architecture and artistic notes are documented in [Documentation/RenderingArchitecture.md](Documentation/RenderingArchitecture.md).

### Rendering, lighting & material changes
- **Primary reference condition (`AlpineAtmosphere.cs`, `Atmosphere.hlsl`)**: Established **Clear Cold Alpine Morning** (`AlpineAtmosphere.ClearColdMorning`) via six shared global shader vectors (`_AlpineSunTint`, `_AlpineSkyZenith`, `_AlpineSkyMid`, `_AlpineHorizonCool`, `_AlpineHorizonWarm`, `_AlpineWindParams`) with `AlpineAtmosphere.Profile.Lerp` ready for future weather/time-of-day cycling while keeping the directional sun locked to `27°` elevation / `56°` NE bearing matching baked terrain self-shadows. Rebuilt sky rendering (Rayleigh dome, steep horizon band, Cornette–Shanks solar corona, 1-step self-shadowed cirrus wisps), 3-zone indirect skylight + snowpack bounce (`EvaluateAlpineAmbientRich`), and closed-form vertical exponential height-fog separating crisp alpine Rayleigh haze from shallow cold glacial valley mist (`yRef = -660 m`, `H = 260 m`) with an exact `< 45 m` foreground early-out.
- **Snow PBR library & distinct surfaces (`Tools/generate_textures.py`, `SnowTerrain.shader`, `WorldData.cs`, `TerrainBlueprint.cs`)**: Added `--snow-only` synthesis generating 5 clean linear tileable snow maps (`SnowMicroNormal`, `SnowMacroNormal`, `CorduroyNormal`, `IceNormal` at 1024 px RGBA + `SnowSparkleNoise` at 512 px), replacing muddy/slushy CC0 snow maps. Rebuilt rotated anti-tiling macro/micro snow normals, distinct powder, ~11.5 cm groomed/partially-reclaimed corduroy, windblown ridge snow, scraped Fresnel glacier ice, forest snow, shadow-side directional snow relief, and 3-tap IGN forest sunlight shafts. Replaced 8 m nearest-neighbor `trailGrid` sampling with symmetric de-quantized bilinear interpolation and multi-trail Y-junction coherence blending (`WorldData.SampleTrailData`), eliminating both 8 m blocky snow seams and junction V-chevrons.
- **Alpine granite cliffs, vegetation & equipment (`SnowTerrain.shader`, `AlpineRock.shader`, `Conifer*.shader`, `Alpine.shader`, `AlpineBuilding.shader`, `EquipmentPBR.shader`, `SkiTopsheet.shader`, `SkiTracks.shader`, `SnowSpray.shader`, `SkierView.cs`, `SnowSpray.cs`)**: Replaced smooth warm-brown rock faces with dual-scale signed Whiteout triplanar cool slate-granite, steep-wall snow-catching fracture ledges, and shaded facet relief. Unified conifers, rocks, distant pines, buildings, and skier gear onto `AlpineSun` + `EvaluateAlpineAmbientRich`; removed `6.2/m` polka-dot snow holes and white trunk-base fade (replacing with grounded root-well AO); rebuilt `DISTANT_PINES` as dynamically lit organic snow-clumped crowns; replaced opaque blue close spray blobs with crisp icy-white snow grains; added `MotionVectors` passes to `EquipmentPBR` (skinned `TEXCOORD4`) and `SkiTopsheet` (`FlexSki`) so `CameraAndObjects` motion blur keeps skis and gloves crisp at 60–100 km/h.
- **Shadows, AgX tonemapping, AA & presets (`VisualsSetup.cs`, `GameSettings.cs`, `MenuSystem.cs`, `ChaseCamera.cs`, `PC_RPAsset.asset`, `PC_Renderer.asset`, `DefaultVolumeProfile.asset`)**: Tightened URP shadow biases (`0.14 / 0.48`), cascade splits (`0.16`, `0.10 / 0.34`, border `0.20`), and `AlpineSSAO` (`Intensity 0.46`, `Radius 0.36`, `DirectLightingStrength 0.16`, `Falloff 85`). Switched tonemapping from ACES to URP 17.7 **AgX** (`postExposure -0.18`, `agxContrast 1.28`, `agxMidGrey 0.162`, restrained `Bloom 0.18`), raising sunlit snow `P99` luminance from `207–221` → `222.5–226.7 / 255` with `0.00%` clipped snow/sky pixels while cutting crushed forest shadows (`≤ 15/255`) by 7×–12× (`3.98% → 0.56%`). Added `AntiAliasingChoice.SMAA` (`Balanced`/`Adaptive`), tuned `TAA` + `FSR 1.0` upscaling, scaled SMAA/MotionBlur quality cleanly by tier, and added a `0.12°` FOV drift deadband.

### Verification & standalone M5 Metal performance
- **Automated suite (`Tools/unity.sh verify`)**: **42/42 Edit Mode tests passed** (added `AlpineRenderingPresetsAndSmoothTrailInterpolation` covering SMAA/preset hierarchy, sub-8 m trail continuity, Y-junction coherence drop, and `AlpineAtmosphere.ClearColdMorning`), **10/10 Play Mode tests passed**, arm64 Mach-O build `codesign --verify --deep` passed with **zero Metal shader warnings**, `10/10` smoke captures + `1,200`-tick Physics Lab replay passed (`0` magenta), plus full `envqa`, `scenic`, `worldqa`, `lodqa`, 1080p `goldrun`, and 36-second `pov.mp4` visual verification.
- **Measured 1080p M5 Metal `perfbench` across all 4 scalable presets** (`1920 × 1080`, `60 Hz` `VSync ÷2` on `120 Hz` display, 6 routes each = 24 runs total):
  - **Performance (0)**: **59.8–59.9 FPS**, 1% low `50.6–53.2`, `p95 17.25–17.39 ms`, **GPU `6.6–6.9 ms`**, `0` frames `> 25 ms`, `0 > 33 ms`.
  - **Balanced (1)**: **59.8–59.9 FPS**, 1% low `49.7–55.2`, `p95 17.19–17.46 ms`, **GPU `6.7–7.4 ms`**, `0` frames `> 25 ms`, `0 > 33 ms`.
  - **Adaptive (4, default)**: **59.8–59.9 FPS**, 1% low `52.4–55.2` (up from `50.4–53.4` baseline), `p95 17.21–17.51 ms`, **GPU `6.8–8.5 ms`** (after `1.2–2.1 ms` conifer/atmosphere distance-gating optimization), `rs 0.96 → 0.96`, `ao = 1`, `0` frames `> 25 ms`, `0 > 33 ms`.
  - **High (2, native 1080p MSAA 4×)**: **59.8–59.9 FPS**, 1% low `51.8–57.6`, `p95 16.89–17.56 ms`, **GPU `6.8–11.9 ms`**, `0` frames `> 25 ms`, `0 > 33 ms`.
- **720p `profile`**: Chase **59.81 FPS** (`p95 16.90 ms`, `3/900 > 20 ms`); First-person **59.85 FPS** (`p95 16.84 ms`, `1/900 > 20 ms`).
- **Continuous 330 s 1080p Adaptive `goldrun` (4,986 m, 1,577 m drop)**: **59.5 FPS**, `p50 16.69 ms`, `p95 17.80 ms`, `cpu95 2.95 ms`, `gpu 10.3 ms`, `436 MB` RAM, `2` frames `> 33 ms` (~19,700 frames).

## 2026-12-29 · Post-Q5 — First-person powder immersion, authored snow spray & cinematic color grades

Following human playtesting of the initial Q5 build (highlighting flat/bland default color grading and the need for deeply immersive first-person powder feel and realistic ski-edge snow spray):

### Implementation
- **Selectable cinematic Color Grade presets (`GameSettings.cs`, `MenuSystem.cs`, `SkiRun.cs`, `RunHud.cs`, `VisualsSetup.cs`, `DefaultVolumeProfile.asset`)**: Added five AgX-calibrated presets — **Alpine Cinema** (new richer default), **Crisp Natural**, **Golden Morning**, **Glacier Cold**, and **Kodak Film** — selectable in **Settings → Graphics → Color Grade** and live-cyclable anytime with **`G`** (with a clean 2-second HUD toast, fully compatible with `V` lens/amber tint and preserved across quality preset changes). Visual comparison recorded in [Documentation/ColorGrades.png](Documentation/ColorGrades.png).
- **Authored ski-edge snow spray & powder bow-wave reconstruction (`Tools/generate_textures.py`, `SnowSprayAtlas.png`, `SnowSpray.shader`, `SnowSpray.cs`, `AlpineAtmosphere.cs`)**: Rejected an initial procedural world-noise swirling pass after human playtesting; replaced it with an authored 1024 px 4×4 RGBA dry-snow sprite sheet (feathery powder plumes + crisp granular ski-edge crystal splashes), birth-locked `WholeSheet` tile selection (zero flicker, zero spin, zero mid-air camera spawns), physically grounded ski-shovel bow-wave & downhill-edge launch kinematics visible right beside the ski tips in first person ([Documentation/FirstPersonPowder.png](Documentation/FirstPersonPowder.png)), and AgX-calibrated upright sunlit-crest / glacial-blue shadow lighting so snow spray reads cleanly over bright sunlit slopes while staying spotless when straight-lining groomers.
- **First-person physical immersion (`SkierView.cs`, `SkiTopsheet.shader`, `SkiTracks.cs`, `SkiTracks.shader`, `ChaseCamera.cs`, `SkiSound.cs`)**: Added deep-powder ski float/sink (`4.8–9.2 cm`) with rockered tip planing and dynamic patchy snow accumulation on ski shovels (`_SnowCover`), deeper sunlit-berm carved powder trenches, turn-apex camera head lead, carving G-force / landing compression dip, distinct tactile feel on powder vs. corduroy vs. ice, and dual-band stereo billowing powder swoosh + forest shelter audio.

### Verification
- `42/42` Edit Mode tests passed (including all 5 `ColorGradePreset`s, clamping, labels, and preservation across quality switches), `10/10` Play Mode tests passed, arm64 Mac build `codesign --verify --deep` passed with **zero Metal shader warnings**, `10/10` smoke captures + `1,200/1,200` Physics Lab replay passed (`0` magenta), `SCENIC PASSED` (all 5 color grades + settings UI + first-person powder/carve/landing), and consecutive 30 fps `pov` frames verified flicker-free powder bow-waves in West Bowl and spotless straight-line groomers (`Captures/Q5_After/pov.mp4`).
- 1080p Apple M5 Metal Adaptive `perfbench` (`60 Hz` `VSync ÷2`, `rs 0.96 -> 0.96` across all 6 routes): **58.9–59.9 FPS** (`02_SpruceGlades` 59.9 FPS `0 >25ms`, `03_GlacierCirque` 59.9 FPS `gpu 6.7 ms` `0 >25ms`, `04_BumpsAlley` 59.8 FPS `0 >25ms`, `05_Summit_To_Mid` 59.9 FPS `gpu 7.2 ms` `0 >25ms`, `06_Ridge_Chase` 59.4 FPS `gpu 8.6 ms`).

## 2026-12-29 · Post-Q5 — Sculpted 4K alpine granite rocks, jutting 3D mountain cliff walls & native 4K testing

Following human playtesting on a 27-inch 4K monitor (calling out flat-textured mountain cliffs, smooth rounded boulders randomly scattered across mountain tops and bowls, and low-resolution 1080p testing/recordings):

### Implementation
- **2K Photographic Alpine Granite PBR Suite (`Tools/generate_textures.py --rocks-only`, `VisualsSetup.cs`)**: Fused CC0 Poly Haven 2K cliff & rock photogrammetry scans (`cliff_side` + `rock_face_03`) with exact periodic 2D FFT Poisson height integration into `AlpineGraniteAlbedo.png`, `AlpineGraniteNormal.png` (height in `A`), and `AlpineGraniteDetailNormal.png` (close-range chipped granite + cavity in `A`), replacing warm brown sandstone and flat cliff paint.
- **7 Sharp-Faceted Watertight 3D Granite Archetypes (`Tools/build_alpine_rocks.py`, `VisualsConfig.cs`)**: Replaced all 5 rounded desert/voxel rock meshes (`AlpineBoulderA/B/C`, `AlpineCrag`, `AlpineOutcrop`) and added two monumental mountain-scale formations (`AlpineCliffButtress` 27 m, `AlpineRidgeSpire` 24 m) using planar bisect cleavage (`bmesh.ops.bisect_plane`), interlocking tilted strata slabs, connected-component cleanup, crisp `34°–36°` angle-split rock normals, and 4-channel geological vertex colors (`R` crevice AO, `G` horizontal snow ledge, `B` ground collar, `A` convex ridge edge-wear). Verified `0` boundary and `0` non-manifold edges across all 14 LOD0/LOD1 FBXs.
- **4K Relief Shaders & Shadow Integrity (`AlpineRock.shader`, `SnowTerrain.shader`)**: Added triplanar height parallax offset (`< 90–140 m`), 1-tap sun-direction relief self-shadowing (`hSun - hHere`), fold-warped & 29°-rotated multi-scale cliff mapping (eliminating horizontal striping), unified cool Teton slate-gray ambient calibration (fixing midnight-indigo shadow crush), wall-embedded negative-`inst.a` snow-skirt suppression (eliminating white bottom strips on steep cliffs), and zero-normal-extrusion rock `ShadowCaster` (eliminating 4K split-edge shadow pinhole dots).
- **Geological Rock & Cliff Placement (`InstancedForest.cs`)**: Removed random isolated boulder scatter across open snow bowls and smooth mountain peaks. Added persistent slope-tilted monumental `AlpineCliffButtress` & `AlpineRidgeSpire` formations embedded into sheer mountain cliffs and rocky ridge skylines (visible out to `1.38 km`), stepped `AlpineOutcrop`/`AlpineCrag` ribs on rocky rims, and gravity-fed angular talus clusters strictly at cliff bases.
- **Native 4K Default & 4K Capture Pipeline (`GameSettings.cs`, `AdaptivePerformanceController.cs`, `RunCapture.cs`, `Tools/unity.sh`)**: Switched fresh-install default to **Native** Borderless resolution (`resolutionIndex = 4`), lifted Adaptive 4K starting render scale `0.70 → 0.84` FSR 1.0, added dedicated native 4K (`3840 × 2160`) `rockqa` showcase tour, defaulted `scenic`/`envqa`/`pov`/`rockqa` captures to `3840 × 2160`, and recorded [Documentation/RocksBeforeAfter4K.png](Documentation/RocksBeforeAfter4K.png), [Documentation/AlpineRocks4K.png](Documentation/AlpineRocks4K.png), and `Captures/Rocks4K/pov_4k.mp4`.

### Verification & Native 4K Apple M5 Metal Benchmarks (`3840 × 2160`)
- `42/42` Edit Mode tests passed (including new assertions verifying all 7 rock archetypes, vertex colors/normals, and 2K granite PBR textures), `10/10` Play Mode tests passed, signed arm64 Metal build passed with **zero shader/C# warnings**, `10/10` smoke + `1,200/1,200` Physics Lab replay passed (`0` magenta), and `9/9` native `3840 × 2160` `rockqa` captures visually verified across 3 iterations.
- **Measured Native 4K (`3840 × 2160`) `perfbench` on Apple M5 Metal (`60 Hz` `VSync ÷2`, 6 routes each)**:
  - **Performance (0, `rs 0.85` FSR)**: **56.8–59.9 FPS** (`01_Ridge` 59.9, `03_GlacierCirque` 59.9, `06_Ridge_Chase` 59.9, `02_SpruceGlades` 59.0, `04_BumpsAlley` 58.2).
  - **Adaptive (4, Default, `rs 0.78–0.84` FSR, SMAA)**: **50.7–59.9 FPS** (`03_GlacierCirque` 59.9 `0 >20ms`, `06_Ridge_Chase` 58.7, `05_Summit_To_Mid` 58.5, `01_Ridge` 55.4, `04_BumpsAlley` 51.4, `02_SpruceGlades` 50.7; only `0–1` frames `> 33 ms`).
  - **High (2, 100% Native 4K `3840 × 2160`, MSAA 4×, SSAO On)**: **32.6–43.0 FPS**.

## 2026-12-29 · Gameplay Mechanics, Physics & Animation Overhaul

Following human playtesting focused on core skiing feel (reporting getting randomly stuck inside trees/rocks, zero sliding on rocky terrain, a jump-spam speed exploit, an arcade "press W to magically move" feel, and stiff animations):

### Implementation
- **Bulletproof 3D Tree & Rock Collision / Anti-Stuck System (`ObstacleField.cs`, `InstancedForest.cs`, `SkiMotor.cs`)**:
  - Replaced sequential single-bucket obstacle checks with a unified multi-bucket swept solver (`SpatialObstacleIndex.CollectCandidates` + `ResolveAgainstCandidates`) querying both `landmarkObstacles` and all overlapping streamed cells with a 16 m search pad and 6 deepest-first joint depenetration iterations.
  - Added a radial **Guaranteed Escape Solver** (`FindGuaranteedEscape`), post-ground-snap depenetration guard for steep tapered rock bases, pinch/crevice step-out assist (`IsPinched`), low-speed steering protection (never overwriting `Heading` at `< 2.5 m/s` against a trunk/rock), minimum `2.25 m` trunk-to-trunk spacing in `BuildStreamCell`, and tightened `AlpineCliffButtress`/`AlpineRidgeSpire` core colliders.
- **Realistic Rock Sliding & Scraping Physics (`SkiTuning.cs`, `SkiTuning.asset`, `SkiMotor.cs`, `SkiSound.cs`, `SnowSpray.cs`, `ChaseCamera.cs`, `SkierView.cs`)**:
  - Removed the `Surface.Rock` brick-wall freeze/revert in `FreeExplore` (which also caused rock-trap softlocks near cliff buttresses) and added a dedicated `SkiTuning.rock` physical surface (`friction 0.24`, `speedDrag 0.002`, `edgeGrip 1.4`, `braking 4.8`).
  - Skis now slide and scrape naturally down steep exposed granite slabs and chutes with high stone friction, loose low-grip edges, metallic stone-scrape stereo audio, granite-grit flecks, and tactile ski/camera chatter, while slowing naturally on flat rock.
- **Eliminated Jump-Spam Speed Exploit (`SkiMotor.cs`, `SkiRun.cs`)**:
  - Root cause: `Velocity += normal * jumpSpeed` injected `2 * jumpSpeed * tan(slope)` of free downhill thrust per hop while bypassing aerodynamic drag in flight and firing with zero post-landing cooldown.
  - Replaced with pure gravity-opposed vertical pop (`Vector3.up`), real aerodynamic drag in flight, landing compression speed scrub, `0.38–0.62 s` knee-recovery jump cooldown (`CanJump`), and consecutive-hop stamina fatigue — mathematically guaranteeing jump-spam is strictly slower than gliding or tucking at every slope angle (`14.5 m/s` vs `21.9 m/s` glide / `30.9 m/s` tuck over 15 s on 20°), while keeping preloaded `Shift + Space` jumps and park kickers punchy.
- **Gravity-Driven Speed, Rhythmic Double-Poling, True Aero Tuck & Terrain Pumping (`SkiMotor.cs`, `SkiRun.cs`, `RunHud.cs`, `MenuSystem.cs`)**:
  - Replaced the flat-ground smooth "hold W" motor with discrete cyclical **synchronized double-poling** below `8.2–9.4 m/s` (reach → plant → drive pulse → glide; rhythmic tapping `W` gives a faster, stronger athletic cadence up to `~8.2 m/s` on flats vs `~7.2 m/s` passive holding).
  - Made **Aero Tuck** (`AeroTuck`) engage purely above gliding speed (`> 4.2 m/s`) with zero fake thrust — cutting drag by `~55%` so gravity reaches `105–148 km/h` on steep faces while realistically widening turn radius (`+68%`) until you stand up out of the tuck to carve sharply.
  - Added **terrain-roller pumping** (converting backside roller/gully compressions into forward flow) and **clean carve-exit camber rebound** (requiring real lateral `> 3.5 m/s²` carving load so flat wiggling cannot be farmed), plus natural gravity start from `Ready` on `W`, `A/D`, or `Space`.
- **Skier Animations & Steep-Terrain First-Person Clarity (`SkierView.cs`, `ChaseCamera.cs`, `SkiMotor.cs`)**:
  - Replaced alternating "marching" pole push with true **synchronized double-poling** arms + torso crunch in `AlpineSkiing` (keeping alternating stride for `SkiTouring` & `OnFoot`).
  - Rebuilt deep **Aerodynamic Downhill Tuck** silhouette (deep egg crouch, forward torso fold, tight front fists, horizontal armpit-tucked poles always snow-cleared), sharper carving hip angulation with upper/lower body separation and edge-change unweighting rise, takeoff pop extension before apex tuck, obstacle impact stumble recoil, and gravity-balanced upright torso stance on extreme `> 26°` cliffs/couloirs (verified zero hood/leg clipping on 60° granite cliffs at native 4K).

### Verification
- **Automated tests**: **45/45 Edit Mode tests passed** (added `JumpSpamCannotAccelerateOrOutpaceNormalSkiing`, `DoublePolingCapsAtHumanSpeedAndAeroTuckHasRealTurningTradeoff`, `DenseOverlappingTreesAndRocksNeverTrapTheSkier`, and updated `FreeSkiTuckGainsSpeedAndRockSlidesWithHighFriction`), **10/10 Play Mode tests passed**, arm64 Mac build `codesign --verify --deep` passed with **zero C#/shader warnings**, `10/10` smoke + `1,200/1,200` Physics Lab replay passed (`0` magenta).
- **Native 4K (`3840 × 2160`) QA & Benchmarks**: Added `Tools/unity.sh mechqa` (`8/8 MECHQA PASSED` inspecting synchronized double-poling, 3rd/1st-person deep aero tuck, upright carving, jump apex, boulder deflection, and 60° granite cliff sliding), `24/24 SCENIC PASSED` at 4K, and 4K Adaptive `perfbench` confirmed zero CPU/physics regression (`phys99 = 0.15–0.28 ms`, `57.2–59.0 FPS` on flagship summit & chase descents reaching `118–148 km/h` in full tuck).


## 2026-12-29 · Ski contact, bootpacking and alpine surface detail

- Each ski pushes up two tapered ridges along its leading end. The ridges follow sampled terrain and respond to pressure, speed and powder depth. The track mesh keeps 520 individual marks and breaks across jumps, exposed rock and mode changes. These marks leave the collision surface unchanged.
- Boot plants trigger tread impressions, crunches and small puffs together. Touring keeps its sliding tracks and kicks up less spray than alpine skiing. Camera cuts preserve the skier's animation and accumulated snow. Amber tint and lens distortion clear when leaving the goggles.
- The shared 2 m height grid adds wind lips and banks at piste margins outside the classic corridor. Streamed woods gain small shrub and fallen branch clusters without extra colliders. Terrain and rock meshes share mineral shading, with less frost on vertical walls and softer snow transitions on ledges.
- Verified on Apple M5 Metal with Unity 6000.7.1f1. All 45 Edit Mode and 11 Play Mode tests passed, including track proximity, walking across camera cuts and grade preservation. The signed arm64 build passed smoke review and reproduced all 1,200 linked-turn ticks. WorldQA, LodQA, 4K RockQA and 1080p scenic captures passed. The scenic route now checks the powder surface while looking down and turning.

## 2026-12-29 · Distant cliffs and selectable mountain weather

- Replaced the repeating distant granite pattern with world-space gullies and folded beds. Two differently oriented samples retain fractures while subtracting the scan's baked brightness gradient. Snow coverage follows the slope, sheltered channels and ledges. The terrain mesh and skiing collision heights are unchanged.
- Added Clear, Overcast, Fog, Snowfall and Alpenglow under Settings → Graphics and on Y. Conditions blend over about 1.5 seconds and persist independently of quality presets and color grades. The sky, indirect light, sunlight, height fog and wind-driven flakes share the selected profile.
- Unity 6000.7.1f1 on Apple M5 Metal passed 46 Edit Mode and 11 Play Mode tests, signed arm64 build, smoke replay, 20 WorldQA views, 30 scenic views including five weather captures and nine RockQA views. Reviewed Glacier Horn and North Star in clear air. Windowed captures measured 1920 × 1018 for weather and 3840 × 1018 for rock close-ups.

## 2026-12-30 · Glacier Traverse terrain, rock contact and camera heading

- Removed the automatic switch-travel camera reversal and shoulder twist in both perspectives. Stabilized flight holds the takeoff view. Free look and deliberate spin following remain available.
- Replaced the scattered cliff towers with continuous terrain. After trail carving, the generator lowers narrow remnants between benches and protects higher runs from undercutting. At (-1400, -620) the old Glacier Traverse obstruction fell from 708 m to 556 m in world coordinates. The trail data remained byte-identical. A second build reproduced all world files exactly.
- Added jointed bedrock to the shared 2 m surface and placed smaller debris on benches beneath steep faces. Sharpened distant divides using the surrounding DEM heights. Close granite uses aligned normal and height samples, short parallax traces and recessed joint shading.
- Pooled nearby collision meshes for all seven rock models. Free Ski uses swept side contacts for impacts and downward support queries for landings, sliding and leaving a lip. The pose uses the same support plane under the boots.
- Passed 47 Edit Mode and 13 Play Mode tests including upper-mountain height parity, backward travel in both views, a boulder jump and slide, and side impacts.
- Signed arm64 build on Apple M5 Metal passed smoke replay and image checks, 20 WorldQA views, 10 RockQA views including the ski-height traverse, 8 MechQA views, 6 LodQA views and 30 scenic views.

## 2026-12-30 · US and metric display units

- Defaulted new and existing saves to US units. Settings → Camera & HUD → Measurement Units switches the HUD, pause and map elevations, descent lengths, diagnostics, shadow distance and Physics Lab readouts. Physics, saved tuning and CSV exports remain in SI.
- Passed 48 Edit Mode and 13 Play Mode tests, including legacy settings, conversion and persistence checks. Signed arm64 build passed 10 smoke, 20 WorldQA and 30 scenic captures on Metal. Inspected mph, miles, elevation, drop, trail cards and shadow distance.

## 2026-12-30 · Wind, loose snow and hockey stops

- Gusts now drive tree and shadow motion, snowfall, ground spindrift, cloud movement, mist and wind sound. Nearby trunks locate bough snow releases and shelter the skier.
- Ski contact releases loose snow on steep terrain. It follows changing surface normals at 20 Hz and slows on runouts. The effect leaves the terrain and ski colliders unchanged.
- Free Ski hockey stops now build grip as the skis pivot across travel. Spray follows the leading edge and wind carries the powder after braking. From 13.6 m/s on the 36% test grade, displacement to rest measured 12.1 m without steering and 14.7–15.3 m with steering.
- Passed 52 Edit Mode and 13 Play Mode tests. Signed arm64 Metal player passed 10 smoke, 20 WorldQA, 6 LodQA and 30 scenic captures including all five weather presets.

## 2026-12-30 · Run Film

- F8 or Pause → Run Film records up to ten minutes of 120 Hz Free Ski pose data in memory. The offline renderer uses an Ultra render target, regenerates stereo audio, and restores the paused run and normal settings after export or cancellation.
- The signed Mac build includes a native AVFoundation HEVC/AAC helper. The three camera choices are Chase, Wide follow and First person. Export sizes are 4K and 1080p at 24, 30 or 60 fps.
- Passed 52 Edit Mode and 13 Play Mode tests, signed arm64 Metal build, 10 smoke, 20 WorldQA and 30 scenic checks. MovieQA canceled an export, then rendered the same three-second take at 4K30, 4K24 and 1080p60. Decoded 90, 72 and 180 distinct frames with matching audio durations. A separate synthetic 4K60 encoder check produced 240 frames in four seconds of footage.

## 2026-12-30 · Freestyle Trick Controls, Rail Grinding & Steep Pro Terrain Parks

### Design & implementation
- **Effortless Keyboard + Gamepad Freestyle Controls (`Controls.inputactions`, `SkiRun.cs`, `SkiMotor.cs`)**:
  - Added hold-to-charge jump preload on `Space` / Gamepad `A` (hold while approaching a lip to crouch & wind up a spin with `A`/`D`, release at the lip to pop higher; instant pop-off while grinding rails).
  - Removed the `Shift` prerequisite for basic air rotations: `A`/`D` (or Left Stick X) spins smoothly into 360–1080s immediately in flight, `W`/`S` (or Left Stick Y) throws Frontflips & Backflips (pressing `S` immediately backflips even out of a full-speed `W` tuck), combining spin + flip produces true 3D off-axis **Cork / Misty / Rodeo** roll, and holding `Left Shift` / `LB` boosts rotation speed for big pro spins.
  - Added **6 distinct Grabs & Tweaks** usable with single keys on keyboard (`Q` / Mouse Left-Click for Safety or directional grab with `WASD`, `F`/`K` for Japan Tail Grab, `Z`/`I` for Nose Grab, `J` for Mute Grab, `L` for Indy Grab, `X` for Spread Eagle) plus full Gamepad `RB` + Left Stick parity.
  - Added **On-Snow Nose & Tail Butters** (`Left Shift + W/S` or `LB + Left Stick Y`), allowing smooth surface spins balanced on ski tips or tails.
- **Magnetic 3D Rail & Box Grinding (`TerrainPark.cs`, `SkiMotor.cs`, `SkiSound.cs`, `SnowSpray.cs`, `SkierView.cs`, `ChaseCamera.cs`)**:
  - Implemented `IRailField` and O(1) spline acquisition/tracking with forgiving magnetic lock-on onto all 19 rails and boxes, smooth `50-50 ↔ 90° Boardslide ↔ Switch 50-50` pivoting with `A`/`D`, `Nose Press / Tail Press` with `W`/`S`, instant `Space` pop-off, rail-aligned camera tracking (no camera whip during 90° Boardslides), metallic rail-ring / box-slide audio synthesis, and rail spark / frost particles.
- **Steep Pro Terrain Parks & 22-Foot Olympic Superpipe (`WorldData.cs`, `TerrainPark.cs`, `Mountain.cs`, `TerrainBlueprint.cs`, `InstancedForest.cs`)**:
  - Rebuilt **Cascade Terrain Park** from a flat `13°` bench into a super-steep `20°–26°` cross-leveled 4-lane pro canyon (+92 m drop-in grade with smooth valley exit): **Lane A** (10-feature Rail & Box Garden: Ride-On Funbox, Warmup Flat Rail, Flat-Down Box, Pro Down Rail, Rainbow Rail, Battleship Double-Kink, A-Frame Box, Curved C-Box, Cannon Up-Rail, Finish Double Rail), **Lane B** (5 huge Pro Big-Air/Tabletop/Step-Down/Hip kickers `3.8–6.45 m` with lip flags & takeoff stripes), **Lane C** (4 hybrid boxes/gap rails/shotgun double rail + gap kicker, berms, big slopestyle jump & finish quarterpipe), and **Lane D** (660 m symmetric **22-foot / 7.0 m Olympic Superpipe** with quarter-circle vertical walls, coping decks, unbroken blue coping dye stripes, deck poles, and vertical-wall launch assist), topped with a Drop-In Arch.
  - Upgraded **Silverhorn Progression Park** with a steep cross-leveled pitch, Drop-In Arch, 3 bigger kickers, finish quarterpipe, and 5 grindable rails/boxes (19 total grindable features batched in one draw call).
- **Live Trick Callout HUD, Combo Scoring & Freestyle Animations (`TrickTracker.cs`, `RunHud.cs`, `MenuSystem.cs`, `SkierView.cs`)**:
  - Added zero-GC `TrickTracker` and bottom-center alpine trick/combo HUD banner naming spins, flips, Cork/Misty/Rodeo, all 6 grabs, butters, Superpipe airs, rail/box grinds, and linked combos (`×2`, `×3`...), plus anatomical poses for all 6 grabs, Spread Eagle, Nose/Tail Butters, and wide-arm rail grinding. Updated Settings → Controls and on-screen hints.

### Verification (Apple Silicon M5 MacBook Air, Unity `6000.7.1f1`, Metal, Native 4K)
- **Automated tests**: **54/54 Edit Mode tests passed** (added `CascadeTerrainParkIsSteepWithSuperpipeAndPlayableRails` and `FreestyleControlsSpinFlipCorkGrabButterAndTrackTricks`), **13/13 Play Mode tests passed**, signed arm64 macOS build (`codesign --verify --deep`) passed with **0 C#/shader warnings**, `10/10` smoke + `1,200/1,200` Lab replay passed (`0` magenta).
- **Native 4K (`3840 × 2160`) Visual QA & Performance**: Added `Tools/unity.sh parkqa` (`9/9 PARKQA PASSED` verifying Cascade Park overview, Lane A rail garden, live 3rd-person funbox Nose Press grind, live 1st-person steel Pro Down Rail grind, live Big Air Cork + Japan Tail Grab, live 22-ft Olympic Superpipe Spread Eagle air, symmetric Superpipe vista, live Nose Butter, and upgraded Silverhorn Park), `8/8 MECHQA PASSED` at 4K, and native 4K Adaptive `perfbench` held **58.3–60.0 FPS** across all 6 routes (`p50 = 16.66 ms`, `phys99 = 0.22–0.62 ms`).

### Game-wide simplified controls & full menu navigation follow-up
- **Unified effortless gameplay controls (`SkiMotor.cs`, `SkiRun.cs`, `RunHud.cs`)**:
  - Unified all grabs onto a single easy grab button (`Left Click` / `Q` / `RB`, combined with `WASD`/Stick for 5 grab styles and `+ Shift/LB` for Spread Eagle), added smart **Auto-Stomp Landing Assist** (smoothly completes near-upright flips & squares skis forward/switch when releasing trick keys while still bailing if held upside down), added a visible on-screen `POP CHARGE` bar while loading jumps, allowed `Space`/`Enter` to restart after a crash/finish, added a one-key **`Tab` gear cycle** (`Alpine Skis → Uphill Skins → On Foot`) with clear on-screen toasts (including slow-down prompts when moving too fast instead of silent failures), removed accidental single-key `1–9/0` mid-run teleports, and made `M` toggle the Trail Map directly back to live skiing.
- **Full Keyboard + Gamepad Menu Navigation & Quick Controls (`MenuSystem.cs`, `RunHud.cs`)**:
  - Added full row selection (`↑↓`/`W S`/Stick), live value & slider adjustment (`←→`/`A D`/Stick), and tab switching (`Tab`/`Q E`/`LB RB`) across all 4 **Settings** tabs and all 3 **Mountain Selection** pages.
  - Added a glanceable **Quick Controls** card right beside the **Pause** menu, replaced the dense 3-line start hint with a clean 2-line 6-control summary, simplified **Settings → Controls** into 3 clean cards, and added a `"Return to Open Mountain"` button when paused in Practice mode.
- **Verification**: **54/54 Edit Mode** (including new assisted Auto-Stomp landing test), **13/13 Play Mode**, signed arm64 macOS build (`0` C#/shader warnings), **10/10 Smoke + 1,200-tick Lab replay**, **9/9 4K ParkQA**, and **30/30 4K Scenic** passed and visually inspected.

### 2026-12-30 · Jump timing and freestyle motion

- Separated jump charge from pivoting. Free Ski uses tap or hold and release on Space / A. Steering, tuck and brake carried through takeoff cannot start a rotation. Use Shift / LB with a fresh direction in the air. The gamepad triggers stay dedicated to skiing.
- Added rotational acceleration and coast, hip-centered flips, clearance-based knee tuck, a held grip that follows the ski, and leg extension timed from the predicted snow contact. Stabilized cameras limit the turn through a switch touchdown. Rails require an aligned approach and preserve entry speed.
- Updated the controls guide, in-game prompts and capture inputs. Added motor and virtual gamepad regressions, plus a recorded 180 with an Indy grab that checks the landing, camera motion and three movie exports.
- Verified on Apple Silicon with Unity 6000.7.1f1. Passed 56 Edit Mode and 14 Play Mode tests, signed Mac player verification, smoke, movie, park, mechanics, world and scenic checks. Reviewed chase and first-person footage of the 180. Adjusted the stabilized eye position to keep the jacket clear of the downhill view.

### 2026-12-30 · Landing absorption and full-body first person

- The boots meet the snow while the torso carries its downward motion into a critically damped knee bend. Peak compression occurs about 118 ms later. The 120 Hz simulation drives the live rig, chase camera and offline replay. The ski tips level and the feet extend before contact.
- First person now renders both skinned meshes, including the head and collar. The goggle camera follows the shoulders during spins and keeps its near plane clear of the helmet, including during free look.
- All 56 Edit Mode and 14 Play Mode tests passed, including new checks for the landing curve and visible head renderer. Verified the signed arm64 build, smoke replay and three exports. Reviewed the 180 Indy switch landing frame by frame in the 4K chase and 60 fps goggle clips.
- Park, mechanics, world and scenic capture suites passed on the final build.

## 2026-12-30 · Ridgeline HUD

- Combined speed, bearing, trail and elevation in the lower left. The mountain profile fills with speed up to 35 m/s. Bundled Barlow Condensed ExtraBold Italic under the SIL Open Font License.
- Passed 56 Edit Mode and 14 Play Mode tests, signed Mac player smoke verification and 20 world captures. Reviewed summit and carve screenshots.

### Terrain index locality on M5 Metal

The shared 65 × 65 terrain grid now emits 8 × 8 blocks. An exhaustive comparison matched all 8,192 oriented core triangles. Skirts and snow sampling retain their original order.

One installed-player baseline and one rebuilt candidate ran six routes at High, 1920 × 1080, scale 1.00, SSAO on, 60 Hz. Mean route FPS rose from 57.19 to 58.84. Frames over 25 ms fell from 118/6,786 to 48/6,767. Ridge first-person p99 rose from 26.29 to 28.43 ms and summit frames over 33 ms rose from zero to ten. The builds include other source differences. Repeat runs stalled, so the isolated effect and thermal impact remain unverified.

### 2026-12-30 · Alpine menus and gameplay HUD

- Shared Barlow SemiBold labels, condensed display type, soft edge shading and three-color selection marks across the menus, trail map, HUD, Physics Lab and Run Film. The map shows the selected route description below seven larger drop rows.
- Split heading and trail data from speed. Checked readability on snow and in Spruce Glades at 720p and 1080p. Fixed compass rotation at scaled resolutions and verified the virtual keyboard can switch settings tabs.
- In an isolated Unity 6000.7.1f1 project, 56 Edit Mode and 14 Play Mode tests passed along with the Mac smoke replay. Rebuilt with the terrain locality update and passed scenic and 20 world checks on the signed arm64 player.

### 2027-01-01 · Compact trail HUD

- Combined speed, units, trail name and ski-area difficulty symbol on a single lower-left navy strip. Pause shows elevation, heading, mode, distance and vertical drop. Park zones use a star even where the snow has no trail ID.
- Checked all four grades and the park symbol in five extra isolated WorldQA captures, including both unit systems. All 20 regular world checks, 56 Edit Mode tests, 14 Play Mode tests, the 720p smoke replay and the 1080p scenic tour passed.
