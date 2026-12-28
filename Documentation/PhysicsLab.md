# Physics Lab playtest guide

v0.2 is open for tuning. Human approval of the skiing experience is required before v0.3.

## A first session

1. Press **T** or **X** on the pad to leave Juniper Ridge for the lab. Use **[ / ]** or D-pad left/right to choose Moderate. Hold **W** or RT, release at 50 km/h and try linking three turns. Restart the same line with **R** or **Y**.
2. Open **F2** or D-pad down. Save the project defaults to **A**. Change one setting, for example radius from 8.5 to 12 m, then **Save B**. The panel operates during play or pause. Use the mouse, or Tab and Shift-Tab to move, minus and equals to adjust, Enter to activate. A saved slot is replaced when you save over it.
3. Choose **LinkedTurns** with the panel arrows. **Compare A / B** simulates the same 1,200 ticks twice, exports both traces and shows the results without changing your current setup. **Ride live settings** restarts at that trial's start, runs the script with the current settings and records it. The ride pauses at ten seconds. R cancels and resets. The script takes over steering, tuck, braking and jump while active.
4. **Load A**, restart and ski manually. Repeat with **Load B**. Try both cameras. **Reset to defaults** restores the project asset values on the live copy and preserves A and B. Relaunching starts from the project defaults. Select Load to use a saved setup.
5. Press **F3** for diagnostics. Press **F4** just before push-off and again to save a manual trace. Recording freezes tuning changes so the settings snapshot stays accurate. Pause stops the simulation clock. Restart, finish, collision, a completed script or 120 seconds of skiing ends recording. File writes and A/B comparisons can briefly interrupt rendering. Do those while stopped when measuring responsiveness.

## Where to ski

The separate, treeless course follows the same orange markers and mesh sampling as Juniper Ridge. Small blue ticks mark ten-metre intervals along Z. The broad outer lanes bypass the rollers, banks and jumps. The upper-left title identifies the **restart** point. The F3 surface name changes with your current position.

| Start | Z in m | What to check |
| --- | ---: | --- |
| Gentle | 0 | 14% grade, pressure at low speed and braking from rest |
| Moderate | 180 | 36% grade, glide, edge changes, short turns and traverses |
| Powder | 340 | Same nominal grade, higher drag and quicker stops |
| Ice | 500 | Same nominal grade, slow edge response and longer stops |
| Steep | 680 | 66% grade, high-speed turning and runout into rollers |
| Rollers | 800 | Pitch changes and camera stability |
| Moguls | 900 | Contact and ski chatter across alternating bumps |
| Banks | 1000 | Cross-slope loading through alternating banks |
| Jumps | 1160 | Two lips at 1210 and 1258 m, approach speed, release and landing |

Grade here means vertical drop divided by horizontal travel. F3 displays the local slope angle in degrees. Snow bands change at Z 340, 500 and 660 m. Juniper Ridge uses powder outside the packed corridor. Its tree positions and central run remain deterministic.

## What the controls change

Edit [SkiTuning.asset](../Assets/Backcountry/Settings/SkiTuning.asset) for future project defaults. F2 changes a runtime copy referenced by the current motor, including after a restart.

| Panel | Parameter | Effect when raised |
| --- | --- | --- |
| Turns | Edge rate, per second | Faster pressure transfer. At 5, neutral to full takes 0.2 s, and reversal takes 0.4 s. |
| Turns | Radius, m | Wider full-edge arcs below the load limit. Increase if a tap turns too sharply. |
| Turns | Lateral limit, g | Supports tighter fast arcs and more sideways correction on landing. |
| Turns | Recenter, per second | More return toward downhill on release. Zero disables the heading assist. Full edge and full brake suppress it. |
| Glide | Gravity, m/s² | Stronger slope acceleration and shorter flight. Keep 9.81 for comparisons of other settings. |
| Glide | Upright / tuck drag, inverse m | More speed-squared resistance in that posture. Try reducing the difference if tuck feels mandatory. |
| Air | Impulse, m/s | More launch speed along the snow normal. Zero leaves natural takeoffs available. |
| Air | Air yaw, degrees/s | More ski rotation without redirecting the airborne trajectory. |
| Air | Recovery, s | Longer recovery from full compression, with reduced grip while loaded. |
| Packed, Powder, Ice | Friction | Higher low-speed resistance proportional to gravity normal to the slope. |
| Same | Snow drag, inverse m | Higher speed-dependent resistance in either posture. |
| Same | Edge grip, per second | Faster removal of sideways slip. Reduce for more skidding. |
| Same | Brake, m/s² | More deceleration at full trigger. Low settings may fail to hold steep slopes. |

For a given speed v and radius r, the target yaw rate in radians/s is the smaller of v/r and the lateral acceleration limit divided by v. Edge pressure scales that rate. Grip acts on velocity across the skis. Gravity acts along the slope, and braking acts against motion. A two-metre free-flight check rejects takeoffs that would immediately reconnect. Landing removes inward velocity and uses its magnitude to drive compression. This is a point-mass approximation. It does not solve independent ski flex, limb balance or snow deformation. Heading is bounded to a downhill-facing hemisphere.

The design separates ski direction, grip and actual trajectory because [ski curvature research](https://pmc.ncbi.nlm.nih.gov/articles/PMC10141132/) relates turning to load and edge angle, and [side-slip research](https://link.springer.com/article/10.1007/s12283-021-00340-7) describes mixed skidding and carving. The numerical defaults are gameplay hypotheses. [Megagon's discussion of testing skiing layouts](https://www.sixoneindie.com/post/interview-with-the-developer-of-lonely-mountains-snow-riders) informed the decision to leave space for long turns and provide a bypass around the features.

## Trials and trace data

All trials tuck for the first six seconds, then release. **Acceleration** measures glide. **LinkedTurns** alternates edges from second four with a half-turn entry. **Traverse** holds one edge during the sixth second, then releases to measure momentum. **Braking**, **Powder** and **Ice** apply full braking from second six. These trials start from rest and reach different brake-entry speeds. Use the equal-speed Edit Mode test for a controlled stopping-distance comparison.

**Rollers**, **Moguls**, **Banks** and **Lips** ski straight over the named features. **Jump** taps jump at second six on Moderate. The trial duration may end in flight on the second lip. Continue manually after pause to evaluate that touchdown. Compare runs simulate just the model, without the interactive finish or collision phases.

Read the two result rows as speed after six seconds, ending speed, distance under braking or maximum absolute sideways displacement from the start, peak absolute grounded slip speed, total seconds airborne, and peak landing speed into the slope. Distances use metres, speeds use m/s. A nonzero ending speed on a brake trial means the measured distance ends before a full stop.

Files stay local in `Application.persistentDataPath/PhysicsLab`. On macOS check `~/Library/Application Support/Backcountry/Backcountry/PhysicsLab`. Automated captures use `Captures/PhysicsLab` instead. A.json and B.json store the slots. Each UTC-stamped CSV has a matching tuning JSON. A comparison shares a timestamp and adds -A or -B. Each post-step row contains elapsed simulation seconds, position, velocity, speed, change in speed per second, terrain angle, surface, friction, steering, tuck, brake, jump, heading, signed edge, signed cross-ski speed, contact, compression and inward impact speed. Positions are metres, angles degrees. Positive steering turns right. Acceleration includes jump and landing impulses. FPS uses smoothed real frame time and is separate from physics ticks.

## Feedback rounds

- **Round 1** — Moderate and Steep. Switch A/B order on the second run. Judge turn entry, linked turns, release and the ability to hold a line.
- **Round 2** — Compare all surfaces, especially partial brake and a complete stop on a grade. Check which speed differences feel readable.
- **Round 3** — Try the rollers, moguls, banks, a manual jump and natural lips in both views. Check visibility, comfort, touchdown and the first turn after landing.
- **Round 4** — Return to Juniper Ridge with the preferred settings. Use keyboard and a physical Xbox-compatible pad where available. Repeat after a longer session to check frame pacing.

For each report include build commit, device, view, start, A/B settings or trace filenames, approximate speed, input sequence, the moment that felt wrong, preferred setup and the next change to try. Example feedback would be “Moderate, pad, chase, 55 km/h, B held the arc better but releasing snapped downhill too soon. Try less recenter.” Record explicit approval separately after a final regression run.
