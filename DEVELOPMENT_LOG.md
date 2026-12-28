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
