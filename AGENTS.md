# Working on Backcountry

Start with [README.md](README.md), [DEVELOPMENT_LOG.md](DEVELOPMENT_LOG.md) and [ROADMAP.md](ROADMAP.md). Check `git status --short` first and preserve local work. This repository root is the Unity project. Use Unity 6000.7.1f1, URP and the built-in Input System packages pinned in Packages. Keep paid services and third-party runtime dependencies out of the baseline.

## Where to change behavior

| Concern | Entry point in Assets/Backcountry |
| --- | --- |
| Playable scene and references | Scenes/JuniperRidge.unity |
| Run phases, input buffering, fixed ticks and pose interpolation | Scripts/SkiRun.cs |
| Drag, edge response, gravity and jump impulse | Scripts/Skiing/SkiMotor.cs |
| Snow sampling and geometry | Scripts/World/Snowfield.cs and Mountain.cs |
| Chase controls, rig, tracks and HUD | Scripts/Presentation |
| Player input replay and capture assertions | Scripts/Presentation/RunCapture.cs |
| Native arm64 build | Editor/MacBuild.cs |
| Physics regression cases | Tests/Editor/SkiTests.cs |

Use meters, seconds, +Y up and +Z downhill. Keep the scene's Juniper Ridge transform at identity. The model has no input device or renderer dependency. Pass SkiInput to SkiMotor.Step at the 120 Hz fixed step. Sample movement controls each render frame and buffer brief jump taps. Preserve the shared mesh diagonal and height query when changing terrain. The marker path and snow grooves use the same sinusoidal center line in Snowfield.Trail and Alpine.shader. Keep them aligned.

The native scene stores a camera, sun, sky and serialized material references. Runtime geometry is generated from a fixed seed. Keep artist-authored meshes separate from generated meshes under the run root, whose mesh filters are cleaned up on teardown. Rendering settings live in Assets/Settings. Use the PC profile for Mac and verify material or shader changes in Metal.

## Delivery

- Commit Unity .meta files with assets, preserve GUIDs on moves and review serialized diffs. Keep scenes and materials in text. Keep binary art and sound under LFS. Record third-party provenance.
- Close Unity for batch commands. Use `Tools/unity.sh test` while iterating on physics. Run `Tools/unity.sh verify` on gameplay and rendering changes. Check the images yourself using [the checklist](Documentation/Verification.md).
- Keep generated caches, native builds, scratch screenshots and logs ignored. Update the curated README image only for intentional visual changes. Add verification results and known limitations to DEVELOPMENT_LOG.md at working milestones.
- The Unity and Blender MCP bridges are optional. Check live instances and target only the Backcountry project. The batch workflow works without either bridge. Never commit credentials or user-specific editor settings.
