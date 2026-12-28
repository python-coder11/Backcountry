# Working on Backcountry

Start with [README.md](README.md), [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md), and [ROADMAP.md](ROADMAP.md). Check `git status --short` first and preserve local work. This repository root is the Unity project. Use Unity **6000.7.1f1**, URP 17.7.0, and the built-in Input System packages pinned in `Packages/manifest.json`. Keep paid services and third-party runtime dependencies out of the baseline.

## Architecture map (v0.3)

| Concern | Entry point in `Assets/Backcountry` |
| --- | --- |
| Playable scene and serialized references | `Scenes/JuniperRidge.unity` and `Settings/BackcountryVisuals.asset` |
| Run lifecycle, input, traversal mode toggles, spawns & forest rendering | `Scripts/SkiRun.cs` |
| Multi-state traversal physics (`AlpineSkiing`, `SkiTouring`, `OnFoot`, `FreeExplore`) | `Scripts/Skiing/SkiMotor.cs` |
| Default ski and surface settings | `Settings/SkiTuning.asset` and `Scripts/Skiing/SkiTuning.cs` |
| Reusable alpine massif generator, erosion, zones & 16-bit DEM import | `Scripts/World/TerrainBlueprint.cs` and `Scripts/World/Snowfield.cs` |
| Real-world 16-bit Grand Teton DEM distant alpine range | `Scripts/World/AlpineRange.cs` & `Art/Terrain/GrandTetonDEM_512.bytes` |
| GPU-instanced, frustum-culled 3-layer conifers, CC0 scanned boulders & obstacles | `Scripts/World/InstancedForest.cs` and `Scripts/World/Mountain.cs` |
| Continuous skinned humanoid skier (`Skier_Rigged.fbx`), 2-bone bone IK & freeride equipment | `Scripts/Presentation/SkierView.cs` |
| Chase & first-person cameras, tracks, snow spray, sound, HUD | `Scripts/Presentation/` |
| Configurable runtime graphics presets (`F5`: Low/Medium/High) | `Scripts/GraphicsQuality.cs` |
| Automated smoke replay, scenic zone tour & Metal FPS profiler | `Scripts/Presentation/RunCapture.cs` |
| Editor asset/material/URP setup & arm64 Mac build | `Editor/VisualsSetup.cs` and `Editor/MacBuild.cs` |
| Physics & open-world traversal Edit Mode tests | `Tests/Editor/SkiTests.cs` |
| Scene, virtual gamepad & collision Play Mode tests | `Tests/PlayMode/RunTests.cs` |

## Conventions & invariants

- Use meters, seconds, `+Y` up, and `+Z` downhill on the main Juniper Boulevard spine. Keep the scene's `Juniper Ridge` transform at identity.
- Keep `SkiMotor.Step` decoupled from rendering and input devices at the 120 Hz fixed step. `FreeExplore` enables 360° fall-line skiing, flat pole-push, low-speed pivoting, tight skid/jump turns, uphill `SkiTouring`, and `OnFoot` bootpacking during interactive play on Juniper Massif while preserving deterministic v0.2 corridor parity in `Practice`, `SkiTrial`, and `RunCapture`.
- Preserve the shared cell diagonal (`u + v <= 1`) between `Snowfield.Height` and `Mountain.BuildTerrainChunk` so visual snow and physics stay locked to the millimeter.
- Preserve the seeded regression trunk collider at `(-103.6993f, -30.5595f)` in `InstancedForest` for `RunTests.SeededTrunkStopsRun`.
- In `Tools/build_skinned_skier.py`, static equipment (`Ski_Freeride.fbx`, `Pole_Freeride.fbx`) exports with `axis_forward="Z", axis_up="Y"` (baked) and creates topsheet faces first so the graphic topsheet is always Submesh 0; the rigged `Skier_Rigged.fbx` armature exports unbaked with `axis_forward="-Z"` and is rotated `180°` around Y on `rigRoot` in `SkierView.cs`.
- Keep all authored FBX meshes separate from runtime-generated terrain/track meshes (`SkiRun.OnDestroy` destroys only generated chunk/range/piste/track meshes, never `VisualsConfig` assets).
- Verify all custom HLSL shaders (`Assets/Backcountry/Art/Shaders/*.shader`) on Apple Silicon Metal. Keep `Atmosphere.hlsl` shared across skybox, snow, conifers, snow blankets, rocks, tracks, spray, topsheets, and equipment for cohesive HDR ACES Filmic lighting.

## Asset & verification workflow

- Fetch CC0 Poly Haven textures/scans and Grand Teton DEM via `python3 Tools/fetch_cc0_assets.py`, regenerate procedural snow/branch textures via `python3 Tools/generate_textures.py`, 3-layer snow-draped conifers & decimated CC0 rocks via `blender --background --python Tools/build_winter_environment.py`, and the continuous rigged skier & freeride skis via `blender --background --python Tools/build_skinned_skier.py`. Re-wire materials/scene with `-executeMethod Backcountry.Editor.VisualsSetup.Run`.
- Close Unity before batch commands. Run `Tools/unity.sh test` during rapid iteration, `Tools/unity.sh verify` + `Tools/unity.sh scenic` on gameplay/visual changes, and `Tools/unity.sh profile` on Apple Silicon to track frame pacing. (If iCloud Drive creates `* 2.*` duplicate files under `Library/BuildPlayerData/`, delete them before building.)
- Commit `.meta` files with assets, keep generated `Builds/`, `Logs/`, `Library/`, and scratch captures untracked, and update `DEVELOPMENT_LOG.md` at verified milestones.

## Concurrent work on GitHub

Give each active agent an isolated git worktree (`git worktree add -b <branch> ../Backcountry-<slug> <base>`). Never share `Library/` or `Temp/` across worktrees. Leave merging to the coordinating maintainer.
