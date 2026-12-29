# Skiing and immersion

## What to try

Start on Glacier Horn and listen before moving. Descend toward the exposed rock, then restart in Spruce Glades and compare the wind. A brush with a low branch can shake snow loose. The solid collision remains at the trunk. In West Cirque, use C to watch loose snow fan sideways, then switch back and look down to see the tips part the powder. Tour uphill from Mid-Mountain Lodge with B and switch to boots with E at walking speed.

The default view keeps the lens clear. To reduce motion, set Camera Movement and Banking to zero, disable Dynamic Speed FOV and Motion Blur, and turn down Snow Particle Density. The camera still follows the physical head and slope. Selecting a graphics preset restores its particle and blur defaults. The equipment slider controls clothing, pole clicks and breathing. Footfalls and impacts belong to snow contact. Set Controller Vibration to zero to disable both motors.

## Replay and comparison

After building the Mac player, run `Tools/unity.sh immersion`. The player feeds virtual inputs into the real scene. Each shot has three seconds of lead-in, followed by three recorded seconds at 30 Hz. The last shot uses the Physics Lab ice start. FFmpeg encodes a 1280 × 720 MP4 beside its unique `Captures/Immersion.*` directory. Allow about 1.2 GB for frames and audio. The mix is rendered in 1,600-sample stereo blocks per frame at 48 kHz from the same procedural mixer. This eliminates disk-write stalls from the audio timeline. The recording cannot measure live audio latency or frame pacing.

| Time | Route | Check |
| --- | --- | --- |
| 00–03 | Glacier Horn | Idle breathing, exposure and clear horizon |
| 03–06 | Juniper Ridge | Carve, pop, silent edges in flight, touchdown |
| 06–09 | Juniper Ridge | Look down, brake to rest and recover |
| 09–12 | West Cirque | Chase view, opposing turns and powder wake |
| 12–15 | Spruce Glades | Trunk contact, canopy and recovery |
| 15–18 | Bumps Alley | Knee absorption and gaps between contacts |
| 18–21 | Glacier Horn | Steep rock and ice response |
| 21–24 | Juniper Base Village | Low-speed push and distant machinery |
| 24–27 | Mid-Mountain Lodge | Touring stride, toe pivot and pole timing |
| 27–30 | Mid-Mountain Lodge | Carried skis, boot impressions and steps |
| 30–33 | Practice | Ice, thin spray and edge chatter |

## Design and references

The baseline paired fixed offsets with a variable stance, uploaded the whole track mesh at every sample, and detected landing by comparing successive rendered compression values. The strongest visible mismatch was a dense cloud hiding the skier and track in West Cirque. The sharpest audio mismatch was a broadband hiss that changed level but offered little sense of location.

- In [Dan Noakes’ first-person powder footage](https://www.youtube.com/watch?v=z7FY6X9_DFE&t=1083s), tips appear intermittently, with a low rush and short breath sounds beneath the turns. The game keeps free-look immediate and limits extra banking. Air pressure, edge noise and snow displacement now change independently.
- The plume in [Courmayeur’s freeride photography](https://www.courmayeur-montblanc.com/en/winter-activities/freeride/) spreads away from the skier while the leading body remains readable. The second pass reduced opaque buildup, separated ballistic spray from the slower wake and brought some powder forward near the shovels.
- [Steep](https://www.ubisoft.com/en-us/games/steep) provided an open-mountain perspective reference. [Guerrilla’s vegetation talk](https://media.gdcvault.com/gdc2018/presentations/gilbert_sanders_between_tech_and.pdf#page=10) informed the choice of shared wind for foliage. Here a single local vector and the existing vertex flexibility masks are sufficient.
- The audio is synthesized in the game. No samples, music or third-party game assets were imported.

## Architecture and limits

`SkiMotor.Step` remains authoritative. `SnowFeedback.Observe` retains takeoff, touchdown and the strongest obstacle contact across fixed steps until `LateUpdate`. A single presentation sample combines the same `TerrainZoneData.ContactSurface` used by physics with pressure, slip, load, snow variation, canopy, nearby trunks and distance to village centers. The groomed profile covers packed and mogul snow, with extra chatter on rough terrain. Tune visual depth in meters, spray yield, roughness, audio brightness and prevailing wind in `BackcountryVisuals.asset`. Handling stays in `SkiTuning.asset`.

- Both views use the same IK pose. The waist rolls about a 52 mm half-width, and climbing heels rotate around the toe pins. A short response to acceleration and landing is bounded relative to the head. Ski flex is approximated by pitch, pressure and independent placement. A rigid ski can still cross a sharp break in slope.
- The session mesh holds 8,192 quads, about 4,096 paired segments. It uploads only changed ranges, splits long steps at 34 cm, and samples each edge 9 mm above the terrain. Air, teleports and mode changes break continuity. A mark stores its profile and opacity in vertex color, so future snowfall or grooming can edit a range without touching the terrain. There is no saved or world-scale deformation. Ribbons can intersect at tight pivots or clip on triangle seams.
- Up to 420 local spray particles and 180 drifting crystals use shared lighting. Density and adaptive budgets limit emission. Contact snow and clothing buildup use shader masks. Wind responds to altitude, bowls, canopy and developed areas. A nearby trunk query reuses the collision grid for branch shedding. This approximates bough locations. Foliage and shadows respond to the same gusts. The wind field and snow masks assume one skier.
- Listener-relative stereo panning, filtered noise, short rock reflections and distance-weighted village sound approximate the surroundings. There is no geometric acoustic solver. Motor pulses use the Input System and stop on pause, loss of focus, restart and disable. Automated replays suppress hardware output.
