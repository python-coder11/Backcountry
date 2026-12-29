# Working on Backcountry

Start with [README.md](README.md), [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md), and [ROADMAP.md](ROADMAP.md). Check `git status --short` first and preserve local work. This repository root is the Unity project. Use Unity **6000.7.1f1**, URP 17.7.0, and the built-in Input System packages pinned in `Packages/manifest.json`. Keep paid services and third-party runtime dependencies out of the baseline.

## Architecture map (v0.9)

| Concern | Entry point in `Assets/Backcountry` |
| --- | --- |
| Playable scene, Reflection Probe & serialized references | `Scenes/JuniperRidge.unity` and `Settings/BackcountryVisuals.asset` |
| Run lifecycle, menu flow, unified `SkierPoseState` interpolation, async saves, subsystem profiling & `F7` CSV trace | `Scripts/SkiRun.cs` |
| Persistent settings (6 presets incl. `Custom`, display-refresh VSync divisor solver), telemetry & reversible Adaptive controller | `Scripts/GameSettings.cs`, `Scripts/GraphicsQuality.cs`, `Scripts/PerformanceMonitor.cs`, `Scripts/AdaptivePerformanceController.cs` |
| Live Main Menu, interactive zoom/pan 8.2 km Ski Trail Map (21 drop zones), Settings & Pause Menu | `Scripts/Presentation/MenuSystem.cs` |
| Multi-state traversal physics (`AlpineSkiing`, `SkiTouring`, `OnFoot`, `FreeExplore`) & pooled cell-local obstacle collisions | `Scripts/Skiing/SkiMotor.cs` and `Scripts/Skiing/ObstacleField.cs` |
| Default ski and surface settings | `Settings/SkiTuning.asset` and `Scripts/Skiing/SkiTuning.cs` |
| 8.2 × 8.2 km binary world loader, thread-safe `Perlin2D`, background-threaded & pooled quadtree terrain streamer (`67²` cache, 16-bit indices, atomic swaps) | `Scripts/World/WorldData.cs`, `Scripts/World/WorldTerrainStreamer.cs`, `Scripts/World/TerrainBlueprint.cs`, `Scripts/World/Snowfield.cs` |
| Elevation-locked 42 × 42 km Grand Teton DEM distant alpine range (`4 × 4` frustum-culled quadrant chunks) | `Scripts/World/AlpineRange.cs` & `Art/Terrain/GrandTetonDEM_512.bytes` |
| Tier-A persistent landmarks/8 scenic lift corridors + Tier-B background-threaded pooled `128 m` forest/rock cells with SoA `FrustumClassifyAABB` culling | `Scripts/World/InstancedForest.cs` and `Scripts/World/Mountain.cs` |
| Split-mesh continuous skinned skier (`Skier_Rigged.fbx`), 2-bone IK & 1st-person hands/skis | `Scripts/Presentation/SkierView.cs` |
| First-person-primary & chase/menu cameras, trail-difficulty/telemetry HUD (`F3`/`F7`), spindrift, sample-rate-compensated stereo audio, tracks, spray | `Scripts/Presentation/` |
| Automated smoke replay, 20-frame WorldQA, 18-frame scenic, 11-frame EnvQA, 6-distance LodQA, permanent 6-route `perfbench`, `endurance`, `goldrun` 3–5+ min summit-to-base benchmark, legacy `bench` & FPS profiler | `Scripts/Presentation/RunCapture.cs` |
| Editor asset/material/URP SSAO/MotionBlur/scene setup & arm64 Mac build | `Editor/VisualsSetup.cs` and `Editor/MacBuild.cs` |
| Physics, Adaptive/VSync pacing, cross-FPS determinism, thread-safe terrain parity, steepness/micro-swell & 8.2 km descent Edit Mode tests (39) | `Tests/Editor/SkiTests.cs` |
| Scene, virtual gamepad, boulder/trunk & open-site Play Mode tests (8) | `Tests/PlayMode/RunTests.cs` |

## Conventions & invariants

- Use meters, seconds, `+Y` up, and `+Z` downhill on the main Juniper Boulevard spine. Keep the scene's `Juniper Ridge` transform at identity.
- Keep `SkiMotor.Step` decoupled from rendering and input devices at the 120 Hz fixed step. `FreeExplore` enables 360° fall-line skiing, flat pole-push, low-speed pivoting, tight skid/jump turns, uphill `SkiTouring`, and `OnFoot` bootpacking during interactive play on Juniper Massif while preserving deterministic v0.2 corridor parity in `Practice`, `SkiTrial`, and `RunCapture`.
- Preserve the shared cell diagonal (`u + v <= 1`) between `Snowfield.Height` and `WorldTerrainStreamer` (`LOD0` `2 m` grid) / `Mountain.BuildPracticeChunk` so visual snow and physics stay locked to the millimeter across the entire 8.2 × 8.2 km world.
- Preserve the seeded regression trunk collider at `(-103.6993f, -30.5595f)` in `InstancedForest` for `RunTests.SeededTrunkStopsRun`.
- Interactive launches start in `Phase.Menu` (live cinematic Main Menu) and drop into **First-Person** (`Settings.defaultFirstPerson = true`) on Free Ski / Continue / Mountain Selection; automated `-runTests` and `-backcountryCapture` runs bypass the menu directly into `Phase.Ready` to preserve 100% regression parity.
- In `Tools/build_skinned_skier.py`, `Skier_Rigged.fbx` exports two skinned renderers sharing the 19-bone Armature (`Skier_HeadCollar` switched to `ShadowsOnly` in first-person; `Skier_Body` kept visible for sleeves, gloves, legs & boots), static equipment (`Ski_Freeride.fbx`, `Pole_Freeride.fbx`) exports with `axis_forward="Z", axis_up="Y"` (baked) and creates topsheet faces first so Submesh 0 is always the graphic topsheet; `Skier_Rigged.fbx` exports unbaked with `axis_forward="-Z"` and is rotated `180°` around Y on `rigRoot` in `SkierView.cs`.
- In `Tools/build_alpine_architecture.py`, all 7 building FBX meshes export with `axis_forward="-Z", axis_up="Y", bake_space_transform=True`, mapping Blender `+Y` (front porch, balcony, cabin entry, lift canopy, barn doors) to Unity `-Z` at `yaw = 0°`; use `InstancedForest.FaceTarget(bx, bz, tx, tz)` to orient entrances cleanly toward plazas and lift corridors.
- `Tools/unity.sh build` clears `Library/BuildPlayerData` and `Library/BurstCache` automatically to avoid iCloud Drive duplicate `TypeDb` / Burst AOT conflict files.
- Keep all authored FBX meshes separate from runtime-generated terrain/track meshes (`SkiRun.OnDestroy` destroys only generated chunk/range/piste/track meshes, never `VisualsConfig` assets).
- Verify all custom HLSL shaders (`Assets/Backcountry/Art/Shaders/*.shader`) on Apple Silicon Metal. Keep `Atmosphere.hlsl` shared across skybox, snow, conifers, snow blankets, rocks, tracks, spray, topsheets, and equipment for cohesive HDR ACES Filmic lighting.

## Asset & verification workflow

- Fetch CC0 Poly Haven textures/scans and Grand Teton DEM via `python3 Tools/fetch_cc0_assets.py`, regenerate procedural snow/branch textures via `python3 Tools/generate_textures.py`, regenerate the 8.2 × 8.2 km alpine world heightmap/masks/trailmap via `python3 Tools/build_alpine_world.py`, 3-layer snow-draped conifers & decimated CC0 rocks via `blender --background --python Tools/build_winter_environment.py`, alpine resort architecture via `blender --background --python Tools/build_alpine_architecture.py`, and the continuous rigged skier & freeride skis via `blender --background --python Tools/build_skinned_skier.py`. Re-wire materials/scene with `-executeMethod Backcountry.Editor.VisualsSetup.Run`.
- Keep `metalUseMetalDisplayLink: 0` in `ProjectSettings/ProjectSettings.asset` (keep `enableFrameTimingStats: 1`): Unity 6 `CAMetalDisplayLink` stalls non-interactive / unfocused standalone capture windows on macOS Metal, whereas standard VSync + `enableFrameTimingStats` delivers both clean interactive pacing and reliable automated verification.
- Close Unity before batch commands. Run `Tools/unity.sh test` during rapid iteration, `Tools/unity.sh verify` + `Tools/unity.sh worldqa` + `Tools/unity.sh scenic` on gameplay/visual changes, `Tools/unity.sh lodqa` after vegetation/LOD changes, `Tools/unity.sh goldrun` to evaluate the Gold-Standard Mount Juniper summit-to-base descent, and `Tools/unity.sh perfbench` / `Tools/unity.sh endurance` / `Tools/unity.sh bench` / `Tools/unity.sh profile` on Apple Silicon to track frame pacing, streaming ceilings, and GPU/CPU budgets. (If iCloud Drive creates `* 2.*` duplicate files under `Library/BuildPlayerData/` or `Library/BurstCache/`, delete them before building.)
- Commit `.meta` files with assets, keep generated `Builds/`, `Logs/`, `Library/`, and scratch captures untracked, and update `DEVELOPMENT_LOG.md` at verified milestones.

## Concurrent work on GitHub

After each completed change, commit the files you changed and push the current branch to GitHub without waiting for a separate request. Verify that the remote branch matches the local commit and report any push failure. Preserve unrelated local work.

Give each active agent an isolated git worktree (`git worktree add -b <branch> ../Backcountry-<slug> <base>`). Never share `Library/` or `Temp/` across worktrees. Leave merging to the coordinating maintainer.
