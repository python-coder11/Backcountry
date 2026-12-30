# Physics Lab playtest guide

v0.2 is open for tuning. Human approval of the skiing experience is required before v0.3.

The lab displays feet and feet per second by default. Choose **Metric** under **Settings → Camera & HUD → Measurement Units** to match the SI values in the tuning tables and exported traces. Both displays use the same underlying tuning values.

## A first session

1. Press **T** or **X** on the pad to leave Juniper Ridge for the lab. Use **[ / ]** or D-pad left/right to choose Moderate. Hold **W** or RT, release at 31 mph (50 km/h) and try linking three turns. Restart the same line with **R** or **Y**.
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
| Turns | Sidecut, m | Larger nominal sidecut opens turns. Try 14 m and 19 m on the same line. |
| Turns | Max edge, degrees | A higher angle tightens the arc at full pressure. A skier can exceed the available grip and slide. |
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

### Evaluating edge changes

The projected radius is sidecut times cosine of edge angle. Lateral load demand scales with speed squared divided by this radius. Edge input shifts the modelled pressure toward the outside ski as demand builds. Across-ski slip produces a dissipative force. The snow reaction is limited by edge grip, terrain support and recovery from impact. The option to recenter the skis remains an explicit assist. Try zero in B and compare how long the traverse lasts after releasing the stick. A retained heading limit of ±90° prevents uphill skiing. Brake uses an assisted resistance term, so a full stop can also be requested on a straight line.

Compare the F3 left share, load and slip while changing edges. In a right turn look for more pressure on the left ski, a gradual return to equal pressure, then a shift to the right as you turn left. Inspect the CSV for the difference between ski heading and travel, particularly on ice. These values estimate the behavior of a pair of skis with a single support point. Ski flex, independent leg motion, pressure along the length of each ski and snow compaction are approximations.

## Evidence behind the playtest

[Slalom measurements](https://pmc.ncbi.nlm.nih.gov/articles/PMC7739813/) describe simultaneous carving and skidding along one ski. [Plantar pressure measurements](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0176975) associate outside-foot pressure with slope and turn phase. [Field friction studies](https://publikationen.bibliothek.kit.edu/en/1000172164) emphasize snow-dependent resistance. Our coefficients are provisional and cover three broad surfaces. Each comparison should hold posture, grade and entry speed constant where possible.

I evaluated published reviews. [PC Gamer on Steep](https://www.pcgamer.com/steep-review/) praises the freedom of picking a line and criticizes control precision. Try the same gate three times and log the location of each turn entry. [PC Gamer on Lonely Mountains: Snow Riders](https://pocketmags.com/pc-gamer-uk-edition-magazine/april-2025/articles/snow-mercy) describes the appeal of retaining speed through technical sections and the learning curve of braking. Compare a rounded turn to a hard skid before the same marker. Rate whether you could predict the exit speed. [SideQuesting](https://www.sidequesting.com/2025/02/lonely-mountains-snow-riders-review/) highlights steering reference choices. Look sideways during a traverse and check whether skier-relative edge input stays intuitive.

## Trials and trace data

All trials except UprightArc tuck for the first six seconds, then release. **Acceleration** measures glide. **LinkedTurns** alternates edges from second four with a half-turn entry. **Traverse** holds one edge during the sixth second, then releases to measure momentum. **Braking**, **Powder** and **Ice** apply full braking from second six. These trials start from rest and reach different brake-entry speeds. Use the equal-speed Edit Mode test for a controlled stopping-distance comparison.

**Rollers**, **Moguls**, **Banks** and **Lips** ski straight over the named features. **Jump** taps jump at second six on Moderate. The trial duration may end in flight on the second lip. Continue manually after pause to evaluate that touchdown. Compare runs simulate just the model, without the interactive finish or collision phases.

**GentleArc**, **TuckedArc** and **SteepArc** use one second of 64% right edge after four seconds of acceleration on different grades. **UprightArc** repeats the moderate line upright. **IceArc** and **PowderArc** repeat the command on the two surface bands. **Skid** uses a full edge from second four to five and brakes from second six. Surface trials reach different speeds, so use the equal-speed test to isolate grip.

Read the two result rows as speed after six seconds, ending speed, distance under braking or maximum absolute sideways displacement from the start, peak absolute grounded slip speed, total seconds airborne, and peak landing speed into the slope. Distances use metres, speeds use m/s. A nonzero ending speed on a brake trial means the measured distance ends before a full stop.

Files stay local in `Application.persistentDataPath/PhysicsLab`. On macOS check `~/Library/Application Support/Backcountry/Backcountry/PhysicsLab`. Automated captures use `Captures/PhysicsLab` instead. A.json and B.json store the slots. Each UTC-stamped CSV has a matching tuning JSON. A comparison shares a timestamp and adds -A or -B. Each post-step row contains elapsed simulation seconds, position, velocity, speed, change in speed per second, terrain angle, surface, friction, steering, tuck, brake, jump, heading, signed edge, signed cross-ski speed, contact, compression, inward impact speed, actual travel direction in degrees, support load in g, estimated left ski share (0–1), and signed lateral reaction per unit mass in m/s². The airborne share is a neutral placeholder. Positions are metres, angles degrees. Positive steering turns right. Acceleration includes jump and landing impulses. FPS uses smoothed real frame time and is separate from physics ticks.

## Feedback rounds

- **Round 1** — Moderate and Steep. Switch A/B order on the second run. Judge turn entry, linked turns, release and the ability to hold a line.
- **Round 2** — Compare all surfaces, especially partial brake and a complete stop on a grade. Check which speed differences feel readable.
- **Round 3** — Try the rollers, moguls, banks, a manual jump and natural lips in both views. Check visibility, comfort, touchdown and the first turn after landing.
- **Round 4** — Return to Juniper Ridge with the preferred settings. Use keyboard and a physical Xbox-compatible pad where available. Repeat after a longer session to check frame pacing.

For each report include build commit, device, view, start, A/B settings or trace filenames, approximate speed, input sequence, the moment that felt wrong, preferred setup and the next change to try. Example feedback would be “Moderate, pad, chase, 55 km/h, B held the arc better but releasing snapped downhill too soon. Try less recenter.” Record explicit approval separately after a final regression run.

## Free ski movement

**Design.** The ski points where the player aims it. Gravity projected onto local snow changes travel. Steering requests curvature, limited by load and edge capacity. The independent pivot turns the equipment faster than the travel direction. Grip recovers on release. This distinction follows the discussion of edge paths and slip in [Alpine Ski Motion Characteristics in Slalom](https://pmc.ncbi.nlm.nih.gov/articles/PMC7739813/). In free ski the edge correction cannot add speed beyond gravity and pole work. Recenter and the ±90° heading limit apply only to legacy runs.

**Controls.** Tap jump for a quick pop or hold and release for a loaded jump. The pivot button only enables spins and flips in the air. Recenter any direction held across takeoff before using it for a trick. Air steering changes angular rates while gravity acts on linear velocity. A grab can overlap either axis. Both ends of the ski count for alignment. Landing assist reads the terrain ahead and helps finish near-aligned rotations when the controls are released. It also permits an extra 2.6 m/s across the skis and 22° of pitch before applying a penalty. Inverted landings still cause a fall. The tolerance choice takes inspiration from [Riders Republic landing modes](https://www.ubisoft.com/en-ca/help/riders-republic/gameplay/article/landing-modes-in-riders-republic/000098980). [Shredders](https://store.steampowered.com/app/1874170/Shredders/) emphasizes independent equipment control. Here a single stick controls yaw and pitch while the triggers remain dedicated to skiing. [SNOW's update archive](https://store.steampowered.com/oldnews/?appgroupname=SNOW+Founders+Pack&appids=244930%2C257302%2C257301&enddate=1451635200&feed=steam_community_announcements) and [Ubisoft's control discussion](https://www.ubisoft.com/en-ca/game/riders-republic/news-updates/2HFvoOtBvWRtrlXOF8ZXjo/answering-your-riders-republic-questions) informed the comparison of open terrain and optional trick inputs.

**Repeatable checks.** T opens Practice. Select a course with brackets. All courses start with free ski controls. F6 restarts with diagnostics. F3 shows orientation, contact, load and speed. F4 records motion. Keep the same push-off duration and compare at the same entry speed. F2 fixed scripts use the original motor settings and steering rules. For live changes use the Free ski section of SkiTuning.asset (pivot, spin and flip in degrees/s, load boost as a fraction of normal jump speed). The simulation consumes the latest rendered input at 120 Hz with rendered interpolation following the [fixed-step approach](https://gafferongames.com/post/fix_your_timestep/).

| Location | Exercise | Observe |
| --- | --- | --- |
| Moderate | Release steering mid-traverse, then brake progressively and repeat with pivot held | Heading holds while travel slips, stopping distance, edge changes |
| Powder, Ice | Repeat at 10 m/s with half steering and then full brake | Slip, load and distance to stop |
| Banks, Steep | Approach from both sides and unweight at the crest | Contact loss and compression on return |
| Rollers, Moguls, Jumps | Alternate plain and fully loaded pops, 180s and grabs | Clearance, pitch, speed at landing and recovery |
| Mountain 2, 3, 4 | Compare bowl, cut and glade lines at 5 and 12 m/s. Brush a trunk and retry head-on | Direction after contact, retained speed and ability to ski away |
| Valley base | Skate, turn across slope, sidestep uphill, then tour and walk back | Stride, heading, equipment and camera in both views |

The grab uses a blended wrist target. Hand reach can fall short. Air pitch uses the takeoff plane, so a steep change in landing grade needs visual review. The body collider stays upright during flips. F4 records the original input columns and cannot replay trick buttons. The movement film runs scripted keyboard input in the native player at 30 captured frames/s. Run the scenic player with an absolute capture directory and the extra flag `-movementFilm` to produce the numbered PNG sequence starting at 420.
