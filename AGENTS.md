# Working on Backcountry

Start with [README.md](README.md), [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) and [ROADMAP.md](ROADMAP.md). Check `git status --short` first and preserve local work. This repository root is the Unity project. Use Unity 6000.7.1f1, URP and the built-in Input System packages pinned in Packages. Keep paid services and third-party runtime dependencies out of the baseline.

**v0.2 is in playtesting.** Keep work on core skiing until the maintainer explicitly approves the gameplay. Do not start v0.3 before approval. Use [the lab guide](Documentation/PhysicsLab.md) to collect comparable feedback.

## Where to change behavior

| Concern | Entry point in Assets/Backcountry |
| --- | --- |
| Playable scene and references | Scenes/JuniperRidge.unity |
| Run phases, input buffering, fixed ticks and pose interpolation | Scripts/SkiRun.cs |
| Drag, edge response, gravity and jump impulse | Scripts/Skiing/SkiMotor.cs |
| Default ski and surface settings | Settings/SkiTuning.asset and Scripts/Skiing/SkiTuning.cs |
| Gameplay bindings and sensitivity | Settings/Controls.inputactions and the SkiRun component |
| Spray, procedural wind and ski contact | Scripts/Presentation/SnowSpray.cs and SkiSound.cs |
| Lab presets, recording, comparisons and UI | Scripts/PhysicsLab.cs, Scripts/Skiing/SkiTrial.cs, Telemetry.cs and Scripts/Presentation/RunHud.cs |
| Practice terrain and starts | Scripts/World/Practice.cs |
| Snow sampling and geometry | Scripts/World/Snowfield.cs and Mountain.cs |
| Chase controls, rig, tracks and HUD | Scripts/Presentation |
| Player input replay and capture assertions | Scripts/Presentation/RunCapture.cs |
| Native arm64 build | Editor/MacBuild.cs |
| Physics regression cases | Tests/Editor/SkiTests.cs |
| Scene and virtual gamepad tests | Tests/PlayMode/RunTests.cs |

Use meters, seconds, +Y up and +Z downhill. Keep the scene's Juniper Ridge transform at identity. The model has no input device or renderer dependency. Pass SkiInput to SkiMotor.Step at the 120 Hz fixed step. Sample movement controls each render frame and buffer brief jump taps. Preserve the shared mesh diagonal and height query when changing terrain. The marker path and snow grooves use the same sinusoidal center line in Snowfield.Trail and Alpine.shader. Keep them aligned.

Keep the Ski action map names aligned with SkiRun and the native replay. Edit project tuning in the asset. Lab sessions clone it and write only local presets and traces. Keep fixed time and SkiTrial.Hz in sync. For changed trial starts, update both Practice.Starts and SkiTrial.Start. Use A/B comparisons before changing defaults and record measurements alongside the playtest rationale.

The native scene stores a camera, sun, sky and serialized material references. Runtime geometry is generated from a fixed seed. Keep artist-authored meshes separate from generated meshes under the run root, whose mesh filters are cleaned up on teardown. Rendering settings live in Assets/Settings. Use the PC profile for Mac and verify material or shader changes in Metal.

## Delivery

- Commit Unity .meta files with assets, preserve GUIDs on moves and review serialized diffs. Keep scenes and materials in text. Keep binary art and sound under LFS. Record third-party provenance.
- Close Unity for batch commands. Use `Tools/unity.sh test` while iterating on physics. Run `Tools/unity.sh verify` on gameplay and rendering changes. Use `Tools/unity.sh play` for scene tests and `Tools/unity.sh profile` after a Mac build for frame timings. Check the images yourself using [the checklist](Documentation/Verification.md).
- Keep generated caches, native builds, scratch screenshots and logs ignored. Update the curated README image only for intentional visual changes. Add verification results and known limitations to DEVELOPMENT_LOG.md at working milestones.
- The Unity and Blender MCP bridges are optional. Check live instances and target only the Backcountry project. The batch workflow works without either bridge. Never commit credentials or user-specific editor settings.

## Concurrent work on GitHub

Use one GitHub issue per task. Record the agent name, intended files and acceptance criteria on the issue before starting. Check open issues and PRs for overlap. Coordinate a single editor for each scene, prefab, project setting and package lock at a time.

Give every active agent its own worktree or clone. From the main checkout, replace 12 and edge-grip with the issue number and task slug.

```sh
git fetch origin
git worktree add -b agent/12-edge-grip ../Backcountry-12 origin/main
cd ../Backcountry-12
git lfs pull
```

Run Unity only in your own checkout. Never share Library or Temp across agents. Commit only the intended files. Push the task branch with `git push -u origin HEAD` and open a pull request targeting main. Link the issue with `Closes #12`, report tests and flag conflicts or untested behavior. Leave merging to the coordinating maintainer. After merge and a clean status, remove the worktree with `git worktree remove ../Backcountry-12` from the main checkout.
