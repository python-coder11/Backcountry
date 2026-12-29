# Backcountry

An open-world **first-person-primary** alpine skiing and backcountry exploration game built in Unity 6 URP for Apple Silicon macOS (and future desktop/console platforms). **v0.7 expands Backcountry into the massive 8.2 × 8.2 km (`67.1 km²`) Juniper–Cascade Alpine Range with 1,771 m of vertical relief, 6 distinct peaks, 10 glacial bowls, 48 named groomed ski runs (`113.1 km`), 12 off-piste backcountry regions, 2 playable freestyle terrain parks, continuous 5–7 km peak-to-village descents, cohesive Pacific-Northwest timber-and-stone resort villages and lift corridors, quadtree multi-LOD terrain/forest streaming, and an interactive zoomable trail map.**

Stand at **Glacier Horn Summit** (`3,745 m`) or **Mount Juniper Summit** (`3,605 m`), look across the entire mountain range framed by a seamless **42 × 42 km** USGS Grand Teton 16-bit DEM panorama, and ski uninterrupted for 6+ minutes through exposed alpine bowls, evergreen glades, and sculpted terrain parks all the way into **Juniper Base Village** (`1,974 m`) or **Silverhorn Base Village** (`2,145 m`).

![Glacier Horn Summit 3,745 m panorama across the Juniper–Cascade Alpine Range](Documentation/WorldGlacierPanorama.png)

![Interactive 8.2 km Mountain Selection & Zoomable Ski Trail Map](Documentation/WorldTrailMap.png)

![Juniper Base Village arrival plaza, Grand Lodge, chalets & trail kiosk](Documentation/WorldBaseVillage.png)

![High aerial overview of the 8.2 × 8.2 km Juniper–Cascade Alpine Range](Documentation/WorldAerialMassif.png)

![First-person carving on Juniper Ridge in the native Mac Metal player](Documentation/FirstPersonCarve.png)

The skier uses one pose in both views. Press **H** for a clear view, hold **W** to tuck, and steer with **A** or **D**. Drag down with the right mouse button to see the gloves and ski edges. Press **C** and scroll in for a closer look at the skier.

## v0.8 skiing and immersion

Try West Cirque in chase view, then look down in Spruce Glades and compare the ski tips with the Physics Lab ice start. Turn back across your line to see the paired trenches. A stop leaves a wide scrape, a jump breaks the tracks, and walking leaves individual boot marks. The most recent 8,192 marks survive mountain restarts until you enter Practice or close the game.

Under **Settings → Camera**, adjust movement, speed FOV and snow particle density. Goggle tint and temporary powder mist are opt-in. **Graphics** controls motion blur. **Audio** separates wind, snow contact, surroundings and equipment. **Controls** sets vibration on supported gamepads (35% by default, zero disables it).

See [immersion notes and replay guide](Documentation/Immersion.md) for the contact model, footage references, test route and limitations.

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
| 1 – 9, 0 | — | Quick-drop across classic Juniper runs, Mount Juniper Summit, Glacier Horn, Silverhorn Peak, and Juniper Base Village |
| C | Right stick click | Switch between **First-Person** (primary) and **Third-Person** |
| H | — | Toggle Hide Gameplay HUD |
| M | — | Open interactive zoomable/pannable 8.2 km Mountain Selection & Ski Trail Map (14 drop zones) |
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

For 4K output, select **Borderless** and **3840 × 2160 (4K)** with **Adaptive** enabled. The latest [M5 measurements](DEVELOPMENT_LOG.md#tests-and-measurements) cover 1080p benchmarks and a 720p frame-pacing sample. Frame times vary with terrain, render scale and load.

## Free ski movement

Try **W** to push off, then release and hold a traverse. Feather **S** while steering for a skid. Hold **Left Shift** to pivot faster, then release it to set the edges. For a switch landing, hold Shift for a third of a second, tap Space, then steer hard for just under half a second in the air. Let go and let the spin coast. Keep W held through takeoff for a flat spin. To flip, release W first and press it again in the air with Shift. Slow below 5.5 m/s on the ground to change equipment.

Settings → Controls swaps the pivot and grab bindings and adjusts landing tolerance. **T / X** opens Practice with the same movement as Free Ski. **F6** restarts with diagnostics. [Movement test routes and design](Documentation/PhysicsLab.md#free-ski-movement) cover the mountain and lab.

## Physics Lab

Press **T** to enter the test area, **]** to select Moderate, and **F2** to open tuning. Save a baseline to A, change one parameter, save B, and compare a trial. The lab supports eighteen fixed-input scripts and exports local 120 Hz CSV traces with JSON tuning snapshots. See the [playtest guide](Documentation/PhysicsLab.md) for tuning notes.

![Live A/B comparison of linked turns](Documentation/PhysicsLab.png)

## Verify & Visual QA

Close the project in the editor before using batch mode. With a logged-in graphical Mac session:

- `Tools/unity.sh verify` runs all 33 Edit Mode and 9 Play Mode tests, builds the strict arm64 Mac player, plays the 10-frame scripted smoke run + Physics Lab trace check, and assembles [Captures/review.jpg](Captures/review.jpg).
- `Tools/unity.sh worldqa` runs an automated 16-frame open-world visual QA tour covering the zoomable 8.2 km trail map, all major peaks and bowls, Mid-Mountain Lodge, Cascade Terrain Park, Cedar Crest glades, Silverhorn & Juniper Base Villages, remote backcountry cabins, chairlift corridors, and the high aerial massif overview.
- `Tools/unity.sh bench <w> <h> <preset> [-backcountryUncapped]` runs a repeatable 6-scenario standalone Metal benchmark across groomed high-speed, dense Spruce Glades, Timberline Cut, rocky West Bowl, Bumps Alley moguls, and sustained descent, reporting avg FPS, 1% low, p50/p95/p99/max ms, CPU/GPU/render-thread/physics ms, draw calls, triangles, memory, GC, and active forest LOD counts.
- `Tools/unity.sh lodqa <dir>` captures a 6-distance telephoto approach sequence (`215 m → 18 m`) targeting the same conifer to verify zero-pop LOD silhouette, branch, and snow consistency across `LOD2 → LOD1 → LOD0`.
- `Tools/unity.sh envqa` runs an automated 11-frame Environmental Test Area visual QA capture comparing conifer snow architectures side-by-side, sunlit, backlit and underside canopy inspection, and front/180°-rear/oblique-side 360° watertight rock gallery shots.
- `Tools/unity.sh scenic` runs an automated 18-frame visual QA tour covering the Main Menu, Mountain Selection topographic map, Settings, First-Person Summit/Carve/Look-Down/Glades, Pause Menu, West Cirque Bowl, Timberline Cut, Ski Touring, On-Foot Bootpacking, and a HUD-free skier sequence through a carve, jump, landing, and orbit.
- `Tools/unity.sh immersion` records a 33-second, 11-shot 720p gameplay reel with stereo sound using the current build and FFmpeg.
- `Tools/unity.sh profile` measures real-time Metal frame intervals on Apple Silicon (chase + first-person).

See [verification notes](Documentation/Verification.md) for individual commands and review criteria.

## Project map

- [Scripts](Assets/Backcountry/Scripts) contains the skiing/traversal motor (`Skiing/`), 8.2 km world loader, quadtree multi-LOD terrain streamer, 42 km Grand Teton DEM range & cell-streamed GPU-instanced forest/architecture (`World/`), split-mesh first-person/third-person skier controller, camera, diamond-dust atmosphere, stereo procedural audio, tracks, spray, trail-difficulty/telemetry HUD & zoomable trail-map Menu/Settings system (`Presentation/`), `GameSettings`, `VisualsConfig`, `GraphicsQuality`, and `SkiRun`.
- [Art](Assets/Backcountry/Art) contains custom URP HLSL shaders (`SnowTerrain`, `AlpineBuilding`, `ConiferFoliage`, `ConiferSnow`, `ConiferBark`, `AlpineRock`, `EquipmentPBR`, `SkiTopsheet`, `SkiTracks`, `SnowSpray`, `Daybreak`, `Atmosphere.hlsl`), CC0 Poly Haven 2K PBR maps & procedural snow/branch textures, `WorldHeightmap.bytes` / `WorldMaskmap.bytes` / `WorldTrailmap.bytes` / `WorldMasterPlan.json` / `GrandTetonDEM_512.bytes`, and Blender-authored conifer, rock, skier & alpine resort architecture FBX meshes (see [Models README](Assets/Backcountry/Art/Models/README.md) and [Mountain Master Plan](Documentation/MountainMasterPlan.md)).
- [Settings](Assets/Settings) contains Unity's URP HDR + SSAO (`PC_Renderer`), ACES Filmic Tonemapping, Motion Blur, Vignette, Bloom & Split Toning (`DefaultVolumeProfile`). [Packages](Packages) pins package versions.
- [Tests](Assets/Backcountry/Tests) and [Tools](Tools) cover simulation regressions, native player verification, and reproducible Python/Blender asset pipelines.
- [AGENTS.md](AGENTS.md), [ROADMAP.md](ROADMAP.md), and [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) provide full implementation context and handover history.
