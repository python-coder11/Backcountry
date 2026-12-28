# Backcountry

An open-mountain first- and third-person alpine skiing and backcountry exploration game built in Unity 6 URP for Apple Silicon macOS (and future desktop/console platforms). **v0.3 establishes the photographic alpine visual foundation (ACES Filmic HDR, blazing low alpine sun, real USGS Grand Teton 16-bit DEM distant range, CC0 Poly Haven 2K PBR scans, 3-layer snow-draped winter conifers), a continuous skinned humanoid freeride skier & graphic equipment rig, an interconnected open-world mountain slice, and multi-state backcountry traversal (`AlpineSkiing`, `SkiTouring`, `OnFoot`).**

**Juniper Massif** spans a continuous 1.04 km × 1.72 km playable alpine vertical slice framed by an 18.4 km Grand Teton DEM mountain panorama. Drop down the wide groomed **Juniper Boulevard**, dive into the **West Cirque Powder Bowl**, weave through **Spruce Glades** or the narrower forested **Timberline Cut**, tackle **Bumps Alley** moguls, or strap on climbing skins (`B`) / strap your skis diagonally to your pack (`E`) to tour and bootpack uphill across ridgelines.

![Carving through Juniper Massif in the native Mac Metal player](Documentation/JuniperRidge.png)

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
| A / D or ← / → | Left stick X | Carve, pivot at low speed, or steer uphill/on-foot |
| S or ↓ | LT | Brake, hold a stop, or tighten steep skid turns |
| Space | A | Jump / backcountry jump turn / scramble hop |
| B | — | Toggle **Ski Touring** climbing skins (uphill traversal) |
| E | — | Toggle **Bootpack / On Foot** (skis strapped to pack) |
| 1 – 6 | — | Jump to mountain spawns (Summit, West Bowl, Timberline Cut, Spruce Glades, Bumps Alley, Valley Base) |
| C | Right stick click | Switch between chase and first person |
| Right drag | Right stick | Look around. Release to recenter |
| Scroll | — | Change chase distance |
| Esc | Start | Pause or resume |
| R | Y | Restart at the selected spawn |
| T | X | Switch between Juniper Massif and the Physics Lab course |
| [ / ] | D-pad left / right | Cycle the nine Physics Lab starts |
| F2 | D-pad down | Toggle the Physics Lab panel |
| F3 | D-pad up | Toggle live physics & FPS diagnostics |
| F4 | — | Start or stop 120 Hz telemetry recording |
| F5 | — | Cycle graphics quality preset (`Low` / `Medium` / `High`) |
| ⌘ Q | — | Quit the Mac player |

The gamepad stick and triggers are analog. The speed display reads km/h. Losing focus pauses the run. Edit [Controls.inputactions](Assets/Backcountry/Settings/Controls.inputactions) in Unity to rebind gameplay actions.

## Physics Lab

Press **T** to enter the test area, **]** to select Moderate, and **F2** to open tuning. Save a baseline to A, change one parameter, save B, and compare a trial. The lab supports eighteen fixed-input scripts and exports local 120 Hz CSV traces with JSON tuning snapshots. See the [playtest guide](Documentation/PhysicsLab.md) for tuning notes.

![Live A/B comparison of linked turns](Documentation/PhysicsLab.png)

## Verify & Visual QA

Close the project in the editor before using batch mode. With a logged-in graphical Mac session:

- `Tools/unity.sh verify` runs all 18 Edit Mode and 4 Play Mode tests, builds the strict arm64 Mac player, plays the 10-frame scripted smoke run + Physics Lab trace check, and assembles [Captures/review.jpg](Captures/review.jpg).
- `Tools/unity.sh scenic` runs an automated 8-frame visual QA tour across West Cirque Bowl, Timberline Cut, Spruce Glades, Bumps Alley, Ski Touring, On-Foot Bootpacking, First-Person, and Skier Close-up.
- `Tools/unity.sh profile` measures real-time Metal frame intervals on Apple Silicon (chase + first-person).

See [verification notes](Documentation/Verification.md) for individual commands and review criteria.

## Project map

- [Scripts](Assets/Backcountry/Scripts) contains the skiing/traversal motor (`Skiing/`), open-world massif, Grand Teton DEM range & GPU-instanced forest (`World/`), continuous skinned 2-bone IK skier controller, cameras, tracks, spray & HUD (`Presentation/`), `VisualsConfig`, `GraphicsQuality`, and `SkiRun`.
- [Art](Assets/Backcountry/Art) contains custom URP HLSL shaders (`SnowTerrain`, `ConiferFoliage`, `ConiferSnow`, `ConiferBark`, `AlpineRock`, `EquipmentPBR`, `SkiTopsheet`, `SkiTracks`, `SnowSpray`, `Daybreak`, `Atmosphere.hlsl`), CC0 Poly Haven 2K PBR maps & procedural snow/branch textures, real 16-bit Grand Teton DEM elevation data, and Blender-authored FBX meshes (see [Models README](Assets/Backcountry/Art/Models/README.md)).
- [Settings](Assets/Settings) contains Unity's URP HDR + ACES Filmic Tonemapping, Bloom & Split Toning assets. [Packages](Packages) pins package versions.
- [Tests](Assets/Backcountry/Tests) and [Tools](Tools) cover simulation regressions, native player verification, and reproducible Python/Blender asset pipelines.
- [AGENTS.md](AGENTS.md), [ROADMAP.md](ROADMAP.md), and [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) provide full implementation context and handover history.
