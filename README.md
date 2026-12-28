# Backcountry

A third-person skiing prototype for Apple Silicon Macs. **Juniper Ridge** drops about 467 m over 1,280 m of downhill travel along the Z axis. Follow the orange poles, try linking short turns across the groomed lane, or explore the fir glades. A straight run from the summit clears the trees.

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

| Input | Action |
| --- | --- |
| W or ↑ | Start, then hold to tuck and reduce drag |
| A / D or ← / → | Set an edge and carve. Release to drift back toward the fall line |
| S or ↓ | Brake. Hold to stay stopped on a slope |
| Space | Jump. Land before jumping again |
| Right mouse drag | Look around. Release to recenter |
| Scroll | Change chase distance |
| Esc | Pause or resume |
| R | Reset to the summit, including after a tree hit or finish |
| ⌘ Q | Quit the Mac player |

The speed display reads km/h. The line under the run name tracks downhill progress. Losing focus pauses an active run.

## Verify

Close the project in the editor before using batch mode. With a logged-in graphical Mac session, run `Tools/unity.sh verify` to test, build, play a scripted run, and assemble [the review sheet](Captures/review.jpg). The sheet uses Python 3 with Pillow 9.1 or newer. The game and Unity tests have no Python dependency. See [verification notes](Documentation/Verification.md) for individual commands and review criteria.

## Project map

- [Scripts](Assets/Backcountry/Scripts) contains the skiing model, terrain, camera, skier, HUD and run lifecycle.
- [Art](Assets/Backcountry/Art) contains URP shaders, materials and a home for authored models. [Audio](Assets/Backcountry/Audio) is reserved for future sound.
- [Settings](Assets/Settings) contains Unity's URP assets. [Packages](Packages) pins package versions.
- [Tests](Assets/Backcountry/Tests/Editor) and [Tools](Tools) cover the simulation and native player workflow.
- [AGENTS.md](AGENTS.md), [ROADMAP.md](ROADMAP.md) and [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) provide implementation context and priorities.

This slice uses original procedural art, a single snow response, static daylight and a bounded test slope. It is silent. Trees stop the run on contact. Ski support follows the snow except during a jump. Natural crest takeoffs, different snow types, lifts, weather and a continuous open mountain remain future work.

## Contributing

Use [GitHub issues](https://github.com/python-coder11/Backcountry/issues) to coordinate tasks. See [the multi-agent workflow](AGENTS.md#concurrent-work-on-github) for isolated Unity worktrees and pull requests.
