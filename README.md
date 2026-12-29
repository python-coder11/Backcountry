# Backcountry

An open-mountain **first-person-primary** alpine skiing and backcountry exploration game built in Unity 6 URP for Apple Silicon macOS (and future desktop/console platforms). **v0.4 transforms Backcountry into a cohesive launch-ready game experience with a live cinematic Main Menu, interactive topographic Mountain Selection, persistent Settings, reconstructed eye-level first-person skiing with visible freeride skis/gloves/sleeves, URP SSAO + Motion Blur + Reflection Probe rendering, animated alpine clouds, sunlit spindrift, winter understory props, and multi-layered stereo procedural alpine audio.**

**Juniper Massif** spans a continuous 1.04 km × 1.72 km playable alpine vertical slice framed by an 18.4 km real-world USGS Grand Teton 16-bit DEM panorama. Launch into the Main Menu, choose any of six interconnected starting areas on the topographic map (**Juniper Summit**, **West Cirque Bowl**, **Timberline Cut**, **Spruce Glades**, **Bumps Alley**, or **Alpine Valley Base**), or resume your last session via **Continue**.

![Backcountry v0.4 live cinematic Main Menu](Documentation/MainMenu.png)

![First-person carving on Juniper Summit in the native Mac Metal player](Documentation/FirstPersonCarve.png)

![Third-person carving across Juniper Massif](Documentation/JuniperRidge.png)

The skier uses one pose in both views. Press **H** for a clear view, hold **W** to tuck, and steer with **A** or **D**. Drag down with the right mouse button to see the gloves and ski edges. Press **C** and scroll in for a closer look at the skier.

## Play

On the development Mac, open [Backcountry.app](Builds/Backcountry.app) in Finder. The build stays local. On a fresh checkout, install Git LFS and Unity **6000.7.1f1** with Mac Build Support, then run the following from the repository root:

```sh
git lfs install --local
git lfs pull
Tools/unity.sh build
open Builds/Backcountry.app
```

For Play Mode, add the repository root in Unity Hub, open [JuniperRidge.unity](Assets/Backcountry/Scenes/JuniperRidge.unity), and press Play. Focus the Game view for input.

| Keyboard and mouse | Xbox-style gamepad | Action |
| --- | --- | --- |
| W or ↑ | RT | Push off, pole on flats, tuck, or climb uphill |
| A / D or ← / → | Left stick X | Carve with light input, pivot with full input, or steer uphill/on-foot |
| S or ↓ | LT | Brake, hold a stop, or tighten steep skid turns |
| Space | A | Jump / backcountry jump turn / scramble hop |
| Left Shift | LB | Load before jumping, pivot on snow, accelerate spins with steering in air |
| Q | RB | Hold for a two-hand grab, release before touchdown |
| Shift + W / S after neutral | LB + RT / LT after neutral | Front / back rotation in air |
| S + steer at walking pace | LT + steer | Step sideways. Face across the hill to step uphill |
| B | B | Toggle **Ski Touring** climbing skins (uphill traversal) |
| E | L3 | Toggle **Bootpack / On Foot** (skis strapped to pack) |
| 1 – 6 | — | Jump to mountain spawns (Summit, West Bowl, Timberline Cut, Spruce Glades, Bumps Alley, Valley Base) |
| C | Right stick click | Switch between **First-Person** (primary) and **Third-Person** |
| H | — | Toggle Hide Gameplay HUD |
| M | — | Open Mountain Selection & Topographic Map |
| Right drag | Right stick | Free-look (including glancing down at skis & boots). Release to recenter |
| Scroll | — | Change third-person chase distance |
| Esc | Start | Open Pause Menu (Resume, Respawn, Mountain Selection, Settings, Main Menu, Quit) |
| R | Y | Restart at the selected spawn |
| T | X | Switch between Juniper Massif and the Physics Lab course |
| [ / ] | D-pad left / right | Cycle the nine Physics Lab starts |
| F2 | D-pad down | Toggle the Physics Lab panel |
| F3 | D-pad up | Toggle Developer Diagnostics (`FPS`, 1% low, frame-time graph, CPU/GPU ms, draws/tris, LOD counts, physics telemetry) |
| F4 | — | Start or stop 120 Hz telemetry recording |
| F5 | — | Cycle graphics quality preset (`Performance` / `Balanced` / `High` / `Ultra` / `Adaptive`) |
| ⌘ Q | — | Quit the Mac player |

The gamepad stick and triggers are analog. The speed display reads km/h. Losing focus pauses the run. Edit [Controls.inputactions](Assets/Backcountry/Settings/Controls.inputactions) in Unity to rebind gameplay actions.

## 4K & Adaptive Graphics on Mac

In **Settings → Graphics**, **Adaptive** is the recommended default on Apple Silicon (targeting a smooth 60 FPS with automatic GPU/CPU bottleneck detection, smart Retina/4K initial render-scale protection, hysteresis, and gradual quality recovery). Static presets (**Performance**, **Balanced**, **High**, **Ultra**) scale URP render scale, shadow cascades/resolution, SSAO, MSAA, tree shadow casting, atmosphere octaves, and vegetation LOD bias.

For 4K output, select **Borderless** and **3840 × 2160 (4K)** with **Adaptive** enabled (which dynamically holds ~55–72 FPS by stepping render scale down cleanly under heavy GPU load without ever compromising skiing physics or controls), or **2560 × 1440** with **Adaptive** for locked >60 FPS (`71–82 FPS` uncapped headroom across all mountain zones).

## Free ski movement

Try **W** to push off, then release and hold a traverse. Feather **S** while steering for a skid. Hold **Left Shift** to pivot faster, then release it to set the edges. For a switch landing, hold Shift for a third of a second, tap Space, then steer hard for just under half a second in the air. Let go and let the spin coast. Keep W held through takeoff for a flat spin. To flip, release W first and press it again in the air with Shift. Slow below 5.5 m/s on the ground to change equipment.

Settings → Controls swaps the pivot and grab bindings and adjusts landing tolerance. **T / X** opens Practice with the same movement as Free Ski. **F6** restarts with diagnostics. [Movement test routes and design](Documentation/PhysicsLab.md#free-ski-movement) cover the mountain and lab.

## Physics Lab

Press **T** to enter the test area, **]** to select Moderate, and **F2** to open tuning. Save a baseline to A, change one parameter, save B, and compare a trial. The lab supports eighteen fixed-input scripts and exports local 120 Hz CSV traces with JSON tuning snapshots. See the [playtest guide](Documentation/PhysicsLab.md) for tuning notes.

![Live A/B comparison of linked turns](Documentation/PhysicsLab.png)

## Verify & Visual QA

Close the project in the editor before using batch mode. With a logged-in graphical Mac session:

- `Tools/unity.sh verify` runs all 28 Edit Mode and 7 Play Mode tests, builds the strict arm64 Mac player, plays the 10-frame scripted smoke run + Physics Lab trace check, and assembles [Captures/review.jpg](Captures/review.jpg).
- `Tools/unity.sh bench <w> <h> <preset> [-backcountryUncapped]` runs a repeatable 6-scenario standalone Metal benchmark across groomed high-speed, dense Spruce Glades, Timberline Cut, rocky West Bowl, Bumps Alley moguls, and sustained descent, reporting avg FPS, 1% low, p50/p95/p99/max ms, CPU/GPU/render-thread/physics ms, draw calls, triangles, memory, GC, and active forest LOD counts.
- `Tools/unity.sh lodqa <dir>` captures a 6-distance telephoto approach sequence (`215 m → 18 m`) targeting the same conifer to verify zero-pop LOD silhouette, branch, and snow consistency across `LOD2 → LOD1 → LOD0`.
- `Tools/unity.sh envqa` runs an automated 11-frame Environmental Test Area visual QA capture comparing conifer snow architectures side-by-side, sunlit, backlit and underside canopy inspection, and front/180°-rear/oblique-side 360° watertight rock gallery shots.
- `Tools/unity.sh scenic` runs an automated 18-frame visual QA tour covering the Main Menu, Mountain Selection topographic map, Settings, First-Person Summit/Carve/Look-Down/Glades, Pause Menu, West Cirque Bowl, Timberline Cut, Ski Touring, On-Foot Bootpacking, and a HUD-free skier sequence through a carve, jump, landing, and orbit.
- `Tools/unity.sh profile` measures real-time Metal frame intervals on Apple Silicon (chase + first-person).

See [verification notes](Documentation/Verification.md) for individual commands and review criteria.

## Project map

- [Scripts](Assets/Backcountry/Scripts) contains the skiing/traversal motor (`Skiing/`), open-world massif, Grand Teton DEM range & GPU-instanced forest/understory (`World/`), split-mesh first-person/third-person skier controller, camera, diamond-dust atmosphere, stereo procedural audio, tracks, spray, minimal compass HUD & Menu/Settings system (`Presentation/`), `GameSettings`, `VisualsConfig`, `GraphicsQuality`, and `SkiRun`.
- [Art](Assets/Backcountry/Art) contains custom URP HLSL shaders (`SnowTerrain`, `ConiferFoliage`, `ConiferSnow`, `ConiferBark`, `AlpineRock`, `EquipmentPBR`, `SkiTopsheet`, `SkiTracks`, `SnowSpray`, `Daybreak`, `Atmosphere.hlsl`), CC0 Poly Haven 2K PBR maps & procedural snow/branch textures, real 16-bit Grand Teton DEM elevation data, and Blender-authored FBX meshes (see [Models README](Assets/Backcountry/Art/Models/README.md)).
- [Settings](Assets/Settings) contains Unity's URP HDR + SSAO (`PC_Renderer`), ACES Filmic Tonemapping, Motion Blur, Vignette, Bloom & Split Toning (`DefaultVolumeProfile`). [Packages](Packages) pins package versions.
- [Tests](Assets/Backcountry/Tests) and [Tools](Tools) cover simulation regressions, native player verification, and reproducible Python/Blender asset pipelines.
- [AGENTS.md](AGENTS.md), [ROADMAP.md](ROADMAP.md), and [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) provide full implementation context and handover history.
