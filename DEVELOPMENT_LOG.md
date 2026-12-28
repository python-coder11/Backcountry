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

### Known limitations & next steps

- Articulated skier uses modular rigid-segment Blender parts driven by 2-bone analytical IK rather than a single continuous skinned humanoid mesh; minor garment crease seams can be seen at extreme knee flexion in close-up pause orbits.
- `OnFoot` bootpacking hides ski tracks cleanly, but dedicated recessed bootprint decals and distinct footstep/skin-glide audio synthesis are not yet implemented.
- `SkiTouring` (`B`), `OnFoot` (`E`), mountain spawns (`1`–`6`), and graphics quality (`F5`) are currently bound via keyboard; gamepad bindings can be added to `Controls.inputactions` once controller button allocation is finalized.
- Chase camera does not yet push forward dynamically when backing directly through low conifer boughs; sustained multi-minute thermal profiling on fanless M5 Air remains to be measured interactively.

