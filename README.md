# Backcountry

A first- and third-person skiing prototype with an Apple Silicon Mac build. **v0.2 is in playtesting and awaits human approval.** **Juniper Ridge** drops about 467 m over 1,280 m of downhill travel along the Z axis. Follow the orange poles, try linking short turns across the groomed lane, or explore the fir glades. A straight run from the summit clears the trees.

![Carving through Juniper Ridge in the native Mac player](Documentation/JuniperRidge.png)

## Play

On the development Mac, open [Backcountry.app](Builds/Backcountry.app) in Finder. The build stays local. On a fresh checkout, install Git LFS and Unity **6000.7.1f1** with Mac Build Support, then run the following from the repository root.

```sh
git lfs install --local
git lfs pull
Tools/unity.sh build
open Builds/Backcountry.app
```

For Play Mode, add the repository root in Unity Hub, open [JuniperRidge.unity](Assets/Backcountry/Scenes/JuniperRidge.unity), and press Play. The scene contains the main camera, directional light and run controller. The snow, trees, ridges and skier appear at runtime. Focus the Game view for input.

| Keyboard and mouse | Xbox-style gamepad | Action |
| --- | --- | --- |
| W or ↑ | RT | Push off and tuck |
| A / D or ← / → | Left stick X | Set an edge. Release to ease toward downhill |
| S or ↓ | LT | Brake and hold a stop |
| Space | A | Jump. In air, steer the skis to prepare for landing |
| C | Right stick click | Switch between chase and first person |
| Right drag | Right stick | Look around. Release to recenter |
| Scroll | — | Change chase distance |
| Esc | Start | Pause or resume |
| R | Y | Restart at the selected start |
| T | X | Switch between Juniper Ridge and the Physics Lab course |
| [ / ] | D-pad left / right | Cycle the nine lab starts |
| F2 | D-pad down | Toggle the development panel |
| F3 | D-pad up | Toggle diagnostics |
| F4 | — | Start or stop telemetry recording |
| ⌘ Q | — | Quit the Mac player |

The gamepad stick and triggers are analog. The speed display reads km/h. Losing focus pauses the run. Edit [Controls.inputactions](Assets/Backcountry/Settings/Controls.inputactions) in Unity to rebind gameplay actions. Adjust steering, pointer sensitivity and stick speed on the scene's SkiRun component. In-game prompts describe the defaults.

## Physics Lab

Press **T** to enter the test area, **]** to select Moderate and **F2** to open tuning. Save a baseline to A, change one parameter, save B and compare a trial. Use the mouse or Tab, minus, equals and Enter inside the panel. The lab supports eighteen scripts and exports local 120 Hz CSV traces with JSON tuning snapshots. See the [playtest guide](Documentation/PhysicsLab.md) for what to change and how to report a run.

![Live A/B comparison of linked turns](Documentation/PhysicsLab.png)

## Verify

Close the project in the editor before using batch mode. With a logged-in graphical Mac session, run `Tools/unity.sh verify` to run Edit Mode and Play Mode tests, build, play a scripted run, and assemble [the review sheet](Captures/review.jpg). The sheet uses Python 3 with Pillow 9.1 or newer. The game and Unity tests have no Python dependency. See [verification notes](Documentation/Verification.md) for individual commands and review criteria.

## Project map

- [Scripts](Assets/Backcountry/Scripts) contains the skiing model, terrain, camera, skier, HUD and run lifecycle.
- [Art](Assets/Backcountry/Art) contains URP shaders, materials and a home for authored models. [Audio](Assets/Backcountry/Audio) is reserved for future sound.
- [Settings](Assets/Settings) contains Unity's URP assets. [Packages](Packages) pins package versions.
- [Tests](Assets/Backcountry/Tests) and [Tools](Tools) cover the simulation and native player workflow.
- [AGENTS.md](AGENTS.md), [ROADMAP.md](ROADMAP.md) and [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) provide implementation context and priorities.

The prototype uses original procedural art and static daylight. Procedural wind and ski noise follow speed, contact, load and slip. Tree trunks and the lateral boundary stop the run. Snow and camera behavior still need subjective review, including on a physical controller. Run `Tools/unity.sh profile` after the build to measure real frame intervals on the local Mac.

## Contributing

Use [GitHub issues](https://github.com/python-coder11/Backcountry/issues) to coordinate tasks. See [the multi-agent workflow](AGENTS.md#concurrent-work-on-github) for isolated Unity worktrees and pull requests.
