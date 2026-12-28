# Development log

## 2026-12-28 · Juniper Ridge

### Environment and scope

- Initialized main in the existing empty Backcountry directory with project-local Git LFS hooks. Binary media use LFS. Unity serialized assets and code stay reviewable as text. No remote or paid assets were used.
- Imported the installed Unity 6000.7.1f1 blank URP template with URP 17.7.0 and the Input System. Verified Mac Standalone support, arm64 executable output and Apple M5 Metal selection in the player log.
- Blender 5.3.1 passed a background factory-scene Python check. The Unity MCP server reported zero connected editors. Blender MCP could not reach its add-on on localhost port 9876. Both bridges are optional. Unity batch mode and the built player supplied the verification path.
- Configured a resizable 1280 × 720 window, 60 fps target, forward rendering, 4× MSAA, one directional light, two shadow cascades over 115 m, and no required opaque or depth copies. Retina rendering and HDR are disabled. These are starting settings. Sustained performance on the fanless Mac has yet to be profiled.

### Implementation

- **1b6c717** established the Unity project, rendering profiles and Git configuration.
- **90533b5** added the 120 Hz constrained ski model, sampled snow surface and regression tests. Ski heading eases toward downhill on release. An impulse starts a ballistic jump and landing removes velocity into the surface.
- **2548747** added the playable Juniper Ridge scene, procedural skier and glades, ski tracks, piste markers, camera, HUD, arm64 build and screenshot workflow.
- Fixed a Metal shader include-order error found in the first player build. Screenshot review revealed the startup fade, wrapped controls and oversized background ridges. Adjusted capture timing, HUD space, camera composition and the mountain profile. Added virtual input replay and stale-image detection.
- Removed the unused particle module. Documented project and verification workflows and recorded the reviewed capture.

### Verification and limits

Seven Edit Mode cases passed. The native player replay recorded a carve at 14.17 m/s, an airborne frame at 18.46 m/s, a full stop, a paused orbit with zoom, resume and reset, then a complete second descent to Z 1280.04 m and Y −467.31 m. Six 1280 × 720 images passed automated checks and were reviewed for framing, ski contact, shadows and HUD readability.

The test course is bounded, with a fixed forest seed and simple trunk collisions. The far ridges are scenery. Tuning still needs human play feedback, especially on a trackpad and when linking short turns in trees. The next physics priorities are natural crest takeoffs and measuring turn radius and braking distance.

### Mac packaging

The restricted shell reported invalid Unity library signatures. The host verified the rebuilt bundle and nested code both before and after the player run. The shell build now checks the local signature without replacing Unity library signatures. See [verification notes](Documentation/Verification.md) for iCloud metadata and distribution caveats.

## 2026-12-28 · v0.2 skiing (#1)

The unmodified checkout passed seven Edit Mode tests and the six-frame native smoke run. Ground contact was unconditional outside jumps, steering could pivot in place, and keyboard booleans excluded partial braking and tucking.

Added the SkiTuning asset, continuous controls, lean and pressure changes, surface grip and drag, a ski-length clearance check for takeoff, airborne yaw, landing recovery and a procedural practice profile. A new stationary steering case caught a small creep as the brake engaged. Applying pressure immediately when stationary fixed it.

Thirteen Edit Mode cases passed at 120 Hz. On a 36% grade, a full brake from 12 m/s stopped in 7.70 m on groomed snow, 5.75 m in powder and 14.52 m on ice. Full input produced approximate turn radii of 6.42 m at 8.21 m/s and 19.28 m at 19.43 m/s. These are gameplay tuning baselines, not measurements of real skis. The test jump line produced 129 ticks of uninterrupted flight without jump input. Still to validate in the player are the controls, camera and practice course.

### v0.2 · Playtest candidate, approval pending

- **fd2228c** established the first tuning pass and measured stopping distances. **3e1b779** replaced the interpolated yaw-rate curve with a target radius and lateral acceleration limit. Turn radius rose to 8.44 m at 8.26 m/s and 24.45 m at 19.46 m/s. The equal-entry-speed stop distances above held. The [lab guide](Documentation/PhysicsLab.md) records model assumptions, design references and the parameter map.
- Added selectable practice terrain, nine starts, three snow responses, swept trunk checks, first-person and chase views, Input System actions, analog gamepad controls and diagnostics. The scene diff adds configuration references and sensitivities. No new runtime packages, assets from external providers or console integrations.
- Instrumented eleven fixed-input trials, a live tuning panel, local A/B saves, manual recording and CSV/JSON export. Centering the initial linked turn cut peak lateral displacement from 35.58 m to 9.43 m. Reducing mogul height and spacing the peaks further apart brought 3.60 s airborne down to zero on that specific test line. Four clearance probes eliminated 3- and 6-tick false flights. The extended full-tuck jump test landed at Z 1222.6 and 1275.7 m before the finish, with 129 and 131 ticks airborne.
- The first native review exposed clipped labels, limited speed cues on ice and then first-person leg occlusion. Adjusted columns and prompts, added calibration marks and retained the skis and body shadows in first person. A failed capture exposed adjacent simulated mouse presses merging into one hold. Separate press and release frames fixed the replay.

#### Verification

Unity 6000.7.1f1 batch mode ran in an isolated worktree. No live MCP editor was connected. `Tools/unity.sh verify` passed 14 Edit Mode and four Play Mode cases, the strict arm64 build and codesign check, player smoke assertions and nine reviewed 1280 × 720 Metal captures. A subsequent Edit Mode run passed the extended two-landing check. The player carved at 14.32 m/s, jumped at 18.77 m/s, stopped, orbited and finished the straight descent at 24.68 m/s. Virtual gamepad tests include a partial trigger, steering, jump tap, pause, restart, course and camera changes, boundary and seeded trunk contact. The native scripted ride matched every CSV row from preset B and differed from A. Peak sideways displacement was 5.82 m with the 15.47 m radius preset and 9.43 m with the 8.5 m default.

`Tools/unity.sh profile` measured wall-clock frame intervals on Apple M5 Metal at 1280 × 720 with a 60 FPS target, after 180 warm-up frames. No measured frame exceeded 20 ms.

| View | Frames | Mean FPS | Median ms | P95 ms | P99 ms | Max ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Chase | 900 | 59.81 | 16.68 | 17.02 | 17.60 | 19.50 |
| First person | 900 | 59.85 | 16.67 | 16.89 | 17.44 | 18.94 |

This short Juniper Ridge profile excludes course generation and synchronous data export. It cannot establish thermal endurance, GPU headroom or frame pacing with every lab tool open. The camera can still pass through branches. The test terrain uses two-metre triangles, simplified surface bands and a constrained point mass. The shorter scripted Lips comparison can end in flight. The lab panel requires keyboard or mouse for adjustments. Physical controller and trackpad behavior, other platforms, long sessions and subjective skiing quality are unverified. No human approval or v0.3 work is recorded.

### v0.2 · Edge and pressure playtest round

A first pass that cancelled cross-slope gravity even while running flat failed the original 12 m drift check. Scaling the support by edge engagement allowed the unsteered summit route to finish at X 3.62 m. Modelling outside pressure from lateral demand changed the low-speed turn radius from 8.93 to 11.76 m at 8.32 m/s. The 19.57 m/s run kept its 27.04 m radius. Zero-grip regression confirms that yawing the skis alone gives no lateral impulse.

The [lab notes](Documentation/PhysicsLab.md) cover research, assumptions and the next rounds. The 18 trials include an upright control, three grades, different snow bands and a skid. On the same 64% edge command, peak lateral slip reached 0.08 m/s on packed, 1.54 on ice and 0.15 in powder. In a separate 12 m/s entry test the slip angles were 3.61°, 12.83° and 0.70° respectively. Native linked turns reached 3.59 m/s peak slip at 14 m sidecut and 2.36 at 22.91 m. B also reduced lateral displacement from 6.48 to 3.18 m. The live replay matched B for every recorded tick.

The camera now blends ski heading and travel and reacts to terrain load. Ski stagger, edge roll, slip-width tracks, procedural snow grains, wind and surface noise use motor state. The only new dependencies are Unity's built-in particle and audio modules. Review of the first pass identified dark billboard squares. Small faceted snow grains replaced them. The model still estimates pressure, uses a single support point, limits heading and has assisted braking and optional recentering.

An empty Unity test run after module import prompted a nonzero pass-count check. Duplicate player type registrations persisted after rebuilding the Bee cache. A clean import with the isolated generated Library backed up resolved them. Unity 6000.7.1f1 verify passed 16 Edit Mode and 4 Play Mode cases, arm64 signing verification, ten Metal images and the deterministic replay comparison. The 1280 × 720 Apple M5 timing run covered 900 frames per view. Chase averaged 59.81 FPS (P95 17.02 ms, max 19.33), first person 59.84 FPS (P95 16.93 ms, max 18.44). This short run excludes exports and sustained thermal load.

Pending human feedback on pressure buildup and release, speed perception, audio balance, first-person comfort and physical gamepad response. Capture confirms playback state only. The candidate remains in v0.2.
