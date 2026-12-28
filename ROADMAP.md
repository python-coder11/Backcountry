# Backcountry roadmap

## Playable baseline

Juniper Ridge provides a complete descent, restart, glades, speed readout, orbit camera, a native Mac build and reproducible captures. Keep this run available as a regression course.

## v0.2 · Core skiing — awaiting human approval

The lab, analog inputs, both cameras, surface profiles, telemetry and repeatable regressions are available for iteration. Keep Juniper Ridge as the baseline and follow the [playtest rounds](Documentation/PhysicsLab.md#feedback-rounds).

- Compare A and B on turn entry, speed control, weight transfer, release and momentum. Reduce assistance if the skier feels steered by the game.
- Repeat on packed snow, powder, ice, rollers, moguls, banks and both jump lips. Check camera comfort and visibility in trees.
- Try keyboard, mouse, trackpad and physical Xbox-compatible controllers. Check dead zones, trigger travel, jump buffering and pause/resume. Profile a longer interactive session on Apple Silicon.
- Save the preferred settings and evidence, rerun verification and record the maintainer's explicit gameplay decision.

**Gate** — Keep v0.2 open until the regression suite passes, technical behavior is stable and the maintainer explicitly approves the skiing experience. Do not begin v0.3 before approval.

## Later backlog — on hold

Consider speed-driven sound, spray, skier articulation and camera obstruction handling after the gate. Broader work below remains deferred.

### Build a small ski area

- Add selectable lines and a real runout. Extend the lab snow responses to the new terrain.
- Stage one working chairlift with safe boarding, unloading and a return loop. Stream terrain and trees only once profiling indicates the need.
- Start a Blender asset pipeline with scale references, collision proxies and measured levels of detail. Record origins and licenses for external assets.

Exit when a player can ski multiple distinct routes, ride back up and repeat without resetting.

### Extend the mountain

Profile sustained performance on the M5 Air before expanding the map. Develop snow shading, layered forest detail, rock, atmospheric perspective and weather against identical capture locations. Add weather-dependent visibility, surface variation and route finding one system at a time.
