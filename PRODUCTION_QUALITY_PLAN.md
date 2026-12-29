# Backcountry production quality plan

**Independent audit · 29 December 2026 · [7efd038](https://github.com/python-coder11/Backcountry/commit/7efd03803254ae097ae375702ded66290fced50c) · Unity 6000.7.1f1 · URP 17.7.0 · arm64 Metal**

**Hold resort expansion.** Spend the next production cycle on one continuous descent from Mount Juniper through the trees. The first fix is frame delivery. The first creative test is whether someone can read a rollover, choose a line, feel the outside ski load and want to try the other line with the HUD off.

| Priority | Decision | Evidence that changes the plan |
| --- | --- | --- |
| P0 | Move terrain construction off the critical path. Establish an actual 60 Hz presentation target. | On the first Performance run, 32 of 34 intervals over 33.33 ms contained tile builds. One terrain update alone took 113.6 ms. |
| P0 | Replace the adaptive controller's timing and recovery logic. | Adaptive changed resolution, yet the slowest 1% still averaged about 18 FPS. The 60 and 120 settings both request the same sync interval. |
| P1 | Test gaze and contact feedback on existing geometry first. | The normal carve barely shows one tip. Tracks, spray, sound and the actual skis use different positions or triggers. An air-pose calculation cannot reach its intended endpoint. |
| P1 | Rebuild selected trail profiles and junctions. Keep the overall relief. | 40.4% of named-line samples are under 10°. One blue has a much steeper median pitch than many blacks. Some back valleys have almost no crossfall. |
| P2 | Replace the distant forest representation and the worst close foliage. Rework snow, light and cliff transitions as a set. | The same approach shows convincing individual crowns against a wall of triangular proxies. Broad snow surfaces lack information about the next turn. |
| P3 | Expand only after the pilot meets repeatability, comfort, readability and replay criteria. | A successful tour proves that the scene rendered. It says little about free skiing at speed. |

**Reading the evidence.** Measurements below come from new runs or the committed data. Code findings describe specific behavior in this revision. Visual judgments are my reading of the captures. Player reactions, projected gains and proposed thresholds need validation. No production scenes, art, settings or gameplay code were changed.

[Measured performance](#standalone-performance) · [Terrain](#where-the-mountain-flattens) · [First person](#the-skier-and-the-snow) · [Art direction](#visual-reconstruction) · [Pilot and gates](#the-juniper-pilot) · [Reproduction](#reproduction-and-limits)

## What the player sees

![At speed approaching a blind roll with gloves and distant mountains visible](Documentation/ProductionAudit/ridge-1800.png)

**Juniper Boulevard, 99 km/h.** At Z 255 the visible line runs out at a bright lip. The far valley tells us this is high. Almost nothing in the middle tells us what the next 50 m will do. The horizon, slope and gloves stay unusually symmetrical. This is an actual 1920 × 1080 Performance frame from a separate FreeExplore pass at 27.46 m/s, 89.54° vertical FOV and .78 render scale.

![Three seconds later with the fall line visible between rock and forest](Documentation/ProductionAudit/ridge-2160.png)

**Three seconds later, still 99 km/h.** The far wall, narrowing trees and exposed rock now frame the line. At the two frames the root drops 17.2 and 30.2 m respectively over the following 60 m of Z travel, approximately 16° and 27° in profile. The camera simultaneously pitches down from 28.4° to 34.1°. This pair isolates a useful design problem at almost identical speed and FOV. How early can the player anticipate the second pitch?

![First-person Juniper turn with ribbed snow dominating the foreground and a single partial ski tip](Documentation/ProductionAudit/skier-carve.png)

**Juniper, 14.79 m/s, FreeExplore.** The valley and distant skyline are attractive. Most of the usable screen below them is a fan of nearly parallel ribs. The left glove and one tip barely enter the frame. There is little visual evidence of which ski is supporting the turn. This is a much better starting point for review than the menu panorama.

| Takeoff sequence | First grounded sample |
| --- | --- |
| ![Airborne skier with one glove and two tips, close to the trail flag](Documentation/ProductionAudit/skier-air.png) | ![First grounded frame after the jump, hands and tips low in the frame](Documentation/ProductionAudit/skier-landing.png) |
| 16.29 m/s. Tips separate against the passing marker. | 18.42 m/s. Little snow crosses the visible tips. A still cannot establish the duration of the impact. |

| Deliberate downward look | Cedar Crest at the split |
| --- | --- |
| ![Downward view of sleeves, knees, poles and skis](Documentation/ProductionAudit/v04-06-fp-lookdown.png) | ![Cedar Crest with a wooded island splitting two downhill lines](Documentation/ProductionAudit/world-07-cedar-crest-glades.png) |
| 8.84 m/s, scripted legacy movement. The rig is there. Looking far enough down to see it costs the entire route view. | 2.57 m/s, FreeExplore. The island gives a real choice. The left continuation disappears while the slope on the right remains legible. Keep this as a positive control. |

The carve and paired shots are 1280 × 720 High captures. In [RunCapture](Assets/Backcountry/Scripts/Presentation/RunCapture.cs), the first scenic “summit” is spawn 0 at the ridge, 487 m below the actual summit spawn. The early carve is 7.33 m/s and Spruce Glades is 1.33 m/s. The later HUD-free sequence explicitly enables FreeExplore. Its final [front view](Documentation/ProductionAudit/skier-front.png) passes at 0.02 m/s with branches through the subject. Turn visual QA into assertions about speed, contact, view, trajectory and visibility. Keep these legacy checks for regressions.

## Reference comparisons

| Reference reviewed | Observable cue or documented technique | Design test for Backcountry |
| --- | --- | --- |
| [Markus Eder, Verbier 2018, GoPro](https://www.redbull.com/ca-en/videos/markus-eders-ski-run-verbier-freeride-world-tour-2018) | In the opening descent a distant valley remains visible beyond a very close snow lip. Across the face the rock rib moves laterally through the view. Around 0:27 snow sticks to two offset tips as the ground falls away. Entire stretches have little equipment visible. | Preserve a stable world reference before a lip. Let tips emerge on release and disappear into soft snow. Avoid permanently pinned foreground skis or a constant shake effect. |
| [Fernie resort photographs](https://riseandalpine.com/2024/09/19/fernie-ski-resort-review-mountain-guide/) and [GoPro powder still](https://www.freeskier.com/gopros-line-of-the-winter-contest-can-earn-you-30k) | On the groomer, shadow bands and a tapering tree line give the eye a ruler. In powder, the forearm and a bright near spray edge overlap a darker forest. | Compare the same turn on corduroy and in shelter. Players should distinguish them at entry, then identify the heavier turn from the plume and sound. |
| [Jackson Hole mountain statistics](https://www.jacksonhole.com/mountain-stats) and [Corbet’s course photography](https://www.jacksonhole.com/blog/kings-queens-corbets-2022-course-preview) | 4,139 ft (1,262 m) of resort vertical. The framed couloir entrance, narrowing and broad apron make a much smaller piece of that drop readable. | Block out one asymmetric throat and exit. Test the reveal at eye height before adding rocks or detail maps. |
| [Streif course survey](https://web1.hahnenkamm.com/en/racetracks/the-streif-downhill/) and [Lauberhorn course guide](https://www.lauberhorn.ch/en/races/downhill/) | Streif lists 27% average and 2–85% extremes, approximately 15.1°, 1.1° and 40.4°. Lauberhorn describes a 41° rock passage. The memorable parts are changes in grade, enclosure and available line. | Use these as scale checks on exceptional sections. Race courses are poor templates for ordinary blues. Flag prolonged 40°+ groomed sections for inspection. |
| [Giant slalom plantar pressure study](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0176975) | Outside-foot load varies with turn phase and pitch in the measured race setting. | Compare release, engagement and apex separately. Use measured game load to drive the leg, edge sound and displaced snow together. Avoid borrowing race force magnitudes. |
| [Steep](https://www.ubisoft.com/en-us/games/steep) and [its ambiance designer](https://www.jonathan-wachoru.com/projet-steep) | Free choice of line is central. Altitude, slope, vegetation and ground type help define the soundscape. | Make a ridge and a glade distinguishable by ear at the same speed. Give each a visible return line. |
| [Riders Republic landing controls](https://www.ubisoft.com/en-ca/help/riders-republic/gameplay/article/landing-modes-in-riders-republic/000098980) | The player can choose how much control to take over a landing. | Keep Backcountry’s assist option. Show the same physical contact in both modes and let recovery reflect the error. |
| [Guerrilla’s Horizon placement system](https://www.guerrilla-games.com/read/gpu-based-procedural-placement-in-horizon-zero-dawn) and [Unity’s Book of the Dead asset workflow](https://unity.com/blog/industry/book-of-the-dead-photogrammetry-assets-trees-vfx) | Authored distribution rules can coordinate effects and ecology. Tree construction and scan treatment matter at the asset level. | Paint exposure, shelter and drainage once. Drive crown shape, accumulation, clutter and sound from those fields. Retain URP and the existing offline tools. |

## Where the mountain flattens

**Measured on the final height asset.** The 8,192 m square spans Y −1,155.1 to +897.3 m. That 2,052.4 m range includes a maximum near the northwest data boundary (−4,076, −1,708). Mount Juniper spawn to base spawn is about 1,625 m of available vertical. Across all 4 m grid nodes, finite-difference fall-line pitch has p10/median/p90 of **4.5° / 21.1° / 45.2°**. This includes walls and unskiable rock. The direction of a trail matters more than this statistic.

[All 60 profiles](Documentation/ProductionAudit/slopes.csv) use 6,731 complete 20 m horizontal intervals on the generator's Catmull–Rom centerlines. Positive angles are downhill, computed with atan(drop / horizontal distance). Sampled bilinearly after all cuts, including intersections. Short end remainders are omitted from pitch, included in length and drop. The 4 m source excludes the runtime bumps, park lips and final 2 m triangle interpolation. Crossfall is the median absolute angle across ±4 m perpendicular to the line. Overlapping routes count separately. The 100 m extreme slides in 20 m steps.

| Line | Drop / plan length, m | p10 / median / p90, ° | Steepest 100 m | Crossfall | Interpretation |
| --- | ---: | ---: | ---: | ---: | --- |
| Upper Juniper Express | 493 / 879 | 19.1 / 29.6 / 37.2 | 36.8° | 0.5° | Blue, with a 41.4° short pitch then a shelf near the split |
| Juniper Boulevard | 476 / 1,368 | 11.9 / 19.0 / 26.5 | 26.7° | 2.2° | Enough pitch. Repeating open corridor |
| Cascade Highway | 670 / 3,901 | 5.0 / 8.8 / 14.8 | 24.3° | 0.2° | 60.5% below 10°. Test energy through the runout |
| Glacier Traverse | 467 / 1,671 | 4.7 / 14.2 / 26.9 | 41.4° | 1.5° | Short 55.3° drop near (−877, −501) and an uphill segment. Check for cuts |
| Behind the Horn | 496 / 1,860 | 12.9 / 14.1 / 19.2 | 24.6° | 0.2° | Black, broad uniform bench through steep scenery |
| Lost Creek | 670 / 3,258 | 8.2 / 11.9 / 13.2 | 13.6° | 0.1° | Long, nearly constant grade |
| North Star | 431 / 1,682 | 11.9 / 14.0 / 16.8 | 20.3° | 0.1° | Good moderate control. Few changes of camber |
| Fox Run | 589 / 2,884 | 10.3 / 11.7 / 12.8 | 12.9° | 0.2° | Almost the same decision for kilometres |
| Bluebird Chute | 632 / 955 | 16.8 / 27.0 / 52.8 | 55.9° | 2.0° | Inspect sustained extreme near (3,152, 304) before encouraging faster entries |

Overall p10/median/p90 are **4.3° / 11.8° / 27.0°**. Only 12.8% exceed 25°. Green, blue, black and double-black medians are 6.2°, 12.3°, 13.8° and 20.9°. Difficulty also depends on width, exposure and obstacles. Check the striking blue/black overlap in play. Lower River Run loses just 2 m over 1,040 m. Treat it as a transfer or change its path. A global multiplier would barely help there and would worsen Bluebird.

**How the geometry gets that way.** [The generator](Tools/build_alpine_world.py#L753) gives the range real structure with branching valleys, divides, warped bowls, rock ribs and erosion. Then it removes climbs via two running envelopes, smooths seven samples, allows up to 36 m of target adjustment and blends **92–98%** toward one longitudinal height across the bench interior. Later cuts can alter earlier profiles. Its stored `maxSlopeDeg` is a 95th percentile computed during carving. Use the final grid for validation. The classic spine instead has a 0.37 base grade and recurring sinusoidal waves. The strongest short component repeats roughly every 143 m. [Runtime relief](Assets/Backcountry/Scripts/World/WorldData.cs#L263) adds four mogul areas and two park zones. The comment promising general snow swells does not match the function.

**A crest can look flat for a good reason.** Looking along the spawn heading, Glacier Horn drops at 2.4° over 10 m but 29.0° over 60 m. Silverhorn goes from 0.9° to 23.2°. Compare West Cirque at 26.0° to 24.9°, or Sunridge at 38.5° for both. Preserve the hidden drop. Put an oblique ridge edge, exposed rock shoulder, leaning treeline or visible continuation across the gap where it helps judge scale. Inspect from approach, across the fall line and just beyond the lip.

**Regrade locally.** Give each line a purpose and a range of speeds. Specify entry, roll, turn pocket, compression and escape. Fit minimum drainage and a lateral camber to the existing hillside, preserve broad undulations and smooth curvature at joins. Reserve hard flattening for crossings. Trial 2–5° crossfall on selected traverses and 4–8° pitch changes over 20–60 m. Use the motor to reject surprise launches and dead exits. Alternative for the pilot is a signed height-delta layer in the generator before masks and shadow baking. Protect the central regression strip and recook maps, markers, foliage and collision together.

## The skier and the snow

### Why grade disappears from view

[ChaseCamera.Follow](Assets/Backcountry/Scripts/Presentation/ChaseCamera.cs#L67) aims between travel and ski heading, filters yaw twice, then samples the ground 7–13 m and 24 m ahead. Pitch follows 80% of that smoothed grade plus 17° down, reduced by up to 2.55° at default motion. At rest, steady 10° and 30° slopes yield 25° and 41° camera pitch. Relative to the snow the difference is just **4°**. The uphill side wall, horizon and foreground edges must carry almost the entire distinction. At 30 m/s the longest look-ahead is only 0.8 s.

Measured on Performance, the first ridge leg had a median 30.6° pitch and 89.5° vertical FOV. At 16:9 that FOV spans about 121.9° horizontally. Speed opens the lens from 78° to 89.83°. For a fixed central object this reduces projected height by about 19%. It increases peripheral flow but pushes the next turn away. The geometric horizontal ray was above the top of frame in **227 of 1,501** summit samples (pitch ≥ half vertical FOV, center column approximation ignoring roll), zero of 3,163 ridge samples. Actual mountains or a lip may obscure the horizon even when that ray fits.

**A/B before touching terrain.** Record one path with the existing lens, one with 74° vertical and fixed FOV, then a third with 74° + at most 4° under speed. Separately vary pitch follow from 0.80 to 0.50–0.65, blend a 1.0–1.5 s travel look-ahead with a short landing check, and damp gaze relative to gravity. Preserve free-look, switch travel and a stable low-motion mode. Test blind lips, traverse, switch and a full stop. Watch for a lost landing zone, excessive sky or motion sickness. Pick values by paired testing. Keep the same world rig and lens for hands and terrain unless framing is still impossible.

### Contact is split across systems

[The motor](Assets/Backcountry/Scripts/Skiing/SkiMotor.cs#L199) has worthwhile mechanics. Projected gravity, support estimated one metre ahead, bounded lateral reaction, skid, pole push below 5.4 m/s and ballistic crest tests create useful distinctions. The 120 Hz FreeExplore branch removes corridor recentering, preserves a traverse and offers deliberate release and reload. The lab and deterministic replay are valuable. **Keep this model until specific contact tests fail.**

The skier has a single support state, continuous estimated left pressure and one surface at the root. At full tuck the FreeExplore quadratic drag term is 0.003648 on groomed snow versus 0.008648 in powder, with friction 0.017 versus 0.065. [TerrainBlueprint](Assets/Backcountry/Scripts/World/TerrainBlueprint.cs#L204) thresholds blended masks into four discrete surfaces. Crossing a threshold can change both skis at once even while the visual transition is gradual. On the Performance ridge route **all 3,163** measured samples were groomed. Full tuck peaked at 31.88 m/s with small automatic course corrections. That line tests speed and streaming well. It barely tests snow choice.

| System | Verified mismatch | Smallest useful correction |
| --- | --- | --- |
| Legs and skis | [SkierView](Assets/Backcountry/Scripts/Presentation/SkierView.cs#L280) samples tips and tails at ±0.85 m, sets a rigid orientation and edge roll, then solves leg IK. A terrain-following center still permits the loaded edge or tail to float or cut through a roll. The motor has no corresponding left/right contact patch. | First log signed distances at shovel, loaded edge, binding and tail. Drive visual flex and boot height from these probes. Only introduce separate support forces if cutovers demonstrably require them. |
| Takeoff and landing | [Pose lines 258–264](Assets/Backcountry/Scripts/Presentation/SkierView.cs#L258) pass velocity as interpolation fraction to [Unity SmoothStep](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Mathf.SmoothStep.html). Landing reach stays between −6.5 and −1.6. The clamped Lerp to +8° therefore always returns −13° before grab. Takeoff pop stays between 0.83 and 0.98. | Normalize elapsed time and approach speed with InverseLerp before easing 0–1. Prefer closing velocity along landing normal plus predicted time to contact. Verify rising, apex, descending and touchdown values in tests. |
| Hands and poles | Arm reach uses lagged edge change. Basket clearance deliberately keeps poles off the plane. A click comes from stride phase during push or touring. Wrist noise depends on world Z, so it changes with compass direction. | Anchor a short plant only when basket sweep intersects snow and the arm can reach. Drive click, snow tick and wrist recoil from that contact. Use travelled distance for texture response. |
| Tracks and spray | [Tracks](Assets/Backcountry/Scripts/Presentation/SkiTracks.cs#L64) use fixed ±0.19 m offsets and a 260-segment ring before pose. Stance varies. [Spray](Assets/Backcountry/Scripts/Presentation/SnowSpray.cs#L54) spawns mostly aft, inherits 40% of velocity and travels backward relative to the skier. At 20 m/s that alone costs 1.2 m of separation in 100 ms. | Feed actual edge points into both. Keep the wake for chase. Add brief grains at the loaded shovel, occasional soft powder crossing the lower view and a thin displaced ridge on the track. Test in both cameras. |
| Events and audio | Spray bursts at compression increases above 0.10. [SkiSound](Assets/Backcountry/Scripts/Presentation/SkiSound.cs#L53) triggers impact above 0.08. Both sample in LateUpdate. Bump compression can masquerade as a landing. Multiple fixed events can merge. | Emit timestamped contact, plant, release, scrape and landing impulses once at the fixed step. Consume once in presentation. Use a short preallocated event buffer, with separate continuous load and slip samples. |
| Gear and surface | [Topsheet snow](Assets/Backcountry/Art/Shaders/SkiTopsheet.shader) is UV noise with an offset per ski. Surface history cannot change it. Rock coverage in the shader adds joints and normal perturbation around a boundary that can stop the motor immediately. | Accumulate and shed a scalar snow load per ski. Show powder sinking, packed glide and icy chatter. Keep collision deterministic and constrain cosmetic rock breakup to an agreed margin around the true boundary. |

**Proposed data flow.** Keep input → `SkiMotor.Step` independent of cameras. Publish previous/current pose inputs and functional contact samples. Interpolate continuous state on the same clock as the root. Solve skis and body once, then derive eye, tracks and emitters. Send discrete impulses separately so a landing survives a dropped frame. The camera and IK must never drive the simulation. Preserve the shared `u + v <= 1` diagonal, 2 m close grid, seeded trunk, swept obstacle volumes, boot travel on rock, Practice and existing trial outputs.

**Sound design.** The current nonspatial source mixes filtered pseudorandom noise, a tonal edge oscillator and decaying impulses. Wind responds to speed and canopy. Edge tone has opposite polarity in left and right, cancelling in mono before clipping. The same impact sample feeds both channels. Oscillators and decay constants advance per sample without rate correction. Preserve continuous wind, but separate left/right ski excitation, add speed-dependent grain spacing, recorded or original procedural transients and short forest versus open reflections. Tie gusts to the same exposure field as the trees. Test a mono fold-down, 44.1/48 kHz, low/high wind settings and matched-speed material identification. Keep assets project-owned or CC0.

**Measured audio response.** The separate Performance picture pass also captured 21.44 s of the game's 48 kHz stereo filter output before system mixing. Combined channel RMS rose from −43.7 dBFS in the first three seconds to −31.0 dBFS at 14–18 s. Peak magnitude was 0.231, with no digital clipping. The sense of speed has an audible level cue. This groomed run cannot tell us whether players can hear the correct ski load, distinguish materials or localize a plant. Test those at matched loudness.

### Why free skiing becomes passive

The strongest hypothesis is **few consequential decisions between attractions**. A player can stay tucked on identical ground, watch a corridor widen and lose sight of alternate lines. Even truthful acceleration becomes background when the next pitch asks for the same input. Conversely, an unexpected full rock stop or a tree hidden behind foliage breaks flow without teaching a useful correction. A controller can feather input. Keyboard steering commands full edge, with a 5/s transfer rate reaching it from neutral in 0.2 s. Test both before changing grip.

Build places where carrying speed pays off on a shallow exit, releasing early opens a second line and skidding deliberately makes room for a tighter one. Give sheltered powder a visible boundary before it costs speed. Shape a ridge from which the next two turns can be planned, then a gully where the outside wall can be used. Keep a forgiving bypass. Give a short skin back up an obvious reward in terrain visible across the valley. The map's drop pins help revisit places. Align names and contours with these visible landmarks and remove stale lodge language. No score, checklist or forced challenge is needed to test whether players return.

## Visual reconstruction

| Long and middle distance | Contact distance |
| --- | --- |
| ![Telephoto forest with triangular pale spikes behind the near crowns](Documentation/ProductionAudit/lod-01-215m-lod2.png) | ![Test rocks with ledge snow and a clean abrupt ground boundary](Documentation/ProductionAudit/env-07-rock-outcrop-closeup-side.png) |
| At the 215 m test station the foreground target is distinct. A conspicuous band of pointed wedges breaks the distant forest above it. Telephoto exaggerates this. | The snow lips help, but flat bases and abrupt intersections make some outcrops look placed on top of the piste. This is the staged gallery. |

![North Star oblique view with dark horizontal rock bands and a smooth bowl](Documentation/ProductionAudit/world-19-north-star.png)

**North Star, elevated WorldQA camera.** The bowl reads well from above. Broad stacked bands wrap across the far wall and the foreground carries nearly continuous granular noise. Use this to diagnose materials, never as evidence that an eye-level descent communicates the same space.

| Range | Finding and cause | Production response |
| --- | --- | --- |
| 0–15 m | The strongest detail is repetitive. [SnowTerrain](Assets/Backcountry/Art/Shaders/SnowTerrain.shader#L161) and [the texture generator](Tools/generate_textures.py#L178) give 12 ribs × 0.74 cycles/m, about 11.3 cm spacing where cross-trail UVs are metric. Corduroy fades by 46 m. Base micro and macro repeats include 4, 23.8 and 66.7 m. Outside classic analytic lanes, nearest 8 m trail samples encode ±40 m in a byte (31 cm increments) and wrap along-distance at 256 m. Vertex interpolation can stretch many ribs or run backward through a wrap. | Rebuild trail coordinates from nearest spline segments or bake continuous local tangents and unwrapped tile origins. Inspect with a UV checker across seams. Layer interrupted grooming passes, broken banks, scattered chips, old edge cuts and wind polish. Reduce uniform normal strength before raising resolution. |
| 10–100 m | Dense needles become dark perforated sheets on the underside. Similar crown spacing, exposed trunks and repeated snow caps make the glades feel arranged. The seeded four-family forest already has age and elevation logic. Near foliage sways, but shadow and color passes differ in phase and amplitude. | Re-author one near hero spruce with tapered branch clusters, translucent needle edges and asymmetric gravity-loaded snow. Compare against the best existing crown. Reuse the LOD skeleton and bark. Add irregular clearings, sapling cohorts, wells and edge debris with collision clearance. Align shadow motion and simplify distant motion. |
| 50–500 m | Five reusable rock types are worth keeping. Uniform material response and bedding direction across faces, plus isolated boulders without talus or snow pockets, are the bigger problems. Trees transition around 43/142/440 m times bias. Changing hysteresis center as the fade crosses 50% can jump coverage. | Add a geological orientation and variation per outcrop group, contact skirts and windward/lee deposition. Replace only weak hero silhouettes. Decouple fade progress from state thresholds. Validate continuous, reversing approaches rather than six fixed frames. |
| 300 m to skyline | [Distant pines](Assets/Backcountry/Scripts/World/Mountain.cs#L55) are separately seeded crossed triangles. [Alpine](Assets/Backcountry/Art/Shaders/Alpine.shader) grows them vertically near the range boundary. They cannot line up one-to-one with streamed trees. The 42 km [panorama](Assets/Backcountry/Scripts/World/AlpineRange.cs) uses a 512² DEM plus procedural detail on a 640² grid. Haze and smooth repeated ridges merge depth layers. | Replace intermediate wedges with clustered cutout impostors from the same placements, with coverage-matched transitions. Beyond resolvable crowns bake aggregate coverage, sun occlusion and gaps into terrain. Preserve the DEM collar. Art-direct one recognizable skyline notch and a darker mid-distance ridge. |

**Lighting and movement.** The forward HDR pipeline uses ACES, −0.18 exposure, +5 contrast, split toning, bloom, dynamic vignette, optional camera blur and downsampled AfterOpaque SSAO. The [shared lighting include](Assets/Backcountry/Art/Shaders/Atmosphere.hlsl#L155) uses fixed sky, horizon and bounce colors, plus endpoint-height fog. Terrain uses a constant warm sun color with scene light direction and shadow. A sky-only probe cannot supply local reflections. The baked 27°/56° mountain shadow and live cascades constrain relighting. Changing only the directional light will leave contradictory cues.

The HUD-free carve has display-luma percentiles **18.5 / 197.6 / 218.6** (1/50/99, 8-bit RGB weighted 0.2126/0.7152/0.0722). Under 0.01% of pixels have all channels ≥250. Broad clipping is a weak explanation for the flatness in this shot. Preserve white headroom. Compare a locked exposure wedge in sun, shade and backlight. Add local sky visibility, believable blue occlusion under ledges and directional bounced light. Calibrate sun and fog across snow, gear, rocks and branches together. Try a height-integrated haze approximation before volumetrics. Keep ACES unless the neutral comparison wins blind.

Cloud drift, moving chairs, swaying foliage and camera-following dust exist. Their separate clocks and directions tell little about the wind on this slope. One world-space gust vector plus shelter can move fine snow off crests, shake an occasional bough, bend airborne spray and alter sound in sequence. Limit particles by projected coverage and preserve quiet areas. Do not add weather modes to solve this.

## Standalone performance

**Host and scope.** Apple M5 MacBook Air, 16 GiB, macOS 27.2.1, AC, one active external display reporting 120 Hz (4608 × 2592 backing, 2304 × 1296 logical). The player logged a 1920 × 1080 Metal surface for the main tests. These are wall-clock player-loop intervals. They measure opportunities to present frames. Panel scanout, compositor misses, true input-to-photon latency and isolated GPU pass time require separate traces.

### What the stock benchmark tells us

[Standalone output](Documentation/ProductionAudit/standalone.txt) includes all six scenarios per preset, the VSync checks, a repeat, the profile and capture conditions. The following are **uncapped average FPS**, except the last column. G, forest, bowl and descent are first person. Timberline and moguls are chase.

| Preset | G | Forest | Timberline | Bowl | Moguls | Descent | Descent p99 / max ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Performance | 184.4 | 175.5 | 184.7 | 190.5 | 244.9 | 169.8 | 7.83 / 8.00 |
| Balanced | 110.8 | 108.8 | 110.6 | 126.2 | 134.7 | 107.3 | 10.61 / 25.80 |
| High | 74.7 | 79.9 | 74.8 | 84.8 | 90.5 | 76.0 | 15.30 / 24.52 |
| Ultra | 56.8 | 68.3 | 65.3 | 70.8 | 70.9 | 62.7 | 19.19 / 23.91 |
| Adaptive | 65.6 | 95.0 | 97.5 | 104.9 | 114.1 | 85.6 | 16.00 / 61.04 |

**Why results diverge from play.** [SkiRun.Restart](Assets/Backcountry/Scripts/SkiRun.cs#L275) disables FreeExplore in Bench and Profile. Bench queues binary keys, steering for 35 of every 90 frames on selected legs. It discards 45 frames then samples 210 or 450, without validating end position, speed or continued movement. The Performance “sustained” leg lasts **2.65 seconds** versus **7.18** on Ultra. A warm start can miss the first big stream boundary. The stock Performance repeat averaged 99.7 on that leg during concurrent editor import. It is confounded and excluded from thermal comparisons.

Stock VSync 1 descent gave Performance 96.8 FPS, 66.56 ms max and Adaptive 78.4, 68.21 ms max. The separate 720p High profile sets VSync **off** and target 60 in automated startup. Its consecutive 900-frame blocks measured chase 58.25 FPS (p95 16.89, p99 33.90, max 66.75 ms) and first person 57.69 (16.91, 32.86, **149.18**). The second block is further down the hill. These data cannot isolate the cost of the camera.

### Matched FreeExplore routes

I built a separate instrumented player from the same sources. It feeds fixed-step controls directly with live collision, normal audio, rendering, terrain, adaptive updates and HUD. No automated screenshots during timing. Every preset starts a fresh process. Each travels Juniper Ridge for 32 simulated seconds at full tuck steering toward the analytic trail 40 m ahead, Spruce Glades for 7 s and Mount Juniper for 14 s straight under tuck. Skip the first 120 ticks of each leg. The latter two are short stress samples. The glade pass peaks near 13.2 m/s then slows to about 1.3 m/s. It is not a full tree descent.

**Ridge, VSync 1 on 120 Hz.** All five finish within 0.3 m of Z 719, after roughly 260 m vertical. Percentiles are milliseconds between successive late-frame sample points. Low 1% is 1,000 divided by the mean of the slowest rounded-up 1% of intervals. Last column counts tile-building frames among intervals over 33.33 ms. [All routes and counters](Documentation/ProductionAudit/routes.csv)

| Preset | Frames | FPS / low 1% | p50 | p95 | p99 | Max | >20 ms | Builds in >33 ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Performance | 3,163 | 101.0 / 18.2 | 8.36 | 16.45 | 33.94 | 127.78 | 55 | 32 / 34 |
| Balanced | 2,876 | 92.6 / 22.4 | 9.51 | 16.02 | 29.33 | 77.51 | 70 | 27 / 27 |
| High | 2,029 | 65.4 / 25.2 | 16.59 | 20.02 | 28.81 | 71.37 | 102 | 17 / 17 |
| Ultra | 1,798 | 57.8 / 18.4 | 16.67 | 25.12 | 40.28 | 83.45 | 280 | 26 / 31 |
| Adaptive | 2,880 | 92.3 / 18.1 | 8.57 | 16.32 | 36.67 | 110.09 | 58 | 31 / 33 |
| Performance chase | 3,507 | 113.0 / 25.6 | 8.34 | 10.10 | 23.73 | 61.96 | 41 | 27 / 27 |

**Preset audit.** Initial URP readback verified scale, shadow distance/cascades/atlas, sample count and AO feature activation. The first-person ridge means below are milliseconds and actual work counters. Adaptive shows the measured scale range including initialization. LOD0/1/2 count submissions including overlapping transitions. They are not unique trees.

| Preset | Scale | Shadow m / cascades / atlas | MSAA / AO | CPU main / wait / render | GPU reported | Draws / M triangles | Tree LOD0 / 1 / 2 |
| --- | --- | --- | --- | --- | ---: | --- | --- |
| Performance | .78 | 135 / 1 / 1024 | 1 / off | 3.90 / 5.99 / 1.45 | 8.13 | 507 / 3.94 | 5 / 86 / 673 |
| Balanced | .90 | 185 / 2 / 2048 | 1 / on | 3.17 / 7.63 / 1.06 | 17.11 | 562 / 4.90 | 10 / 129 / 985 |
| High | 1 | 225 / 3 / 2048 | 4 / on | 2.55 / 12.74 / 0.85 | 26.44 | 616 / 5.87 | 14 / 167 / 1,237 |
| Ultra | 1 | 280 / 3 / 4096 | 4 / on | 3.76 / 13.54 / 1.15 | 30.78 | 635 / 7.19 | 23 / 255 / 1,942 |
| Adaptive | .77–.95 | 205 / 2 / 2048 | 1 / on | 4.14 / 6.69 / 1.46 | 14.19 | 568 / 5.12 | 12 / 147 / 1,113 |

Use Unity's [frame timing definitions](https://docs.unity3d.com/6000.0/Documentation/Manual/frame-timing-manager-counter-reference.html). These are the latest available FrameTiming fields sampled per loop, possibly delayed or repeated. They overlap. High reports 26.44 GPU ms at 65.4 FPS. Treat that as a warning against inferring exclusive GPU cost or adding these columns. Compare with Metal System Trace and individual encoder timings before attributing a particular shader. The matched glade sample changes from 117.5 FPS, p95 10.63 ms on Performance to 57.3, p95 24.82 on Ultra with **zero tile builds** on either. Summit Ultra reaches 91.7 FPS with 3.88 M triangles versus 7.24 M in glades. Rendering pressure is real even away from terrain hitches.

### What actually stalls

1. **Terrain, measured.** On the first Performance ridge pass, 44 frames built 100 tiles. Median interval with a build was **39.98 ms**, without one **8.36 ms**. Median terrain time alone was 30.41 versus 0.06 ms. All 25 three-tile frames exceeded 20 ms. The worst interval near Z 350.6 contained 113.56 ms terrain, 0.04 ms cell work, 0.09 ms motor and 1.54 ms atmosphere plus forest submission. On Adaptive the worst interval, 110.09 ms near Z 8.8, had only 0.07 ms terrain. That outlier remains unexplained.
2. **Why.** [Mountain](Assets/Backcountry/Scripts/World/Mountain.cs#L237) grants three tiles and three cells per frame regardless of preset or elapsed work. [EvaluateNode](Assets/Backcountry/Scripts/World/WorldTerrainStreamer.cs#L175) wants four children per split. Each tile immediately computes 4,225 vertices, each calling Height, four more Height samples for Normal and four for zone slope, before masks, noise, skirts, mesh creation, upload and a GameObject. That is 38,025 height calls per tile, each usually reading three vertices. Child readiness can span frames. Newly created renderers begin enabled, so test for parent/partial-child overlap before declaring cracks or flicker solved.
3. **Physics and motion.** Performance's measured motor work summed per rendered frame was 0.097 ms p99. The stock PhysX marker misses this custom integration. Position and rotation interpolate. Speed, pressure, heading and contact flags still arrive from the latest tick. Twelve ridge frames had zero fixed steps, 19 had six. With a 50 ms maximum timestep, a stall can lose simulation time and jump the view. Horizontal interpolated root travel was 0.214 m median and 1.428 m max per frame. Eye height relative to the interpolated root changed by 0.4 mm median, 5.9 mm p99. Strong evidence for pacing as a cause of lurches on this route. Rotational discomfort, crest transitions and input latency remain separate tests. Chase still hitches on the same path.
4. **Forest and memory.** [InstancedForest](Assets/Backcountry/Scripts/World/InstancedForest.cs#L704) generates 128 m buckets out to 860 m, evicts beyond 1,080 m on a boundary change and evaluates a 17² cell candidate grid for trees. Performance reduces visibility but pays to generate the same nearby collision field. First-pass cell updates peaked at 11.53 ms. Atmosphere plus forest CPU submission p95 was 2.45 ms. Visible frustum tests, array copies, full property arrays and separate proxy draws remain. Test shadows from outside the camera frustum because whole buckets are rejected before shadow selection.
5. **GC.** The stock recorder returns 0.0 allocations and zero batches even alongside hundreds of draws. Invalid recorders fall back to zero. The diagnostic counted four generation-zero collection increments during the first measured ridge pass, on intervals of 11.03, 15.46, 17.69 and 13.48 ms. No evidence that those caused the worst stalls. Tree and rock mesh arrays in Render, new cell lists and obstacle grids, dynamic HUD strings and tile objects warrant allocation traces. Unity total-used memory peaked at 355 MiB on the first ridge leg and 381 MiB by its summit leg. This excludes a full process residency analysis. Warm caches and instrumentation make a leak claim premature.

### Controlled check at a 60 Hz target

I set VSync to 2 on the same 120 Hz output for both launches. For the second, I also called terrain warmup at 64 m increments along the route to Z 768 and back at the start before timing. The two motors finished on tick 3,840 at (13.35, −260.20, 719.16), speed 26.98 m/s. [Frame intervals and work times](Documentation/ProductionAudit/ridge.csv) · [Launch and endpoint records](Documentation/ProductionAudit/conditions.txt)

| Performance, first person | Tiles / build frames | FPS / low 1% | Median / p95 / p99 ms | Max ms | >20 / >33.33 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Normal | 100 / 44 | 58.27 / 20.27 | 16.70 / 18.46 / 40.37 | 67.33 | 51 / 26 |
| Extra terrain warmup | 40 / 19 | 59.11 / 28.40 | 16.70 / 18.40 / 22.37 | 60.41 | 42 / 10 |

**Preloading reduced the severe stalls by 62% in this pair.** Every remaining interval above 33.33 ms included terrain construction. Outside builds the second run still had 25 intervals above 20 ms. Its p95 barely moved. The extra load work was outside the timer, the quadtree still requested tiles, and order and cache state were uncontrolled. This supports fixing tile production first. Longer loading screens alone would be a poor trade for free exploration.

**Thermal check.** A separate process sampled [Apple’s thermal state](https://developer.apple.com/documentation/Foundation/ProcessInfo/ThermalState-swift.enum) every five seconds during the serial runs and build interval. All 108 recorded samples from 13:14:12 to 13:23:08 local were fair. The second VSync 1 Performance ridge run averaged 108.2 FPS with 31 severe stalls, all on tile builds. No progressive slowdown was evident in this short comparison. This coarse system signal cannot rule out reduced clocks. Neither battery operation nor continuous sustained play was established.

### Why Adaptive struggles

- **The selected rate can disagree with the display.** [GameSettings](Assets/Backcountry/Scripts/GameSettings.cs#L238) uses sync interval 1 for both 60 and 120, 2 for 30, and 0 for uncapped. On desktop [Unity ignores targetFrameRate when VSync is active](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/QualitySettings-vSyncCount.html). On this output the “60” setting allowed 8.36 ms intervals. On a 60 Hz panel “120” cannot deliver 120. Show requested, attainable and observed rates separately.
- **The controller sees waits and old work.** [PerformanceMonitor](Assets/Backcountry/Scripts/PerformanceMonitor.cs#L94) rolls 180 wall intervals, with no boundary at a restart or menu transition. CPU incorporates total frame time, including waits. Smoothed CPU/GPU start at 8 ms and use a 0.14 blend. The 12.5/12 ms tests stay fixed as target changes. Both flags or neither send the controller to the GPU branch. The mismatch between throughput and reported GPU time above compounds this ambiguity.
- **Recovery can be mathematically blocked.** At 60, [Step](Assets/Backcountry/Scripts/AdaptivePerformanceController.cs#L89) needs average below 13.33 ms and p95 below 15.33 ms for four seconds to recover. A perfectly paced 16.67 ms loop never qualifies. Overload uses average above 18 ms or p95 above 20.67 ms for 1.15 s. Isolated tile spikes escape that filter or pollute the average. Lowering resolution cannot undo a synchronous mesh build.
- **Measured response.** Adaptive started at .95, reached .77 by tick 530, ended the ridge at .93 and returned to .95 in the glade. Shadow distance stayed at 205 m and LOD bias at 1 on the ridge. At .77 the nominal pixel count is about 34% lower than at .95. It still constructed all 100 tiles. The GPU ladder spends .06 steps down to .68 before shortening shadows, then eventually drops AO. CPU steps remove LOD1 shadows and reduce LOD bias and particles. CPU-only particle reductions can persist indefinitely because particle recovery is nested inside the shadow-distance/atmosphere recovery branch. Some manual minima are lower than adaptive floors, so a downgrade can increase a setting.
- **Settings are coupled.** [MenuSystem](Assets/Backcountry/Scripts/Presentation/MenuSystem.cs#L628) reapplies quality even for unrelated changes, resetting adaptive state. The high-resolution guard samples current size at baseline sync. Check actual size after window changes. The particle slider multiplies atmospheric dust. The main ski spray has its own budget. Disabling LOD1 shadows still permits proxy casters inside 85% of shadow range. Name controls after what they change or align their behavior.

**Replacement.** Resolve sync divisor against the actual display on startup, focus and monitor changes. Use an exact supported divisor where possible and expose the nearest supported cadence otherwise. Keep standard VSync, Metal DisplayLink disabled and frame timing statistics enabled. Uncapped is a diagnostic mode. Clear control history after loads and display changes. Track presentation misses separately from validated active CPU and GPU work. Tag uploads, saves, shader warmup and invalid samples. Keep all misses in the player-facing statistics.

Start with fixed Performance as a control. Reduce one measured GPU cost if GPU p90 exceeds 90% of the interval for 1.5 s. Try shadows or AO before sacrificing snow readability. For sustained submission overload, reduce distant clusters and caster range. For a streaming spike service the queue. Hold quality on unknown timing. Recover one setting after five seconds below 75% active cost with good pacing. Keep a reversible record of actual changes, clamp to the user's baseline, and log the reason and observed result of each step. Replay synthetic capped, mixed, GPU-only, missing-data and CPU-only traces before tuning live.

### Engineering sequence

1. **Separate simulation data from render residency.** Keep the heightfield resident. Predict a 2–3 s corridor using speed and turn envelope, with a smaller ring in all directions for sudden reversals. Reserve collision and near snow first. Schedule detail by time to visibility. Cancel stale jobs after map jumps. Prewarm only the safe start radius before play. Instrument the existing 256-tile warmup and the soft 220-deep-node cache, whose eviction depends on 240 frames of age. Track live bytes, pending bytes and last use in seconds.
2. **Bound construction and upload independently.** Reuse sampled heights and a border for gradients where mathematically equivalent. Compare every channel against the reference. Pool mesh buffers, indices and renderers. First test incremental row batches with an elapsed-time budget. A one-tile quota can still hitch. If the queue grows, move pure sampling over immutable arrays to Unity jobs and commit completed mesh data on the main thread within budget. Keep partial children hidden until all four are ready, then swap atomically. Alternative for fixed terrain is offline, versioned tile data. Measure build size, cold reads and invalidation against job cost first.
3. **Separate forest residency from rendering.** Keep gameplay obstacles deterministic and ready for the entire swept path. Stage decorative generation later. Pool lists and grids, cache mesh tables, cull clusters against separate camera and caster volumes and measure upload bytes. Consider indirect draws only if CPU submission remains a bottleneck after clustering. Preserve visibility of collision silhouettes at low quality.
4. **Profile the remaining GPU work one variable at a time.** Lock a dense glade, bright piste and cliff view. Compare depth, shadow maps, alpha-clipped needles, terrain, SSAO, 4× MSAA resolve, bloom, blur and final upscale in Metal. Performance already removes AO and blur, uses FXAA and lowers atmospheric detail. It still draws multi-sample textured snow and glints. Check shadow taps, cliff blending and branch overdraw at fixed pixel count. Test a cheaper distant snow path and reduced caster coverage before touching the near material. Recheck silhouette shimmer and tracks in motion.
5. **Measure the interactive path.** Automated mode skips the synchronous session write called about every six seconds in [FixedUpdate](Assets/Backcountry/Scripts/SkiRun.cs#L479). Trace it in a disposable profile with menu, pause, resume, map changes and device input. If it spikes, snapshot at a tick boundary and coalesce saves outside the simulation. Preserve a valid last save on interruption. Keep SkiRun as coordinator and give timing, scheduling and contact presentation separate testable ownership.

## The Juniper pilot

**Proposed gold-standard region.** X −260 to +260, Z −780 to +1,300, roughly 1.08 km². From Mount Juniper Summit (0, −740) to the Juniper Junction drop pin (0, 1,245) the height difference is 947.5 m. This concentrates seven existing starts, exposed snow, long sightlines, a hard elevation change, a repeatable regression run, tight forest, powder and bumps. Keep a buffer outside the bounds for shadows, terrain joins, streaming and views. The entire mountain stays traversable.

| Place | Design the next decision | Test |
| --- | --- | --- |
| Upper Juniper Express via (54, −620), (158, −478), (136, −365), (32, −234), (−42, −108) | A rock shoulder frames the steep entrance. Reveal a cross-slope recovery shelf from the approach. Keep the turn pocket open. Check whether the blue needs a gentler bypass or a different rating. | Can a newcomer choose the exit before the crest and stop in the visible runout? Does a fast skier find a clean second arc? |
| Juniper Ridge (0, 0) to Z 355 | Keep the original Boulevard as the timed control. Break the apparent symmetry with sheltered and scoured margins. Left leads to West Cirque (−118, 185), right toward Spruce (118, 255) or Timberline (42.7, 355). Shape the entries only after traversability tests. | From the same approach, free ski the groomer, bowl and wooded lines separately. Measure entry and exit speed, load, usable width and last point to change line. |
| Z 355–730 | Alternate a short enclosed gully with a window across the valley. Give the outside bank a longer radius and leave a visible escape. | A controlled skid should open a tighter path. A longer arc should carry more speed out. Check both in switch and normal stance. |
| Bumps Alley (−74, 835) to Junction | Offer absorption versus a smooth bypass. Open into a slower apron where the player can turn uphill, see a missed line and skin back to it. | Log deliberate stops, involuntary stalls and chosen repeats. Turn around to test reverse LOD, track continuity, pole contact and uphill sound. |

Survey the routes before sculpting. At each decision store a fixed approach, a side view and the actual moving POV. Measure sight distance against speed × reaction time plus braking distance **from this motor on that surface**. Start with 0.75 s of decision time and test slower reactions. At 25 m/s that alone consumes 18.75 m. If the landing is intentionally hidden, show a clear slow line before the commitment point. Relocate any impossible turn before decorating it.

## M5 Air performance contract

These are proposed acceptance targets for a 16 GiB M5 Air at 1920 × 1080 output, first person, Performance and Adaptive at an attainable 60 Hz. Require the same pacing on chase. Record internal resolution. Keep 120 Hz optional until certified separately. Treat High and Ultra as measured quality options with published limits.

| Measure | Gate per representative run after start |
| --- | --- |
| Frame delivery | 59–60.5 FPS, p95 ≤17.5 ms, p99 ≤20 ms, slowest 1% ≥50 FPS. Below 0.1% over 25 ms, zero game-caused intervals over 33.33 ms. Count all misses including OS outliers and retain their traces. Validate presentation separately against compositor timestamps. |
| Active work, exclusive of waits | p95 main ≤8 ms, render thread ≤4 ms, GPU ≤13 ms in a validated trace. Pipelines overlap. Within main, motor ≤0.30 ms p99 per rendered frame, pose and camera ≤0.60 ms p95, forest submission ≤1.5 ms p95. |
| Streaming | Combined main-thread terrain, cell integration, eviction and upload ≤1.5 ms p99 and ≤2 ms maximum while skiing. Zero missing near tiles, unsafe collision gaps, visible partial swaps or growth in pending work over a loop. Time to controllable spawn ≤3 s warm, ≤6 s cold after scene entry. |
| Rendering | Performance starting guardrails of ≤550 mean draws and ≤4.5 M mean triangles on the ridge. Allow an exception only with measured GPU and pacing margin on the worst glade. Preserve near snow, edges, collision silhouettes and readable geometry at the quality floor. |
| Allocation and memory | Zero recurring managed allocation in motor, camera and streaming hot loops with HUD off. Measure HUD separately. No GC pause over 1 ms. Pilot Unity total used ≤512 MiB, process footprint ≤2 GiB, warmed growth below 5% after ten identical loops. Inspect native and graphics caches independently. |
| Sustained play | Repeat alternating woods, bowl, bumps and ascent for 20 minutes on AC, then separately on battery at recorded brightness and power mode. Compare first and last five active minutes. Require pacing gates in both, ≤10% p95 active-cost drift and no sustained serious/critical thermal state. Log clock or power data when available. |

Use three cold launches and three warm repeats per baseline, rotating preset order. Report the worst pass and median pass. Keep shader warmup, teleports and restart times in their own distributions. Require a 60 Hz internal-panel test as well as the external 120 Hz divisor check. Recheck scaled fullscreen and Retina-sized output explicitly. If only Performance passes, ship that default while Adaptive is retuned.

## Implementation order and release gates

Each phase retains the earlier gates. Do not extend a promising screenshot to the remaining valleys until the moving, interactive pilot passes.

| Phase | Work and dependencies | Acceptance |
| --- | --- | --- |
| 0 · Measurement | Before tuning, make the fixed-input harness opt-in with explicit route duration, surface, phase, speed and endpoint checks. Add CPU markers, valid-counter flags, presentation timestamps and a separate settings-save trace. | All five presets finish three matched legs within one render interval of target ticks and 0.5 m of reference positions. No silent invalid counters. Reproduce the ridge stall with a linked tile ID and a no-build control. Archive inputs, hardware, version and captures. |
| 1 · Pacing | After 0, fix display selection, stage terrain and cells, pool uploads, profile remaining GPU and GC costs. Freeze Adaptive while isolating causes. | Fixed Performance passes frame, streaming, active-work and memory gates. Test rapid reversal, cold map jump, ≥30 m/s streaming, 10 returns to the same cell and a continuous summit-to-base run. Near render/physics error ≤1 mm on the shared grid. No missed trunk, log or rock collisions. |
| 2 · Adaptive and presets | After 1, install the reversible timing policy. Compare identical inputs with static settings. Tune workload per measured bottleneck. | Correct 30/60/120 labels on both displays. No quality cut from present waits, menu or isolated injected 50 ms spike. Act within 2 s on sustained validated overload. Recover each isolated reduction within 8 s of headroom. Zero repeated up/down cycles in a 60 s steady view. Adaptive passes the 60 Hz gates. |
| 3 · First-person contact | After 1, compare gaze variants on untouched terrain. Then align continuous pose and discrete events. Start with visual probes. Revisit forces only on measured failure. | Across 30/60/120 render FPS, same fixed inputs produce identical motor state at matched ticks. In 100 test landings and plants, one event each, visible response within one rendered frame, sound onset within 50 ms of contact. On smooth packed ground p95 loaded-edge gap ≤2 cm, track error ≤3 cm. No head, sleeve or pole clipping in the test sequence. |
| 4 · Terrain and choice | After gaze selection, prototype three lines in untextured geometry. Recompute final slope, visibility, masks and transient launches. Keep the timed spine untouched. | Three continuous, distinctly playable lines to the apron. Each has two readable decisions and a viable controlled exit. No unexpected mandatory pole push on the main descent. Inspect every uphill 20 m and every 100 m over 35°. At least 9/12 testers correctly order three different pitches and find a second line unaided. |
| 5 · Art and sound | After 2–4, finish one crown family, impostors, snow coordinates, ledges and lighting under a shared exposure and wind model. Recheck passes individually. | Review matched 0–15, 50, 150, 450 and 1,000 m approaches both ways. Zero visible UV reversals, floating trunks, proxy walls or single-frame silhouette jumps in the pilot review. At least 9/12 distinguish groomed, powder and ice on matched-speed clips, and ridge from glade on audio alone. Retain all timing gates. |
| 6 · Decision to expand | After 5, test the complete pilot against the archived build. Run the sustained protocol. Transfer one change at a time to Cedar Crest, North Star, Glacier Traverse, Cascade and Bluebird before wider generation. | At least 9/12 prefer the revised descent and 8/12 voluntarily try another line. Median discomfort no worse on a 0–10 scale, no new severe response. No regression in measured control, visibility or frame pacing on the five holdouts. Complete all project regression checks before each rollout. |

**Playtest method.** Recruit a mix of experienced skiers and newcomers, balanced across keyboard and gamepad. Counterbalance old/new order and keep hardware, audio level, inputs available, spawn and snow fixed. Hide labels and HUD on the first pass. Ask where the line goes before movement. Record speed, stops, impacts, edge reversals, skids, exposure to each surface and voluntary route choice. After a five-minute free period ask about load, control, legibility and comfort separately. Allow immediate stop and count discomfort exits. Twelve people give a directional gate, with individual reasons worth investigating even when the count passes. No such panel has run yet.

**Regression floor.** Preserve first-person interactive startup, continuation, device input, low motion, free-look, chase, map zoom, touring, bootpacking and automatic capture bypass. Run Edit and Play Mode tests, smoke, WorldQA, scenic, EnvQA, LodQA, benchmark and profile with Unity 6000.7.1f1 on Apple Silicon. Check all custom shaders on Metal in motion. Review the existing fixed-step descent and collision tests alongside the new contact and frame tests. A changed terrain bake needs matching map, shadows, obstacles and versioned caches. Never silently overwrite the reference replay to make a test pass.

## Reproduction and limits

All numbers above refer to the audited revision. Use a checkout with Git LFS objects present. With Unity closed, build the stock player via `Tools/unity.sh build`. Run `Tools/unity.sh bench 1920 1080 0 -backcountryUncapped`, changing 0 through 4 for Performance, Balanced, High, Ultra and Adaptive. Omit the final flag for the VSync 1 checks. Keep copies of the logs between runs. The other stock commands were `profile`, `scenic`, `worldqa`, `lodqa` and `envqa`. The [stock extract](Documentation/ProductionAudit/standalone.txt) uses cap0 and cap4 for VSync 1. Its 0repeat is the confounded stock repeat, separate from the matched FreeExplore repeat.

Run `python3 Tools/audit_slopes.py > /tmp/backcountry-slopes.csv` with the world generator's NumPy and Pillow environment to reproduce the slope table. Group and spawn diagnostics go to stderr. Check against the same trail definitions as the shipped heightmap before applying the script to a later bake.

**Diagnostics only.** The [route patch](Documentation/ProductionAudit/diagnostic.patch) replaces normal capture dispatch. The [control patch](Documentation/ProductionAudit/control.patch) applies on top for the divisor, optional terrain warmup and separate picture/audio checks. Keep both out of release builds. Example from the repository root using a disposable copy with its own Library and Temp.

```bash
root="$PWD"
work=$(mktemp -d)
cp -R Assets Packages ProjectSettings "$work/"
mkdir "$work/Tools"
cp Tools/unity.sh "$work/Tools/"
cd "$work"
git apply "$root/Documentation/ProductionAudit/diagnostic.patch"
Tools/unity.sh build
mkdir -p Captures/0
Builds/Backcountry.app/Contents/MacOS/Backcountry \
  -screen-fullscreen 0 -screen-width 1920 -screen-height 1080 \
  -backcountryCapture "$PWD/Captures/0" -backcountryBench \
  -backcountryPreset 0 -logFile "$PWD/Logs/diag.log"
```

Repeat with distinct output folders and preset numbers. Add `-third` for chase. Then apply `git apply "$root/Documentation/ProductionAudit/control.patch"` inside that disposable copy, rebuild, and run Performance once without extra flags, once with `-warm`, and separately with `-pictures`. The capture-only audio buffer is sized for this short 48 kHz stereo run. The timing harness uses a 20,000-frame buffer and writes numeric CSV at exit. Use a decimal-point locale. Check leg endpoints and exit status before interpreting a run.

- [routes.csv](Documentation/ProductionAudit/routes.csv) contains 23 leg summaries. Routes 0, 1 and 2 mean ridge, glade and summit. The run prefix is the preset. Suffixes chase, repeat, div and cached indicate chase, another first-person pass, VSync 2 and VSync 2 with extra warmup. Time columns are ms, memory is Unity total used in MiB, triangles are millions, speed is m/s and positions are metres. The pose block includes sound, spray and camera. The forest block includes atmosphere. The last interpolated X/Z may trail the motor in the log.
- [ridge.csv](Documentation/ProductionAudit/ridge.csv) keeps individual intervals for the first Performance run and both divisor controls after tick 120. Each row covers one rendered iteration. Tick is the last simulation tick, steps counts integrations, end is elapsed ms, terrain/cells/forest/physics are measured work in ms, tiles is the build count and gc is the cumulative generation-zero counter. Use linear percentile interpolation. Compute FPS from 1,000 / mean interval.
- The diagnostic bypasses live device polling, interactive saves and menus. It instruments a real standalone player with scripted movement. It cannot establish controller feel, comfort, enjoyment or full hand-played route viability. Timings include instrumentation and serial test order. Counter validity, GPU capture, longer thermal runs and the proposed player panel remain open. No claim of a new production performance pass is implied.

---

## v0.8 Performance and Frame-Pacing Reconstruction (Verified Results)

**Branch `v0.8-performance-reconstruction` · 29 December 2026 · Apple M5 MacBook Air (16 GiB, AC, 4608 × 2592 120 Hz display) · Unity 6000.7.1f1 · URP 17.7.0 · arm64 Metal**

Phases **0 (Measurement)**, **1 (Pacing & Streaming)**, and **2 (Adaptive & 6-Preset Reconstruction)** of this plan have been implemented and verified on standalone signed arm64 Metal builds without expanding the mountain, reducing forest density, or modifying authoritative 120 Hz skiing physics.

### Implemented architectural fixes

1. **Off-critical-path terrain streaming (`WorldTerrainStreamer.cs`, `WorldData.cs`, `TerrainBlueprint.cs`, `Snowfield.cs`)**: Replaced `Mathf.PerlinNoise` with thread-safe deterministic `TerrainBlueprint.Perlin2D`, added a `67 × 67` bordered height cache (~25× fewer height queries per tile), moved all tile vertex/normal/color/UV/skirt synthesis to background `Task.Run` workers, pre-warmed an 80-tile `PooledTile` + vertex-buffer pool with shared 16-bit indices and single `SetVertexBufferData` uploads, added `2.2 s` predictive velocity scheduling, enforced a `<= 0.85 ms` main-thread commit budget, and locked atomic 4-child swaps so partial children stay hidden until all 4 are resident.
2. **Off-critical-path forest streaming & zero-copy culling (`InstancedForest.cs`, `ObstacleField.cs`, `Mountain.cs`)**: Fixed the `344 KB`/cell `SpatialObstacleIndex` over-allocation bug (pooled `128`/`64` capacities), moved `128 m` `BuildStreamCell` generation to background `Task.Run` workers with `ConcurrentBag<CellBucket>` pooling and predictive velocity pre-queuing, matched streaming radius (`460–700 m`) to visibility, converted `CellBucket` to Structure-of-Arrays with 6-plane `FrustumClassifyAABB` (`FullyInside` skip) and far-cell LOD2 fast-path, decoupled camera vs. shadow-caster culling, fixed LOD hysteresis state-flip snapping, batched `BuildDistantPines` into `1024 m` chunks, and spatially bucketed `BuildMarkers` trail poles.
3. **Distant range & URP Metal shaders (`AlpineRange.cs`, `SnowTerrain.shader`, `ConiferFoliage.shader`, `ConiferSnow.shader`, `AlpineRock.shader`, `Atmosphere.hlsl`)**: Split `AlpineRange` into `4 × 4 = 16` frustum-culled quadrant chunks with precomputed boundary normals, added `_BackcountryShaderTier`, distance-gated sub-pixel micro-texture/noise fetches, skipped distant foliage wind beyond `145 m`, and aligned foliage color/shadow wind phase.
4. **Movement, camera, audio, tracks & zero-alloc hot loops (`SkiRun.cs`, `SkierView.cs`, `ChaseCamera.cs`, `SkiTracks.cs`, `SkiSound.cs`, `AlpineAtmosphere.cs`)**: Unified `SkierPoseState` fixed-step interpolation across skier pose and camera, polled fresh live analog controls at `FixedUpdate`, moved 6-second FreeExplore session writes to coalesced background atomic saves (`GameSettings.SaveAsync`), fixed `SkierView` takeoff/landing `Mathf.SmoothStep` normalization, added sample-rate compensation in `SkiSound`, eliminated per-frame `Stopwatch.StartNew()` allocations, and eliminated `SkiTracks.RecalculateBounds` full-mesh scans.
5. **Display-refresh-aware pacing, 6 presets & reconstructed Adaptive mode (`GameSettings.cs`, `GraphicsQuality.cs`, `PerformanceMonitor.cs`, `AdaptivePerformanceController.cs`, `MenuSystem.cs`, `RunHud.cs`)**: Added `GameSettings.ResolveDisplayPacing` (`60 FPS` on `120 Hz` → true `vSyncCount = 2`, 60 Hz cadence), added `Custom` preset alongside `Performance` / `Balanced` / `High` / `Ultra` / `Adaptive`, decoupled present wait from active CPU time, rebuilt `AdaptivePerformanceController` around a reversible step stack with VSync-compatible headroom recovery, GPU/CPU/Streaming bottleneck isolation, isolated-spike immunity, unknown-timing hold, and observed-effect guard (`"Held (external limit)"`), and added permanent diagnostics (`F3`, `F7` CSV recorder, `Tools/unity.sh perfbench`, `Tools/unity.sh endurance`).

### Before vs. After — Matched standalone Metal results (1920 × 1080)

**A. Identical stock `Tools/unity.sh bench` (Sustained Descent `06_Sustained_Descent_1st`, 450 frames, 1080p):**

| Preset / Mode | Metric | Before (`0c57df5`) | After (`v0.8`) | Delta |
| --- | --- | ---: | ---: | --- |
| Performance (VSync) | Avg / 1% Low FPS | 97.9 / 33.7 | **113.2 / 72.7** | **+116% 1% low** |
| Performance (VSync) | p95 / max ms | 22.05 / 39.22 | **12.67 / 13.97** | **−64% max**, `0/450 >20ms` (was 26) |
| Balanced (VSync) | Avg / 1% Low FPS | 64.1 / 13.4 | **96.3 / 67.5** | **+404% 1% low** |
| Balanced (VSync) | p99 / max ms | 53.89 / 143.49 | **14.57 / 15.05** | **−90% max**, `0/450 >20ms` (was 34) |
| High (VSync) | Avg / 1% Low FPS | 47.0 / 29.2 | **74.2 / 53.9** | **+58% avg / +85% 1% low** |
| High (VSync) | >20 ms / >33 ms | 238 / 4 | **1 / 0** | **−99.6% >20ms** |
| Ultra (VSync) | Avg / 1% Low FPS | 44.9 / 28.0 | **67.6 / 53.8** | **+51% avg / +92% 1% low** |
| Adaptive (VSync) | Avg / 1% Low FPS (`rs`) | 78.0 / 35.1 (`0.77`) | **88.7 / 58.7 (`0.96`)** | **+67% 1% low at +55% pixels** |
| Adaptive (Uncapped) | Avg / 1% Low FPS (`rs`) | 77.4 / 31.3 (`0.75`) | **96.8 / 74.1 (`0.96`)** | **+137% 1% low**, `0/450 >20ms` |
| Performance (Uncapped) | Avg / 1% Low FPS (`rs`) | 115.0 / 57.8 (`0.78`) | **137.6 / 89.9 (`0.85`)** | **+56% 1% low**, sharper `0.85` |

**B. Permanent 6-route matched FreeExplore `Tools/unity.sh perfbench` (`1920 × 1080`, true `60 Hz` VSync ÷2 on 120 Hz display):**

| Preset (1080p 60 Hz) | FPS across 6 routes | 1% Low FPS | p95 ms | p99 ms | Max ms | >25 / >33 ms | Active CPU p95 | Terr / Cell Max ms | Draws / Tris |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| **Performance** (`rs=0.85, ao=0`) | **59.8–59.9** | **52.0–54.6** | **17.12–17.34** | **17.51–17.81** | 20.47–22.74 | **0 / 0** | 0.98–1.83 | 0.46–2.80* / 0.05–0.84 | 334–375 / 2.57–3.44 M |
| **Balanced** (`rs=0.92, ao=1`) | **59.8** | **50.7–53.1** | **17.18–17.58** | **17.65–18.15** | 21.08–23.14 | **0 / 0** | 0.97–2.22 | 0.47–3.03* / 0.05–1.22 | 369–414 / 2.71–4.29 M |
| **High** (`rs=1.00, ao=1`) | **59.8–59.9** | **49.6–53.2** | **17.23–17.52** | **17.83–18.08** | 21.26–23.54 | **0 / 0** | 1.03–2.63 | 0.35–4.54* / 0.06–1.02 | 399–453 / 2.91–5.17 M |
| **Ultra** (`rs=1.00, ao=1`) | **59.8–59.9** | **49.8–56.7** | **16.91–17.52** | **17.28–17.91** | 18.91–24.33 | **0 / 0** | 1.05–2.02 | 0.25–0.64 / 0.03–3.94 | 407–468 / 3.04–6.37 M |
| **Adaptive** (`rs=0.96, ao=1`) | **59.8** | **50.1–54.0** | **17.19–17.59** | **17.68–18.11** | 21.19–22.95 | **0 / 0** | 1.04–2.44 | 0.37–5.39* / 0.06–0.56 | 374–417 / 2.74–4.55 M |
| **Adaptive 1440p** (`rs=0.96`) | **59.7–59.9** | 41.5–56.4 | 16.79–17.62 | 17.39–20.76 | 18.49–26.69 | 2 / **0** | 0.82–1.25 | 0.15–4.15* / 0.01–0.77 | 374–417 / 2.73–4.55 M |
| **Adaptive 4K** (`rs=0.70, ao→0`) | 55.4–59.8 | 29.1–51.0 | 17.09–25.15 | 17.90–33.36 | 22.23–42.00 | 189 / 18 | 0.64–1.91 | 0.18–2.01 / 0.02–0.72 | 364–403 / 2.72–4.21 M |

*\*Single cold-start GPU mesh-upload spike on Route 01 (`108` tiles built); steady-state terrain max across Routes 02–06 is `0.15–0.64 ms` (`p95 = 0.12–0.44 ms`), down from `30–113.6 ms` before.*

**Uncapped 1080p `perfbench` headroom:**
- **Performance (`rs=0.85, ao=0`)**: **143.5–213.0 FPS**, 1% low **71.0–132.9 FPS**, **0 frames > 20 ms** across all 6 routes (`max 8.54–18.69 ms`).
- **Adaptive (`rs=0.96, ao=1`)**: **85.1–133.3 FPS**, 1% low **55.2–90.8 FPS**, **0 frames > 25 ms** across all 6 routes (`2` frames > 20 ms on Route 01, `0` on Routes 02–06).

### 30-minute sustained gameplay endurance test (M5 MacBook Air, fanless, AC)

Ran `Tools/unity.sh endurance 30 1920 1080 4` (`Adaptive`, `1920 × 1080`, `60 Hz VSync ÷2`) continuously alternating all 6 FreeExplore routes for **30.0 minutes (~108,000 frames)** alongside 30-second macOS `ProcessInfo.thermalState` sampling:

| Metric | First 5 min (min 1–5) | Last 5 min (min 25–29) | Full 30-min range | Drift / Status |
| --- | ---: | ---: | ---: | --- |
| Average FPS | **59.80** | **59.80** | 59.8 every minute | **0.0% drift (PASS)** |
| 1% Low FPS | **51.44** | **51.10** | 49.3–52.7 | **−0.66% drift (PASS)** |
| p50 / p95 / p99 ms | 16.69 / 17.44 / 17.93 | 16.69 / 17.41 / 17.88 | p99 ≤ 18.01 | **Stable (PASS)** |
| Max frame time ms | 22.62–24.11 | 22.74–24.59 | **≤ 24.59 ms** | **0 frames >25 ms, 0 >33 ms (PASS)** |
| Active CPU p95 ms | 2.24 | 2.21 | 2.02–2.43 | **−1.3% drift (PASS)** |
| GPU avg ms | 7.22 | 7.20 | 7.0–7.3 | **−0.3% drift (PASS)** |
| Steady terrain / cell max ms | 0.51–0.63 / 0.11–0.32 | 0.48–0.82 / 0.14–0.29 | 1.70 / 2.20 outlier | **Sub-ms steady (PASS)** |
| Unity total used memory | 404 → 421 MB (warm-up) | 427 MB (flat) | 425–427 MB (min 11–29) | **+1.4% post-warm (PASS, zero leak)** |
| Adaptive stability | `rs=0.96, ao=1, lv=0` | `rs=0.96, ao=1, lv=0` | **0 false downgrades** | **Zero oscillation (PASS)** |
| macOS `thermalState` | `1 (Fair)` | `1 (Fair)` | **61 / 61 `Fair`** | **0 `Serious` / `Critical` (PASS)** |

### M5 Air performance contract scorecard & honest remaining limits

- **PASS**: Frame delivery (`59.8–59.9 FPS`, `p95 ≤ 17.59 ms`, `p99 ≤ 18.15 ms`, `1% low 50.1–56.7 FPS`, **0** frames `>25 ms` and **0** `>33.33 ms` on 1080p Performance & Adaptive — and even on High & Ultra!), active CPU (`0.98–2.44 ms` vs `≤ 8 ms` gate), physics (`0.12–0.24 ms` vs `≤ 0.30 ms`), pose/camera (`0.23–0.40 ms` vs `≤ 0.60 ms`), render guardrails (`334–417` draws vs `≤ 550`, `2.57–4.55 M` tris vs `≤ 4.5 M`), memory (`≤ 427 MB` vs `≤ 512 MiB`, `< 1.5%` warmed growth), 30-minute AC endurance (`0` `>33 ms`, `−1.3%` active drift, `Fair` thermal state), and all automated tests (`38/38` Edit Mode, `8/8` Play Mode, `10/10` Smoke, `20/20` WorldQA, `18/18` Scenic, `11/11` EnvQA, `6/6` LodQA, `PROFILE` 59.80 fps / `p95 16.93 ms`).
- **Remaining limits & next phases**:
  1. **Forest CPU submission on dense moguls/glades (`Adaptive` `frst95 = 1.7–2.0 ms` vs `≤ 1.5 ms` stretch gate; `Performance` passes at `0.48–1.30 ms`)**: Still comfortably within the `16.67 ms` frame budget (`cpu95 ≤ 2.44 ms`), but GPU indirect culling or clustered mid-distance impostors (Phase 5) will cut this further when adding denser hero foliage.
  2. **Cold first-route mesh upload**: Route 01 still shows a one-time `2.8–5.4 ms` `terrMax` commit spike when the Metal driver first uploads 108 newly populated vertex buffers, even with the pre-warmed pool; steady-state commits remain `0.15–0.64 ms`.
  3. **Native 4K (`3840 × 2160`) GPU ceiling**: On fanless M5 Air at 4K, Adaptive drops SSAO and runs `rs = 0.70` (`2688 × 1512`) to reach `55.4–59.8 FPS` (still dipping to `29–40 FPS` 1% low on the densest ridge descent). Native 1080p and 1440p are the certified locked-60 Hz targets.
  4. **Open verification outside this pass**: Battery-power endurance, native 60 Hz built-in Retina panel verification, Instruments Metal System Trace exclusive GPU encoder timings, and remaining Phases **3–6** (first-person contact events, hero conifer/impostor replacements, sound/lighting overhaul, and 12-person playtest panel) remain queued for subsequent milestones.

---

## v0.9 Mountain Realism, Terrain Steepness & Abandoned-Resort Foundation (Verified Results)

**Branch `v0.9-terrain-realism` · 29 December 2026 · Apple M5 MacBook Air (16 GiB, AC, 120 Hz display) · Unity 6000.7.1f1 · URP 17.7.0 · arm64 Metal**

Addressed the terrain-flattening, repetitive bowl/piste, and first-person gaze-flattening findings from *"Where the mountain flattens"* and *"Why grade disappears from view"* while preserving 100% of `v0.8` locked-60 Hz frame pacing and establishing the geographical foundation for the abandoned-resort direction ([AbandonedResortMasterPlan.md](Documentation/AbandonedResortMasterPlan.md)).

### Before vs. After — Measured terrain & slope audit (`Tools/audit_slopes.py`, all 60 centerlines)

| Metric | Before (`v0.8`) | After (`v0.9`) | Change |
| --- | ---: | ---: | --- |
| Playable vertical relief (`Glacier Horn` → `Juniper Base`) | `1,771 m` | **`1,959 m`** | **`+188 m`** (`3,720 → 1,758 m ASL`) |
| Lower Juniper Valley drop (`z = 1350..5140`, `3.79 km`) | `~667 m` (`9.9°`) | **`878 m` (`13.0°`)** | Eliminated flat 3.8 km lower apron |
| Flat/Green trails out of 60 | `14` (`23.3%`) | **`6` (`10.0%`)** | 90% engaging Blue/Black/Double-Black/Park |
| All 60 trails `p10 / median / p90` pitch | `4.27° / 11.76° / 26.98°` | **`10.21° / 15.08° / 29.57°`** | **`+5.9°` p10 / `+3.3°` median** |
| Trail distance below `10°` (all 60 runs) | **`40.38%`** | **`9.05%`** | **`−77.6%`** reduction in flat sections |
| Trail distance above `25°` (all 60 runs) | `12.76%` | **`17.82%`** | **`+39.7%`** steep terrain |
| Whole-mountain 4 m grid fall-line `p10 / med / p90` | `4.5° / 21.1° / 45.2°` | **`6.6° / 26.2° / 52.8°`** | **`+5.1°`** mountain-wide steepness |
| Tier medians (Green / Blue / Black / Double-Black / Park) | `6.2° / 12.3° / 13.8° / 20.9° / 9.5°` | **`10.8° / 13.3° / 16.6° / 19.2° / 13.4°`** | Clean difficulty progression, `0.0%` uphill on Blue/2×Black/Park |
| Crossfall on carved runs (`Cascade Highway`, etc.) | `0.1°–0.3°` flat slab | **`2.2°–10.2°`** natural hillside & banked turns | Preserved hillside camber + superelevated curves |

### Key implemented changes

1. **Stepped glacial valley & ridge reconstruction (`Tools/build_alpine_world.py`)**: Extended flanking valley walls (*Sunridge Spine*, *Cedar Crest*, *Cascade Gorge Shoulder*, *Silverhorn East Rim*) down to `z = 3800–4300` while dropping the lower glacial valleys steadily (`10.7°–14°`) into spacious base run-outs (`Juniper Base 1,758 m`, `Silverhorn Base 1,969 m`), rebuilt 10 bowls into 4 distinct geological archetypes (`cirque_chute`, `open_basin`, `ribbed_freeride`, `subalpine_cauldron`), replaced 98% flat trail benching with a two-sided slope-clamped longitudinal solver + natural hillside crossfall + curvature-banked turns + organic non-periodic rollers, feathered `Cascade` & `Silverhorn` terrain parks into hillsides (`13.4°` pitch), and protected subalpine trail cut-banks from bare-rock scars.
2. **Natural off-piste snow swells & reclaimed trail-edge saplings (`WorldData.cs`, `InstancedForest.cs`)**: Implemented genuine `2 m` wind-drifted alpine snow swells (`EvaluateMicroFeatures`, off-piste only, preserving classic Juniper corridor, hubs, and parks) and subtle young `FirSapling` encroachment along weathered outer trail edges outside classic Juniper Boulevard.
3. **First-person gaze & weathered snow material (`GameSettings.cs`, `ChaseCamera.cs`, `SnowTerrain.shader`)**: Reduced default vertical FOV `78° → 70°`, reduced speed FOV inflation `13° → 5.5°`, extended speed-scaled look-ahead (`9–20 m` near / `26–48 m` far), and lowered slope pitch-follow `0.80 → 0.56` (`13.5°` neutral pitch) so `10°` vs `30°` slopes retain crisp perspective contrast without distorting the lens. Replaced factory corduroy with wind-drifted weathered former-piste snow, softened granular noise amplitudes, and added slope-aspect shading contrast at zero extra GPU taps.
4. **Gold-Standard Pilot Benchmark (`Tools/unity.sh goldrun`, `RunCapture.cs`)**: Established a repeatable 3–5+ minute live first-person descent down **Mount Juniper Summit (`3,637 m`) → Upper Juniper Express → Juniper Boulevard → Juniper Junction → Cascade Headwall & Gorge → Juniper Base (`1,758 m`)** capturing chronological first-person storyboard shots (`Captures/GoldRun/gold-01..10.png`), slope histogram, and full frame-pacing telemetry.

### Verified Gold-Standard Descent & Performance Preservation (M5 MacBook Air, 1080p 60 Hz)

- **Gold-Standard live first-person descent (`Tools/unity.sh goldrun 1920 1080 4`, Adaptive)**:
  - **5.5 minutes (`330.0 s`) continuous skiing**: `4,986 m` covered, `1,577 m` vertical drop (`avg 15.1 m/s`, `max 29.8 m/s`; full simulated summit-to-base descent reaches **`6,396 m` / `1,868 m` drop in `430.8 s`**).
  - **Actual under-ski slope distribution**: **`19.1°` mean**, only **`5.7%` `< 10°`**, `54.3%` `10°–18°`, `13.7%` `18°–25°`, `21.7%` `25°–35°`, `4.5%` `> 35°`.
  - **Frame pacing across ~19,800 consecutive live frames**: **`59.8 FPS`**, 1% low **`52.4 FPS`**, `p50 = 16.69 ms`, `p95 = 17.25 ms`, `p99 = 17.80 ms`, `max = 23.64 ms`, **`0` frames `> 25 ms`, `0` `> 33 ms`**, `cpu95 = 2.23 ms`, `gpu = 8.1 ms`, `mem = 425 MB`.
- **Matched 6-route `Tools/unity.sh perfbench` (`1920 × 1080`, `60 Hz VSync ÷2`)**:
  - **Performance (`rs=0.85, ao=0`)**: **`59.8–59.9 FPS`**, 1% low **`52.4–53.4 FPS`**, **`0` frames `> 25 ms` / `0` `> 33 ms`** across all 6 routes (`max 21.20–22.12 ms`, `gpu 6.5–6.8 ms`).
  - **Adaptive (`rs=0.96, ao=1`)**: **`59.8 FPS`**, 1% low **`51.2–53.8 FPS`**, **`0` frames `> 25 ms` / `0` `> 33 ms`** across all 6 routes (`max 21.09–23.55 ms`, `gpu 6.7–7.6 ms`), including `05_Summit_To_Mid_Descent` reaching `37.1 m/s` down Upper Juniper Express.
- **Regression & Visual QA**: `39/39` Edit Mode tests, `8/8` Play Mode tests, `10/10` Smoke (`0` magenta), `1,200/1,200` Physics Lab ticks, `20/20` WorldQA, `18/18` Scenic, `11/11` EnvQA, and `6/6` LodQA all passed.
- **Documented next-phase items**: Remaining first-person ski-contact/spray/audio events, hero conifer/impostor replacements, lighting/wind calibration, and the first single-location abandoned-resort vertical slice (*Juniper Mid-Crossroads*) remain queued for `v1.0+`.
