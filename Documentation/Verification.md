# Verification on macOS

Run from the repository root. Unity must have an active local license. Close any editor instance using this project before running batch commands. The script reads ProjectSettings/ProjectVersion.txt and uses the standard Hub installation. Set the UNITY environment variable to an alternative Unity executable if needed.

| Command | Result |
| --- | --- |
| `Tools/unity.sh import` | Headless import and script compilation in Logs/import.log |
| `Tools/unity.sh test` | Edit Mode tests, TestResults/edit.xml and Logs/test.log |
| `Tools/unity.sh play` | Play Mode scene and virtual device tests, TestResults/play.xml and Logs/play.log |
| `Tools/unity.sh profile` | Real-time frame intervals in Logs/profile.log for the current build |
| `Tools/unity.sh build` | Strict Mac player build in Builds/Backcountry.app and Logs/build.log |
| `Tools/unity.sh capture` | Launch the current local player, play the scripted route, take ten PNGs and quit |
| `Tools/unity.sh envqa` | Compare trees with and without snow volumes, inspect sunlit and backlit branches, look up through the canopy and inspect the rock gallery |
| `Tools/unity.sh pov [absolute-output-directory]` | Record [six first-person shots](FirstPerson.md#review-the-recordings) with stereo sound. Requires FFmpeg with libx264. The MP4 is written beside the frame directory. |
| `Tools/unity.sh perfbench 1920 1080 4` | Measure the six standalone Adaptive routes, independently of recorded gameplay |
| `Tools/unity.sh goldrun 1920 1080 4` | Time the continuous Mount Juniper run. See Logs/goldrun_4.log for the summary and Captures/GoldRun for milestone images. |
| `Tools/unity.sh scenic` | Capture the menus, traversal modes and skier in both perspectives |
| `Tools/unity.sh review` | Check Logs/capture.log and current PNGs, then create Captures/review.jpg |
| `Tools/unity.sh verify` | Run both test suites, build, capture and review in sequence |

Build and capture require a graphical Mac session. Review uses Python 3 with Pillow 9.1+. For a machine missing Pillow, install it in an isolated Python environment. The Unity player has no Python or Blender runtime requirement. An editor user can also choose **Backcountry → Build Mac player**.

## 4K visual check

Run the player at the requested pixel dimensions on a display with enough room for the window. Automated captures ignore saved display settings. Use the standard 1280 × 720 smoke test for the lab replay, which uses fixed mouse coordinates.

```sh
Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 \
  -screen-width 3840 -screen-height 2160 -logFile "$PWD/Logs/scenic4k.log" \
  -backcountryCapture "$PWD/Captures/4K" -backcountryScenic
```

Add `-backcountryLens 0`, `1`, `2` or `3` to the player command for Standard, Wide, Ultra Wide or Fisheye. Use separate capture directories and compare `v04-05-fp-carve.png` and `v04-06-fp-lookdown.png` at the same resolution. See [checking the lens in a standalone build](FirstPerson.md#checking-the-lens-in-a-standalone-build) for the shader check.

Check for `surface size 3840x2160` and `SCENIC PASSED` in the log. Substitute `-backcountryEnvQA` or `-backcountryProfile` for `-backcountryScenic` and use a separate log for each run.

## What the capture covers

RunCapture activates only in the player when supplied with the capture directory flag from Tools/unity.sh. It queues virtual keyboard, gamepad and mouse states through the Input System at 30 simulated frames per second. It checks the ready screen, carve speed and edge, airborne state, complete stop, pause with orbit and zoom, resume, restart and a second uninterrupted run. The final descent uses 8× simulated time. It then switches to the Physics Lab, tests first person on ice, saves two radius settings, compares linked turns, rides the live B setup and returns to the powder start. The review script checks that the rendered ride and simulated B trace match for 1,200 ticks and differ from A. The capture uses an isolated Captures/PhysicsLab directory. This replay does not measure sustained frame rate or thermal performance.

For timing, run `Tools/unity.sh profile` on the built player. It uses a virtual trigger with real elapsed time, skips 180 startup frames and records two sets of 900 frames. Review P95, P99, maximum and intervals above 20 ms alongside mean FPS. This is a short frame-pacing sample with the 60 FPS cap enabled. Use a longer interactive session to investigate thermals or profile comparisons and exports.

The script exits on Unity failure. Check Logs/test.log or Logs/build.log for compiler and shader diagnostics. For a failed replay, check the state, position and speed lines in Logs/capture.log. The review step rejects missing, stale, undersized, flat or repeated frames and checks for conspicuous magenta pixels. Inspect the images at full resolution before accepting visual changes.

1. At the summit, verify readable instructions and visible sky, trail edges and snow detail.
2. While carving, check the lean direction, continuous paired tracks and shadow contact.
3. In the air, verify separation from the shadow and a gap in the tracks.
4. At a stop, check zero speed and the braking pose.
5. In the paused orbit, check leg articulation, camera clearance and recentering after release.
6. At the finish, check progress, the restart prompt and the runout.
7. In first person, check ski tips, horizon, speed cues and diagnostics on ice.
8. Check lab panel legibility, distinct A and B results, selected scenario and visible skier.
9. Verify the powder start, surface readout, course markers and restored chase view.
10. On the edge change verify that the spray tapers, ski tips respond and the tracks reflect cross-ski slip. The capture checks live particles and AudioSource playback. Listen separately for contact dropping out at takeoff and returning at touchdown.

After a visual change, also run `Tools/unity.sh scenic`. Inspect the glove grips, sleeve folds, knees and ski tips in `v04-06-fp-lookdown.png`. The last six frames (`skier-*.png`) show the new rig without the HUD. Check the trailing hand, shadows and alignment between each boot and ski during the orbit.

For a feel test, alternate short left and right inputs, release W, stop on a slope, and try a jump during a turn. Check a tree hit and press R. Test trackpad drag and scroll sensitivity on the target hardware. Use the Unity Profiler on a separate development build for sustained performance measurements.

## Local Mac signature

The shell build checks the bundle and nested signatures with `codesign --verify --deep`. Run it from a normal local shell with access to macOS certificate trust services. A restricted environment can report an invalid signature on Unity libraries even when the host verifies them successfully. iCloud can reattach Finder metadata, which can trigger an additional `--strict` extended attribute warning. The build is for local development. Shipping to other Macs requires a separate distribution and notarization workflow.

## Movement film

After building, run the following from the repository root. Use a fresh output folder if keeping earlier takes.

```sh
mkdir -p Captures/Switch
Builds/Backcountry.app/Contents/MacOS/Backcountry -screen-fullscreen 0 -screen-width 1280 -screen-height 720 -logFile "$PWD/Logs/movement.log" -backcountryCapture "$PWD/Captures/Switch" -backcountryScenic -movementFilm
ffmpeg -framerate 30 -start_number 420 -i Captures/Switch/ski-%03d.png -frames:v 178 -c:v libx264 -pix_fmt yuv420p -movflags +faststart Captures/Switch.mp4
```

The movement check requires ground contact, reverse travel, speed above 10 m/s and a stable landing. Look for the skis rotating under a steady chase view, a tuck during the grab, release before contact and continued downhill travel after the 180. The silent recording uses the optional local FFmpeg executable.
