# Verification on macOS

Run from the repository root. Unity must have an active local license. Close any editor instance using this project before running batch commands. The script reads ProjectSettings/ProjectVersion.txt and uses the standard Hub installation. Set the UNITY environment variable to an alternative Unity executable if needed.

| Command | Result |
| --- | --- |
| `Tools/unity.sh import` | Headless import and script compilation in Logs/import.log |
| `Tools/unity.sh test` | Edit Mode tests, TestResults/edit.xml and Logs/test.log |
| `Tools/unity.sh build` | Strict Mac player build in Builds/Backcountry.app and Logs/build.log |
| `Tools/unity.sh capture` | Launch the current local player, play the scripted route, take six PNGs and quit |
| `Tools/unity.sh review` | Check Logs/capture.log and current PNGs, then create Captures/review.jpg |
| `Tools/unity.sh verify` | Test, build, capture and review in sequence |

Build and capture require a graphical Mac session. Review uses Python 3 with Pillow 9.1+. For a machine missing Pillow, install it in an isolated Python environment. The Unity player has no Python or Blender runtime requirement. An editor user can also choose **Backcountry → Build Mac player**.

## What the capture covers

RunCapture activates only in the player when supplied with the capture directory flag from Tools/unity.sh. It queues virtual keyboard and mouse states through the Input System at 30 simulated frames per second. It checks the ready screen, carve speed and edge, airborne state, complete stop, pause with orbit and zoom, resume, restart and a second uninterrupted run. The final descent uses 8× simulated time. This replay does not measure sustained frame rate or thermal performance.

The script exits on Unity failure. Check Logs/test.log or Logs/build.log for compiler and shader diagnostics. For a failed replay, check the state, position and speed lines in Logs/capture.log. The review step rejects missing, stale, undersized, flat or repeated frames and checks for conspicuous magenta pixels. Inspect the images at full resolution before accepting visual changes.

1. At the summit, verify readable instructions and visible sky, trail edges and snow detail.
2. While carving, check the lean direction, continuous paired tracks and shadow contact.
3. In the air, verify separation from the shadow and a gap in the tracks.
4. At a stop, check zero speed and the braking pose.
5. In the paused orbit, check leg articulation, camera clearance and recentering after release.
6. At the finish, check progress, the restart prompt and the runout.

For a feel test, alternate short left and right inputs, release W, stop on a slope, and try a jump during a turn. Check a tree hit and press R. Test trackpad drag and scroll sensitivity on the target hardware. Use the Unity Profiler on a separate development build for sustained performance measurements.

## Local Mac signature

The shell build checks the bundle and nested signatures with `codesign --verify --deep`. Run it from a normal local shell with access to macOS certificate trust services. A restricted environment can report an invalid signature on Unity libraries even when the host verifies them successfully. iCloud can reattach Finder metadata, which can trigger an additional `--strict` extended attribute warning. The build is for local development. Shipping to other Macs requires a separate distribution and notarization workflow.
