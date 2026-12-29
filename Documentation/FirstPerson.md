# First-person skiing on Mount Juniper

Start at Juniper Ridge with the HUD hidden. Push off, settle into a tuck and make one short turn. The outside ski should set more firmly and the hands should separate as the torso counters. Look down during the transition, then release the look control before braking. Stop on the traverse and look back up the slope. Press **B** and climb toward the tracks.

![Dropping into Upper Juniper Express with open sightlines and both gloves and tips visible](FirstPersonCarve.png)

## The view

The default aims for a stabilized action camera. It keeps a high viewpoint for reading the route and borrows the foreground framing of a chest mount. A skier can lose sight of both tips over a lip or when looking across the hill. The gear stays in the same world space as the trees.

Use **Settings → Camera → First-Person Lens** or press **V** or gamepad **Select** while skiing in first person. Start with **Ultra Wide** for a broad view of the snow beside the skis. Choose **Fisheye** for the strongest bend near the frame edges. Both use the existing URP lens distortion effect on the forward view. They do not capture a 360° panorama.

![Same Juniper Boulevard turn in each of the four lens settings](FirstPersonLenses.jpg)

| Lens | Base vertical FOV | Curvature | Framing |
| --- | ---: | ---: | --- |
| Standard | 70° | 0% | More screen space for the fall line |
| Wide (default) | 80° | 0% | Straight edges with visible hands and tips |
| Ultra Wide | 98° | 60% | More peripheral snow and trees |
| Fisheye | 114° | 100% | Broadest preset with curved edges |

Adjust **Vertical Field of View** from 64° to 120° and **Lens Curvature** from 0% to 100% independently. An unmatched pair displays as **Custom**. The game saves the pair, including changes made with the shortcut. Cycling from Custom switches to Standard and replaces the custom values. Old saves retain their field of view. The angles describe the camera before speed FOV and lens processing. Curvature compresses the corners and crops some of the center edges. For the widest straight view, try 120° with curvature at zero. Chase uses the existing narrower FOV calculation with a 68° base cap and always clears curvature and tint.

| Setting | Initial value | What changes |
| --- | --- | --- |
| Dynamic Speed FOV | On | Up to 3.5° of additional vertical coverage at 30 m/s, about 2.9° at default movement. |
| Camera Movement | 70% | Acceleration, impact and flight pitch response, fore-aft inertia and speed effects. The eye still follows posture and the ground at zero. |
| Turn Banking | 45% | Independent roll. Set it to zero for a level horizon in turns. |
| Trick Camera | Stabilized | Looks along travel in flight. Follow spin uses skier yaw. Both keep flips upright. |
| Goggle Tint | Clear | Optional amber filter on the first-person scene. |
| Graphics → Motion Blur | Preset dependent | Off through High. Exposure falls to zero on camera cuts and manual looks. |
| Controls → Free-Look Sensitivity | 1× | Right drag or right stick. Vertical inversion is separate. |
| Controls → Controller Vibration | On | Brief touchdown and obstacle pulses on supported gamepads. |

For a quieter view, turn off speed FOV, banking and blur, set movement to zero and leave trick stabilization on. Press **C** to compare the same turn in chase view.

## Why this framing

- In the [helmet and chest comparison](https://www.youtube.com/watch?v=rkbNpA14fY4), the early helmet example around 0:44 shows a long skier shadow without gear occupying the foreground. Around 3:30 and 4:11 the chest view shows a staggered pair of tips and one prominent glove. The [GoPro powder still in Freeskier](https://www.freeskier.com/gopros-line-of-the-winter-contest-can-earn-you-30k) and [Avoriaz footage still](https://www.zapiks.fr/oscar-mandin-friends-one-wee-3.html) show how trees and near snow frame the hands. These were framing references only.
- [GoPro's mount guide](https://gopro.com/en/tt/news/capture-epic-skiing-snowboarding-videos), the [Mirror's Edge full-body presentation](https://www.gdcvault.com/play/1012171), [Steep](https://news.ubisoft.com/en-us/article/7jAdiKBdiUehSiZK3OWO2Z/steep-action-sports-go-open-world) and [Riders Republic's perspective controls](https://www.ubisoft.com/en-us/help/riders-republic/gameplay/article/changing-camera-type-in-riders-republic/000104890) informed the comparison. Backcountry keeps one rig, manual look and an immediate perspective switch. The scene renders once, with the same hands in both perspectives.
- [Giant slalom pressure measurements](https://journals.plos.org/plosone/article?id=10.1371/journal.pone.0176975) support distinguishing inside and outside foot loading through a turn. The actual magnitudes come from the existing ski motor. [Xbox accessibility guidance](https://learn.microsoft.com/en-us/gaming/accessibility/xbox-accessibility-guidelines/117) informed the separate comfort controls.
- Unity defines [FOV vertically](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Camera-fieldOfView.html). Increasing the lens angle alone makes distant features smaller. The camera measures two real grades over 5–19 m and 16–48 m, following 52% of the resulting pitch. On uniform 10° and 30° slopes, the difference in slope angle relative to gaze is 9.6° at equal speed. How steep that feels still needs playtesting.

### Checking the lens in a standalone build

URP 17.7 strips the distortion shader variant when all project profiles have zero intensity at build time. Keep `Editor/FirstPersonLensVariants.asset` in the project. The editor scans that profile when building, while the scene starts with a clear lens. The camera blends curvature and FOV at the same rate and fits the distorted diagonal to the source image to avoid clamped corners. Check the edges of a tree-lined run in the built player, since the Volume component can report the correct values even when the shader variant is missing. If an incremental build reuses player data from before the editor profile was added, run a clean build once. In the Unity build log, look for the Metal fragment variants of `Hidden/Universal Render Pipeline/UberPost`.

## What drives a frame

The earlier view filtered heading twice. The camera and legs interpolated together, but tracks assumed a fixed 38 cm stance, spray originated mostly behind the feet, and sound and spray inferred impact separately from compression. A 38° downward look often cut off the feet. Extending it exposed a missing jacket between the upper legs and sleeves.

1. The unchanged 120 Hz motor supplies movement, support, slip, acceleration and load split. SkiRun latches impact across fixed steps. [LateUpdate](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/MonoBehaviour.LateUpdate.html) interpolates once before solving equipment, camera, sound and contact effects.
2. Each ski samples the binding, fore and aft snow and cross-slope height. Pressure, skid, edge, stride and air phase drive separate transforms. The boot sits on a 33 mm deck and pivots about the toe in touring mode. The existing [two-bone IK approach](https://docs.unity3d.com/Packages/com.unity.animation.rigging@1.2/manual/constraints/TwoBoneIKConstraint.html) keeps feet and grips attached. The jacket and belt now share the visible body renderer. The head, collar and pack cast shadows in first person.
3. The original 184 cm, 136–104–126 mm ski retains its rocker and contour artwork. The Blender generator adds interpolated sections, 2 mm steel edges, open binding jaws, pads, brakes, heel release detail and scuffs. A shared vertex function bends the tips and tails in both material and shadow passes. Powder collects independently and sheds over time.
4. A single heading filter leaves raw look input responsive. Eye damping applies to the offset from the boots so translation cannot lag behind the skier. Gravity anchors the horizon during tricks. The near snow uses more of the existing albedo contrast. Vegetation and world geometry are unchanged.
5. The same per-ski contact points feed tracks, front grains, trailing snow and the stereo balance of the procedural ski mix. Surface sound follows the more loaded foot. Pole clicks use a plant and snow-clearance test. Wind responds to canopy and speed. The existing bounded particle pool also emits occasional breath at rest.

## Review the recordings

Run `Tools/unity.sh pov "$PWD/Captures/Q4/after"` after building. FFmpeg encodes 1,080 native player frames at 1280 × 720 and a stereo 48 kHz mix rendered with the game's own synthesizer, 1,600 samples per channel per frame. Allow about 1.5 GB for the local frames. Use a new destination per take. Capture time is synthetic, so measure pacing separately with perfbench and goldrun.

| Time | Input sequence | Inspect |
| --- | --- | --- |
| 0–6 s | Summit, manual glance and release | Skyline, shoulder clearance, rollover |
| 6–14 s | Ridge tuck, look down, carve, brake and hold | Binding fit, pressure change, snow and stillness |
| 14–22 s | Preload, jump, grab and switch landing | Horizon, equipment clearance and contact audio |
| 22–27 s | West Cirque | Powder cover and front spray |
| 27–31 s | Bumps Alley | Knee travel versus head travel |
| 31–36 s | Juniper Junction, then uphill touring | Idle, separate strides, poles and toe hinge |

The recording path starts each shot directly in FreeExplore. Mouse deltas use the virtual Input System device. Fixed-step input drives the skier. The six-route benchmark adds Spruce Glades, Glacier Cirque, sustained higher speed and chase view. Scenic adds the keyboard path, bootpack and third-person orbit.

## Limits

Pressure still comes from one simulated support model. Per-ski contact, flex, powder depth and the pole plant are visual approximations. A sharp terrain break can intersect a shovel or basket. The near eye can still see part of a shoulder during switch travel. Goggle tint is optional. Droplets and screen reflections were omitted to keep the landing visible. No new runtime dependency, third-party footage, resort construction or change to terrain or collision rules is included.

Human testing should cover long sessions, narrow FOV, looking back uphill, manual spins, flips, physical haptics, trackpad sensitivity and whether speed and steepness are readable with the HUD off. Automated replays cannot establish comfort.
