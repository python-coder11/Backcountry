# Backcountry

**[Download Backcountry for Apple Silicon Macs](https://github.com/python-coder11/Backcountry/releases/latest/download/Backcountry-macOS-Apple-Silicon.zip)** · macOS 12 or later · [Release notes and checksum](https://github.com/python-coder11/Backcountry/releases/latest)

Backcountry is a first-person skiing and alpine exploration game for Apple Silicon Macs, built in Unity 6 URP. Set across a once-famous mountain destination gradually being reclaimed by winter and evergreens ([Abandoned Resort Master Plan](Documentation/AbandonedResortMasterPlan.md)), the Juniper–Cascade range features **60 named runs across 134.7 km**, **1,959 m of playable vertical relief** (`3,720 m → 1,758 m`), 21 drop points, six peaks, ten sculpted bowls, and two terrain parks within an 8.2 × 8.2 km open world. Only 10% of the trail network is flat green terrain — 90% delivers steep headwalls, banked cruisers, technical glades, mogul faces, and alpine couloirs.

Press **M → Back Valleys**. Start at **Glacier Backside** to ski northwest behind the summit, follow Lost Creek into the woods and finish in Pine Hollow. For a blue run on the opposite side of the range, take **North Star** behind Silverhorn and follow Fox Run toward East Fork. The lift lines are scenery. Use the map to change starting points or climb back up with skins.

![Glacier Horn Summit panorama across the Juniper–Cascade Alpine Range](Documentation/WorldGlacierPanorama.png)

![Interactive 8.2 km Mountain Selection & Zoomable Ski Trail Map](Documentation/WorldTrailMap.png)

![Looking down Hidden Fork toward Pine Hollow](Documentation/HiddenFork.png)

![High aerial overview of the 8.2 × 8.2 km Juniper–Cascade Alpine Range](Documentation/WorldAerialMassif.png)

![First-person drop from Mount Juniper in the native Mac Metal player](Documentation/FirstPersonCarve.png)

[First-person camera and equipment](Documentation/FirstPerson.md) use a stabilized action-camera view, paired with the [reconstructed alpine lighting, snow, and atmospheric rendering pipeline](Documentation/RenderingArchitecture.md). Press **V** or gamepad **Select** in first person to cycle [Standard, Wide, Ultra Wide and Fisheye](Documentation/FirstPersonLenses.jpg). Choose **Settings → Camera & HUD** to fine-tune field of view and curvature separately, adjust banking, stabilize tricks or add an amber tint. New players start on **Wide**. Existing saves keep their FOV. **Settings → Controls** includes controller vibration.

The skier uses one pose in both views. Press **H** for a clear view, hold **W** to tuck, and steer with **A** or **D**. Drag down with the right mouse button to see the gloves and ski edges. Press **C** and scroll in for a closer look at the skier.

## Play

[Download the game ZIP](https://github.com/python-coder11/Backcountry/releases/latest/download/Backcountry-macOS-Apple-Silicon.zip), double-click it in Finder, drag **Backcountry** to Applications and open it. Choose **Free Ski** to start. The game includes its runtime and data. You can play without installing Unity, Git or any development tools.

This playtest is for M-series Macs. It is ad hoc signed and has not been notarized by Apple. If macOS asks for confirmation, see [Apple’s guide to opening downloaded apps](https://support.apple.com/en-us/102445). Only open software you trust.

## Build from source

On a fresh checkout, install Git LFS, Apple Command Line Tools and Unity **6000.7.1f1** with Mac Build Support, then run the following from the repository root:

```sh
git lfs install --local
git lfs pull
Tools/unity.sh build
open Builds/Backcountry.app
```

For Play Mode, add the repository root in Unity Hub, open [JuniperRidge.unity](Assets/Backcountry/Scenes/JuniperRidge.unity), and press Play. Focus the Game view for input. Run `bash Tools/build_movie.sh` once before exporting in the editor. The Mac player build automatically compiles and bundles the native movie encoder.

## Controls

| Keyboard and mouse | Xbox-style gamepad | Action |
| --- | --- | --- |
| W or ↑ | RT | Push off, pole on flats, tuck, or climb uphill |
| A / D or ← / → | Left stick X | Carve with light input, pivot with full input, or steer uphill/on-foot |
| S or ↓ | LT | Brake, hold a stop, or tighten steep skid turns |
| Space | A | Tap to jump, hold and release for extra height. Press to pop off rails or hop on foot. |
| Left Shift | LB | Pivot on snow. Hold in the air and steer left or right to spin. |
| Q or left click | RB | Hold for a grab. Choose a direction as you reach. |
| Shift + Q | LB + RB | Spread eagle in air. Add forward or back on snow for a nose or tail butter. |
| Shift + W / S | LB + left stick up / down | Frontflip or backflip. Add a side direction for an off-axis trick. |
| S + steer at walking pace | LT + steer | Step sideways. Face across the hill to step uphill |
| B | B | Toggle **Ski Touring** climbing skins (uphill traversal) |
| E | L3 | Toggle **Bootpack / On Foot** (skis strapped to pack) |
| Tab | — | Cycle skis, skins and boots at low speed |
| C | Right stick click | Switch between **First-Person** (primary) and **Third-Person** |
| H | — | Toggle Hide Gameplay HUD |
| M | — | Open interactive zoomable/pannable 8.2 km Mountain Selection & Ski Trail Map (21 drop zones) |
| V | Select / View | Cycle first-person lenses |
| Right drag | Right stick | Free-look (including glancing down at skis & boots). Release to recenter |
| Scroll | — | Change third-person chase distance |
| Esc | Start | Open Pause Menu (Resume, Respawn, Mountain Selection, Settings, Main Menu, Quit) |
| R | Y | Restart at the selected spawn |
| T | X | Switch between Juniper Massif and the Physics Lab course |
| [ / ] | D-pad left / right | Cycle the nine Physics Lab starts |
| F2 | D-pad down | Toggle the Physics Lab panel |
| F3 | D-pad up | Toggle Developer Diagnostics (`FPS`, 1% low, active CPU/Wait/GPU ms, cadence, frame-time graph, per-subsystem ms, streaming queue/pool, draws/tris, LOD counts, adaptive log) |
| F4 | — | Start or stop 120 Hz physics telemetry recording |
| F5 | — | Cycle graphics quality preset (`Performance` / `Balanced` / `High` / `Ultra` / `Adaptive` / `Custom`) |
| Y | — | Cycle Clear, Overcast, Fog, Snowfall and Alpenglow. Also available in Settings → Graphics → Weather. |
| F7 | — | Toggle live frame-by-frame CSV performance trace (`Captures/PerfTrace-*.csv`) |
| F8 | Pause → Run Film | Start a Free Ski take, stop it or reopen the export options |
| ⌘ Q | — | Quit the Mac player |

The gamepad stick and triggers are analog. The default US display uses mph, miles and feet. Choose **Settings → Camera & HUD → Measurement Units** to switch to Metric. The choice is saved between sessions. Losing focus pauses the run. Edit [Controls.inputactions](Assets/Backcountry/Settings/Controls.inputactions) in Unity to rebind gameplay actions.

## Record a ski movie

Press **F8** in Free Ski or choose **Pause → Run Film → Start Recording**. Ski at your usual graphics settings. Press **F8** again to stop. Pauses are cut out automatically. The game keeps one take of up to ten minutes in memory. Restarting ends the take. Export before quitting.

Choose **Chase**, **Wide follow** for a slow sweep around the skier, or **First person**. Choose **4K** or **1080p** and **24**, **30** or **60 fps**. Select **Export Movie**. The game pauses and renders each frame at Ultra quality with stereo game audio and no HUD. The preview may advance slowly. Press **Esc** or **B** to cancel and keep the take.

Find the HEVC movie in `~/Movies/Backcountry` or select **Open Movies Folder**. You can export the same take from another angle. Choose **Discard Take** twice to make room for a new run. This leaves exported movies intact.

The recorder stores skier motion at 120 Hz and the weather selection. It regenerates the camera, wind, particles and audio during export. Free look and individual snowflakes may differ from the live view.

## 4K & Adaptive Graphics on Mac

In **Settings → Graphics**, **Adaptive** is the recommended default on Apple Silicon (targeting a smooth 60 FPS with display-refresh-aware VSync divisor resolution — e.g. `VSync ÷2` for true `60 Hz` on `120 Hz` ProMotion/external displays — validated active CPU/GPU/Streaming bottleneck classification, reversible quality step stack, VSync-compatible headroom recovery, observed-effect guard, and smart 4K initial render-scale protection). Five static presets (**Performance**, **Balanced**, **High**, **Ultra**, and **Custom**) scale internal render scale, shader detail tier, shadow cascades/resolution/distance, SSAO, MSAA, tree shadow casting, atmosphere octaves, and vegetation LOD bias. Editing an individual graphics option automatically switches to **Custom**.

At any resolution, use **F3** for live Developer Diagnostics and **F7** to record frame-by-frame CSV traces. Authoritative skiing physics always run deterministically at 120 Hz independently of graphics preset or frame rate.

## Free ski movement

In Free Ski you can land on a boulder or slide over exposed granite. Expect more friction and less edge grip. Steep rock faces deflect the skier. Press **E** to walk or **R** to restart after a crash.

Hold **S / LT** at speed for a hockey stop. Steer into the stop to choose a side. Leave room for the skis to skid before the edges bite. In powder, look across the slope as you stop to see the spray drift away. On steep pitches, loose snow can keep sliding downhill past you.

Press **Y** to change the weather. Watch the treetops and listen for gusts even while standing still. Wind sweeps loose snow across open ground and shakes powder from branches. Ski into the trees for shelter.

Both cameras follow the direction you face, even when you slide backward. Use free look to check behind you.

Hold **Left Shift** to pivot on snow. Slow below 12 mph (5.5 m/s) to change equipment. On a rail, steer to turn the skis across the feature, release to straighten them and tap jump to pop off.

### Jumps and tricks

Tap **Space / A** for a quick jump. For a bigger pop, hold for about a third of a second and release at the lip. You can keep steering, tucking or braking over a roller. Ordinary air steering only makes a small correction.

- **Spin** — Once airborne, hold **Shift / LB** and steer. For a 180, hold full steer for just under half a second and let the skis coast around. Center a direction you carried off the lip before using it for a trick.
- **Flip** — Hold **Shift / LB** and press forward or back in the air. On a controller use the left stick. The triggers remain tuck and brake. Release early enough to open up for landing.
- **Grab** — Hold **Q / RB** or left click. Start with a direction to choose nose, tail, mute or indy. Release before changing grips. The skier opens up as the landing approaches.
- **Butter** — While gliding, hold the trick and grab buttons together and press forward or back. The same two buttons in the air select a spread eagle.

Settings → Controls swaps the pivot and grab bindings and adjusts landing tolerance. **T / X** opens Practice with the original trial physics. **F6** restarts with diagnostics. [Movement test routes and design](Documentation/PhysicsLab.md#free-ski-movement) cover the mountain and lab.

## Physics Lab

Press **T** to enter the test area, **]** to select Moderate, and **F2** to open tuning. Save a baseline to A, change one parameter, save B, and compare a trial. The lab supports eighteen fixed-input scripts and exports local 120 Hz CSV traces with JSON tuning snapshots. See the [playtest guide](Documentation/PhysicsLab.md) for tuning notes.

![Live A/B comparison of linked turns](Documentation/PhysicsLab.png)

## Verify & Visual QA

Close the project in the editor before using batch mode. With a logged-in graphical Mac session:

- `Tools/unity.sh verify` runs all 56 Edit Mode and 14 Play Mode tests, builds the strict arm64 Mac player, plays the 10-frame scripted smoke run + Physics Lab trace check, and assembles [Captures/review.jpg](Captures/review.jpg).
- `Tools/unity.sh movieqa` checks cancellation, three offline camera exports and restoration of the paused run in the built Mac player.
- `Tools/unity.sh pov` records a 36-second, six-shot first-person run with stereo game audio to `Captures/FirstPerson.mp4` using FFmpeg. See the [shot list and review guide](Documentation/FirstPerson.md#review-the-recordings).
- `Tools/unity.sh goldrun [w] [h] [preset]` runs the permanent 3–5+ minute Gold-Standard first-person benchmark descent from Mount Juniper Summit (`3,637 m`) down Upper Juniper Express, Juniper Boulevard, Juniper Junction, and Cascade Gorge toward Juniper Base (`1,758 m`), saving chronological screenshots under `Captures/GoldRun/` alongside slope distribution and frame-pacing metrics.
- `Tools/unity.sh perfbench <w> <h> <preset> [-backcountryUncapped] [-backcountrySaveFrames]` runs the permanent 6-route matched FreeExplore standalone Metal benchmark (ridge high-speed, Spruce Glades, Glacier Cirque bowl, Bumps Alley moguls, summit descent, ridge chase) with per-subsystem CPU/GPU/streaming/GC/draw/triangle CSV summaries under `Captures/PerfBench/`.
- `Tools/unity.sh endurance <minutes> <w> <h> <preset>` runs a continuous multi-route sustained endurance benchmark (e.g., 30 minutes) logging per-minute pacing, active CPU/GPU ms, streaming ceilings, memory, GC, and Adaptive stability to `Captures/Endurance/`.
- `Tools/unity.sh worldqa` runs a 20-frame tour of the trail map, peaks, bowls, junctions, terrain park, glades, base areas, lift corridor, aerial overview and both back valleys.
- `Tools/unity.sh bench <w> <h> <preset> [-backcountryUncapped]` runs the legacy 6-scenario standalone Metal benchmark across groomed high-speed, dense Spruce Glades, Timberline Cut, rocky West Bowl, Bumps Alley moguls, and sustained descent.
- `Tools/unity.sh lodqa <dir>` captures a 6-distance telephoto approach sequence (`215 m → 18 m`) targeting the same conifer to verify zero-pop LOD silhouette, branch, and snow consistency across `LOD2 → LOD1 → LOD0`.
- `Tools/unity.sh envqa` runs an automated 11-frame Environmental Test Area visual QA capture comparing conifer snow architectures side-by-side, sunlit, backlit and underside canopy inspection, and front/180°-rear/oblique-side 360° watertight rock gallery shots.
- `Tools/unity.sh scenic` runs an automated 18-frame visual QA tour covering the Main Menu, Mountain Selection topographic map, Settings, First-Person Summit/Carve/Look-Down/Glades, Pause Menu, West Cirque Bowl, Timberline Cut, Ski Touring, On-Foot Bootpacking, and a HUD-free skier sequence through a carve, jump, landing, and orbit.
- `Tools/unity.sh profile` measures real-time Metal frame intervals on Apple Silicon (chase + first-person).

See [verification notes](Documentation/Verification.md) for individual commands and review criteria.

## Project map

- [Scripts](Assets/Backcountry/Scripts) contains the skiing/traversal motor (`Skiing/`), 8.2 km world loader, quadtree multi-LOD terrain streamer, 42 km Grand Teton DEM range & cell-streamed GPU-instanced forest and chairlifts (`World/`), split-mesh first-person/third-person skier controller, camera, diamond-dust atmosphere, stereo procedural audio, tracks, spray, trail-difficulty/telemetry HUD & zoomable trail-map Menu/Settings system (`Presentation/`), `GameSettings`, `VisualsConfig`, `GraphicsQuality`, and `SkiRun`.
- [Art](Assets/Backcountry/Art) contains custom URP HLSL shaders (`SnowTerrain`, `AlpineBuilding`, `ConiferFoliage`, `ConiferSnow`, `ConiferBark`, `AlpineRock`, `EquipmentPBR`, `SkiTopsheet`, `SkiTracks`, `SnowSpray`, `Daybreak`, `Atmosphere.hlsl`), CC0 Poly Haven 2K PBR maps & procedural snow/branch textures, `WorldHeightmap.bytes` / `WorldMaskmap.bytes` / `WorldTrailmap.bytes` / `WorldMasterPlan.json` / `GrandTetonDEM_512.bytes`, and Blender-authored conifer, rock, skier & alpine resort architecture FBX meshes (see [Models README](Assets/Backcountry/Art/Models/README.md) and [Mountain Master Plan](Documentation/MountainMasterPlan.md)).
- [Settings](Assets/Settings) contains Unity's URP HDR + SSAO (`PC_Renderer`), AgX Tonemapping, Camera+Object Motion Blur, Vignette, Bloom & Color Adjustments (`DefaultVolumeProfile`). [Packages](Packages) pins package versions.
- [Tests](Assets/Backcountry/Tests) and [Tools](Tools) cover simulation regressions, native player verification, and reproducible Python/Blender asset pipelines.
- [AGENTS.md](AGENTS.md), [ROADMAP.md](ROADMAP.md), and [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) provide full implementation context and handover history.
