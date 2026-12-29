# Juniper–Cascade Alpine Range

## Current playable layout (`v0.9` Terrain Realism & Abandoned-Resort Foundation)

The [generated map](WorldMasterPlanMap.png) shows **60 historic runs covering 134.7 km** and **21 drop points** inside the **8.2 × 8.2 km** (`67.1 km²`) massif, with **1,959 m of playable vertical relief** (*Glacier Horn* `3,720 m` down to *Juniper Base* `1,758 m`).

- **Steepness & variety (`v0.9`):** Flat green connectors were reduced from `14` to **6 (`10%`)** — the remaining **54 runs (`90%`)** span sweeping banked Blue cruisers (`29`), steep Black Diamond headwalls/glades/moguls (`16`), Double-Black couloirs (`8`), and a sculpted Freestyle park line (`1`). Across all 60 centerlines (`6,707` 20 m segments), terrain `< 10°` dropped from **`40.38%` → `9.05%`**, median trail pitch rose **`11.76°` → `15.08°`**, slopes `> 25°` rose **`12.76%` → `17.82%`**, and whole-mountain fall-line median pitch rose **`21.1°` → `26.2°`**.
- **Four distinct glacial bowl archetypes:** Rebuilt all 10 alpine bowls across `cirque_chute`, `open_basin`, `ribbed_freeride`, and `subalpine_cauldron` formations, layered with natural `2 m` wind-drifted off-piste snow swells (`WorldData.EvaluateMicroFeatures`) and banked hillside crossfall instead of flat benches.
- **Gold-Standard Pilot Region:** Continuous **Mount Juniper Summit (`3,637 m`) → Upper Juniper Express → Juniper Ridge / West Cirque / Spruce Glades / Bumps Alley → Juniper Junction (`2,652 m`) → Cascade Headwall & Gorge / Cascade Park → Juniper Base (`1,758 m`)** descent (`6.4 km`, `1,868 m` vertical, verified via `Tools/unity.sh goldrun`).
- **Abandoned-resort geographical foundation:** See [AbandonedResortMasterPlan.md](AbandonedResortMasterPlan.md) for the historical resort layout, ~80%/20% resort-to-wilderness zoning, weathering zones, *Observatory* site (*Sunridge Overlook*, `2,928 m`), *Restored Personal Cabin* site (*Pine Hollow*), and the 8 cleared lift corridors. Weathered wind-drifted pistes (`SnowTerrain.shader`) and sparse young outer-trail sapling reclamation (`InstancedForest.cs`) are live; abandoned buildings and interiors remain deferred to future infrastructure phases (bases and junctions remain open graded snow clearings).

The western back valley wraps behind Glacier Horn into Hidden Fork (`2,368 m`). The eastern one starts north of Silverhorn and follows East Fork (`2,406 m`). The Sunridge and Cedar divides stay high down into the lower mountain so lower runs plunge dramatically off wooded valley walls into spacious base run-outs.

Eight lift lines carry moving chairs for scenery. Buildings and their collision volumes are absent from play, with source meshes retained. The [generated plan](../Assets/Backcountry/Art/Terrain/WorldMasterPlan.json) keeps the original `villages` field for these clearings.

## Original v0.7 design brief

The following sections document the earlier layout and building plans.

## 1. Geographical & Resort Reference Synthesis

This master plan synthesizes real alpine geomorphology and world-class destination mountain planning from eight benchmark alpine regions:

| Reference Destination | Geographical & Design Lessons Applied |
| --- | --- |
| **Whistler Blackcomb (BC)** | Twin-massif resort organization across a major glacial gorge (`Mount Juniper` + `Silverhorn Peak` separated by `Timber Creek Gorge`), connected at high elevation, mid-mountain, and valley floor; `1,600+ m` summit-to-valley relief; iconic high-alpine bowls above treeline funneling into sprawling forested cruisers and vibrant base villages. |
| **Big Sky Resort (MT)** | Dominant central alpine horn (`Glacier Horn` & `Mount Juniper`) radiating ridges, chutes, and massive open bowls in multiple directions; distinct regional pods linked by sweeping ridge traverses and cattracks. |
| **Jackson Hole (WY)** | Sustained fall-line verticality off steep upper-mountain headwalls, dramatic rock-ribbed cirques, and natural valley funnels that reward technical skiing while feeding clean valley run-outs. |
| **Alta & Snowbird (UT)** | Steep glacial cirque amphitheaters (`West Cirque Bowl`, `Glacier Cirque`, `Thunderhead Bowl`) nested beneath jagged granite arêtes, transitioning seamlessly into undulating tree glades and rhythmic mogul fields. |
| **Revelstoke (BC)** | Massive uninterrupted `1,600–1,700 m` vertical descents (`5.5–7.5 km` continuous runs) transitioning across five elevation bands: exposed alpine rock/windpack → open glacial bowl → subalpine glades → dense old-growth conifer forest → broad valley river flats. |
| **Verbier & Four Valleys (CH)** | Multi-valley interconnected alpine network allowing skiers to tour or ski across ridgelines into adjacent valleys (`Pine Hollow`, `Juniper Valley`, `Silverhorn Valley`) with distinct village personalities and remote mountain huts. |
| **Chamonix & Zermatt (FR/CH)** | Dramatic glacial valley framing, towering outer alpine massifs beyond the skiable domain (`38 km` USGS Grand Teton 16-bit DEM panorama), car-free snow-covered alpine village plazas, timber-and-stone chalet architecture, and long backcountry valley expeditions. |

---

## 2. World Scale, Coordinate System & Elevation Architecture

- **Playable Mountain Footprint**: **8,192 m × 8,192 m** (`67.1 km²`), spanning `X ∈ [-4096, +4096]`, `Z ∈ [-1800, +6392]`.
- **Outer Scenic Backdrop**: **38,000 m × 38,000 m** (`1,444 km²`) welded USGS 3DEP / Mapzen Terrarium 16-bit Grand Teton DEM panorama (`AlpineRange`), wrapping seamlessly outside the playable border with zero cracks or cliff edges.
- **Vertical Relief**: **~1,700 m playable vertical relief** (`3,660 m` ASL at Glacier Horn Summit down to `1,960 m` ASL in Pine Hollow & Juniper River Valley).
- **Elevation Datum**: `ElevationASL(y) = 3,120 m + y`, placing the classic **Juniper Ridge** upper shoulder at `(0, 0, 0) = 3,120 m` ASL.
- **v0.2–v0.6 Regression Preservation**: The classic upper-to-mid Juniper Ridge corridor (`x ∈ [-240..240], z ∈ [-140..1360]`) — including `Juniper Boulevard`, `West Cirque Bowl`, `Timberline Cut`, `Spruce Glades`, `Bumps Alley`, the seeded regression trunk at `(-103.6993, -30.5595)`, and the EnvQA meadow near `(0, 1315..1345)` — is embedded organically as the upper-central heart of Mount Juniper, now continuing unbroken another `3.8+ km` down to `Juniper Base Village` (`1,980 m`) instead of terminating abruptly at `z = 1280`.

### Elevation Vegetation & Climate Zones

| Elevation Band (ASL) | Engine `y` Range | Geomorphology & Surface Character | Vegetation |
| --- | --- | --- | --- |
| **High Alpine Summit Zone** (`3,280 – 3,660 m`) | `+160 .. +540 m` | Jagged granite arêtes, wind-scoured snow ridges, steep cirque headwalls, glacier couloirs | Zero trees; exposed granite outcrops & wind-sculpted sastrugi |
| **Subalpine Bowl & Treeline** (`2,920 – 3,280 m`) | `-200 .. +160 m` | Broad powder bowls, glacial amphitheaters, corniced shoulders, scattered crags | Sparse windblown alpine pines (`PineWindblown`), krummholz saplings, exposed boulders |
| **Mid-Mountain Forest & Glades** (`2,380 – 2,920 m`) | `-740 .. -200 m` | Intersecting groomed runs, natural spruce glades, mogul faces, terrain parks, mid-mountain ledges | Lush multi-age spruce/fir forests (`SpruceTall`, `SpruceBroad`, `FirSapling`), deadfall logs, winter shrubs |
| **Lower Mountain & Base Valleys** (`1,960 – 2,380 m`) | `-1160 .. -740 m` | Wide rolling cruisers, timber creek gorges, broad gentle valley run-outs, base villages, access roads | Dense valley evergreen forest bordering broad snow-cleared meadows and village plazas |

---

## 3. Macro Geography: 6 Interconnected Peaks & 3 Dendritic Valleys

The massif is structured as **one cohesive tectonic mountain range** radiating southward into **three continuous downhill glacial valleys** separated by sweeping arête ridges — guaranteeing that every slope drains downhill toward a real destination with zero dead-end pits:

### Major Summits & Ridge Regions
1. **Mount Juniper — Main Resort Summit** (`X = 0, Z = -760`, `3,540 m` ASL)
   - Central panoramic anchor; commands 360° views across all peaks, bowls, and the southern river valley.
   - Feeds `Upper Juniper Express`, `Juniper Boulevard`, `Sentinel Face`, `Sentinel North Bowl`, and `Skyline Traverse`.
2. **Glacier Horn — High Alpine Peak** (`X = -1550, Z = -920`, `3,660 m` ASL)
   - Highest, sharpest alpine horn in the range. Above-treeline granite spires, couloirs, and three huge glacial bowls (`Glacier Cirque`, `Thunderhead Bowl`, `Avalanche Basin`).
   - Linked to Mount Juniper via `Skyline Ridge` (`3,310 m` saddle) and to Northwind Spire via `West Pass Saddle` (`3,120 m`).
3. **Silverhorn Peak — Secondary Resort Peak** (`X = +2450, Z = -280`, `3,420 m` ASL)
   - Eastern twin resort destination across `Timber Creek Gorge` (Whistler/Blackcomb relationship).
   - Home to `Silverhorn Main Bowl`, `Sun Bowl`, wide high-speed carving groomers, `Silverhorn Progression Park`, `Silverhorn Mid-Lodge`, and `Silverhorn Base Village`.
4. **Cedar Crest — Forest Mountain** (`X = +1480, Z = +1350`, `2,960 m` ASL)
   - Broad, undulating forested shoulder bridging Mount Juniper and Silverhorn Peak.
   - Packed with naturally spaced glades (`Old-Growth Glades`, `Powder Pines`, `Cedar Shadows`), winding intermediate/advanced forest trails, and sheltered clearings.
5. **Northwind Spire — Remote Backcountry Peak** (`X = -2680, Z = +580`, `3,460 m` ASL)
   - Wild, undeveloped western backcountry massif with zero groomed pistes or lift towers.
   - Drops into `Ghost Basin`, `Northwind Couloirs`, `Hidden Tarns Valley`, a wind-sheltered **Northwind Alpine Hut**, and down to `Pine Hollow Backcountry Valley`.
6. **Sunridge Spine — Scenic Interconnected Ridgeline** (`X = -980, Z = +1950` → `X = -820, Z = +3450`, `2,860 → 2,420 m` ASL)
   - Dramatic panoramic lateral ridgeline dividing Central Juniper Valley from Western Pine Hollow.
   - Offers scenic ridge traverses with drop-in choices east into `Cascade Main Terrain Park` / `Juniper Valley` or west into `Sunridge Powder Bowl` / `Hidden Pines`.

### Continuous Drainage Valleys & Run-Out Destinations
- **Central Juniper Valley**: Descends smoothly from `Mount Juniper` → `Juniper Mid-Mountain Village` (`Z = 1385`, `2,640 m`) → `Cascade Gorge & Terrain Park` (`Z = 2850`, `2,310 m`) → **`Juniper Base Village`** (`X = +120, Z = 5150`, `1,980 m`, flattening into a `600 m`-wide gentle alpine valley floor).
- **Eastern Silverhorn Valley**: Descends from `Silverhorn Peak` → `Silverhorn Mid-Lodge` (`+2120, +1920`, `2,560 m`) → **`Silverhorn Base Village`** (`+2250, +4380`, `2,080 m`) → curves gently southwest along **`Creek Valley Connector`** into `Juniper Base Village`.
- **Western Pine Hollow Valley**: Descends from `Glacier Horn` & `Northwind Spire` → `Hidden Pines Valley` (`-2050, +2250`, `2,460 m`) → **`Pine Hollow Backcountry Meadow & Cabin`** (`-2150, +4520`, `1,960 m`) → curves southeast along **`Hollow Creek Return`** into the main lower valley.

---

## 4. Ten Sculpted Alpine Bowls

1. **West Cirque Bowl** (`-150, +410`, `3,060 → 2,740 m`) — Classic wide powder bowl beside Juniper Boulevard, expanded west to meet Sunridge rim.
2. **Glacier Cirque Bowl** (`-1420, -140`, `3,520 → 3,010 m`) — Steep, dramatic glacial amphitheater directly beneath Glacier Horn's south headwall.
3. **Thunderhead Bowl** (`-820, -280`, `3,420 → 2,980 m`) — Broad high-elevation wind-swept powder basin bridging Glacier Horn and Mount Juniper.
4. **Avalanche Basin** (`-1920, +420`, `3,320 → 2,780 m`) — Rocky, dramatic expert freeride bowl dropping into Hidden Valley.
5. **Sentinel North Bowl** (`+420, -340`, `3,440 → 2,990 m`) — Wide sunlit open snowfield sweeping off Mount Juniper's northeast shoulder into Timber Creek.
6. **Silverhorn Main Bowl** (`+2380, +380`, `3,340 → 2,860 m`) — Expansive high-alpine resort bowl feeding Silverhorn's cruiser network.
7. **Sun Bowl** (`+2980, +1150`, `3,120 → 2,660 m`) — Sheltered, wide-open sunlit powder & carving bowl on Silverhorn's eastern flank.
8. **Timberline Amphitheater** (`+1020, +720`, `2,960 → 2,620 m`) — Mid-altitude natural basin scattered with granite erratics, transitioning into Cedar Crest glades.
9. **Ghost Basin** (`-2850, +1350`, `3,280 → 2,680 m`) — Remote backcountry cauldron beneath Northwind Spire with untouched deep powder.
10. **Sunridge Powder Bowl** (`-1340, +2780`, `2,780 → 2,340 m`) — Sheltered mid-mountain bowl funneling seamlessly into dense spruce forests and Pine Hollow.

---

## 5. Comprehensive Groomed Trail Network (48 Named Runs)

Every developed run is defined as an elevation-checked smooth cubic spline in `WorldMasterPlan.json`, graded into side-hills with realistic widths (`12–36 m`) and verified slopes, intersecting cleanly at mountain lodges, lift stations, and valley villages:

- **12 Green (Beginner / Easy Cruisers & Valley Returns)**: `Easy Street`, `Juniper Parkway`, `Village Green`, `Meadow Loop`, `Base Boulevard`, `Silver Valley Way`, `Creek Valley Connector`, `Hollow Creek Return`, `Sunridge Traverse`, `Mid-Mountain Bypass`, `Pine Meadow Cruise`, `Lower River Run`.
- **18 Blue (Intermediate Cruisers, Forest Trails & Flagship Connectors)**: `Juniper Boulevard` *(preserved classic)*, `Timberline Cut` *(preserved classic)*, `Upper Juniper Express`, `Cascade Highway`, `Eagle Ridge Run`, `Spruce Winding`, `Cedar Promenade`, `Silverline Express`, `Gold Rush`, `Sun Bowl Cruiser`, `Ridgeway Traverse`, `Mid-Mountain Flyer`, `Glacier Traverse`, `West Shoulder`, `Alpine Promenade`, `Lodge Run`, `Timber Creek Trail`, `Valley Vista`.
- **12 Black Diamond (Advanced Bowls, Steeps, Moguls & Technical Forest Cuts)**: `Bumps Alley` *(preserved classic)*, `Sentinel Face`, `Thunderhead Direct`, `Cascade Bumps`, `Cedar Chutes`, `Silverhorn Pitch`, `Granite Wall`, `Eagle Plunge`, `Sunridge Drop`, `Dark Timber Cut`, `East Ridge Bumps`, `Glacier Drop`.
- **6 Double-Black Diamond (Expert Couloirs & Chutes)**: `Glacier Horn Couloir`, `Headwall Chute`, `Devil's Notch`, `Silverhorn Cornice`, `Avalanche Chute`, `Sentinel Spire Line`.

### Four Flagship 5.5 – 7.5 km Continuous Descents
1. **The Grand Cascade** (`~7.1 km`, `1,650 m` vertical): Glacier Horn Summit → Glacier Traverse → Thunderhead Bowl → Juniper Boulevard → Mid-Mountain Village → Cascade Highway → Juniper Parkway → Juniper Base Village.
2. **Mount Juniper Peak-to-Village** (`~6.2 km`, `1,560 m` vertical): Mount Juniper Summit → Upper Juniper Express → Juniper Boulevard → Timberline Cut → Timber Creek Trail → Juniper Base Village.
3. **Silverhorn Grand Descent** (`~5.9 km`, `1,340 m` vertical): Silverhorn Peak → Silverhorn Main Bowl → Silverline Express → Silverhorn Mid-Lodge → Gold Rush → Silverhorn Base Village → Creek Valley Connector.
4. **Northwind Backcountry Expedition** (`~6.7 km`, `1,500 m` vertical): Northwind Spire → Ghost Basin → Hidden Pines Glades → Backcountry Hut → Pine Hollow Meadow → Hollow Creek Return.

---

## 6. Freestyle Terrain Parks & Natural Terrain Variety

- **Cascade Main Terrain Park** (`X = +360..+520, Z = +2480..+3240`): Integrated beside Cascade Highway below Mid-Mountain Village. Includes a 3-jump progression tabletop line (`small / medium / large` sculpted takeoff ramps + decks + sloped landings verified for `SkiMotor.ClearsCrest()`), a 6-feature roller & banked-berm flow line, and a wide snow quarterpipe/halfpipe gully.
- **Silverhorn Progression Park** (`X = +1940..+2080, Z = +2650..+3180`): Intermediate snow rollers, mini tabletop kickers, and sweeping banked turns flowing directly into Silverhorn Base.
- **Natural Terrain Variety**: Four distinct mogul fields (`Bumps Alley`, `Cascade Bumps`, `East Ridge Bumps`, `Sunridge Bumps`), rolling mid-mountain swells, natural wind lips, snow banks, tight forested gullies, exposed rocky chutes, and gentle lower-mountain meadows.

---

## 7. Twelve Distinctive Backcountry Exploration Regions

1. `Northwind Backcountry` — High remote western massif around Northwind Spire.
2. `Ghost Basin` — Deep powder amphitheater west of Northwind ridge.
3. `Hidden Tarns Valley` — Quiet glacial shelf with granite boulders and windswept pines.
4. `Avalanche Basin` — Steep rock-framed freeride bowl off Glacier Horn's southwest flank.
5. `Glacier West Flank` — Broad untouched high-alpine face for long powder turns.
6. `Skyline Arête` — Exposed ridge touring line linking Glacier Horn and Mount Juniper.
7. `Timber Creek Gorge` — Scenic forested canyon dividing Mount Juniper and Silverhorn Peak.
8. `Old-Growth Cedar Glades` — Vast spaced conifer glades across Cedar Crest.
9. `Far East Backcountry` — Untouched powder pitches beyond Silverhorn's Sun Bowl.
10. `Sunridge Backside` — Steep rolling west-facing glades dropping off Sunridge Spine.
11. `Pine Hollow` — Remote lower-elevation wooded valley with backcountry hut and meadow.
12. `Lower River Flats` — Broad snowy valley meadows connecting all three drainage basins.

---

## 8. Resort Villages, Mountain Infrastructure & Consistent Architectural Style

All structures follow a unified **Pacific-Northwest / Alpine Timber-and-Stone Architectural Style**:
- Heavy dark weathered timber post-and-beam framing & board-and-batten wood siding.
- Grounded alpine slate-granite stone foundation plinths and stone chimneys blending into snowbanks.
- Steep pitched standing-seam dark charcoal metal roofs crowned with thick sculptural winter snow drifts and timber roof overhangs.
- Warm glowing amber mullioned windows creating inviting visual beacons from kilometers up the mountain!

### Infrastructure Locations & Future Chairlift Corridors
- **Juniper Base Village** (`X = +120, Z = 5150`, `1,980 m`): Main Base Lodge, 14 village chalets arranged around a snow-cleared pedestrian plaza, two main base Lift Terminals, Trail Map Kiosks, Ski Patrol & Maintenance Barn, snow-cleared mountain access road & parking apron, and wide flat run-out meadow.
- **Silverhorn Base Village** (`X = +2250, Z = 4380`, `2,080 m`): Silverhorn Base Lodge, 9 chalets, Silverhorn Express Lift Terminal, Kiosk, Maintenance shed, access road, and spacious run-out.
- **Juniper Mid-Mountain Crossroads** (`X = +95, Z = 1390`, `2,640 m`): Mid-Mountain Alpine Lodge, mid-station Lift Terminal, Ski Patrol cabin, Trail Kiosk — turning the former abrupt end of `Juniper Boulevard` into an iconic mountain crossroads!
- **Silverhorn Mid-Lodge** (`X = +2140, Z = 1940`, `2,560 m`): Scenic timber lodge & lift terminal perched below Silverhorn Bowl.
- **3 Remote Backcountry Cabins**: `Northwind Hut` (`-2320, +1680`), `Pine Hollow Cabin` (`-2150, +4520`), and `Timber Gorge Shelter` (`+1180, +2850`), plus Summit Patrol huts on Mount Juniper and Glacier Horn.
- **6 Future Chairlift Corridors** (marked with visual steel-and-timber `LiftTerminal` stations & aligned `LiftTower` pylons across the mountain):
  1. `Juniper Base Gondola` (Juniper Base → Juniper Mid-Mountain)
  2. `Juniper Summit Express` (Juniper Mid-Mountain → Mount Juniper Summit)
  3. `Glacier Peak Tram` (Juniper Mid-Mountain → Glacier Horn Summit)
  4. `Silverhorn Base Express` (Silverhorn Base → Silverhorn Mid-Lodge)
  5. `Silverhorn Summit Quad` (Silverhorn Mid-Lodge → Silverhorn Peak)
  6. `Peak-to-Peak Ridge Connector` (Juniper Mid-Mountain ↔ Silverhorn Mid-Lodge across Timber Creek Gorge)

---

## 9. Streaming & Rendering Architecture (Apple Silicon 60+ FPS Target)

1. **Offline/Deterministic Master World Builder (`Tools/build_alpine_world.py`)**: Generates a `2049 × 2049` (`4 m` spacing) 16-bit heightfield (`WorldHeightmap.bytes`, `8.4 MB`), a `1025 × 1025` packed RGBA terrain mask (`WorldMaskmap.bytes`, `4.2 MB`: groomed, forest density, rock, village/park flags), a `1025 × 1025` trail-flow UV & region/trail ID map (`WorldTrailmap.bytes`, `3.1 MB`), a `1024 × 1024` rendered topographic ski trail map (`WorldTopoMap.png`), a labeled development master map (`Documentation/WorldMasterPlanMap.png`), and `WorldMasterPlan.json` metadata.
2. **Quadtree / Multi-LOD Streaming Terrain (`WorldTerrainStreamer`)**:
   - Keeps a lightweight `64`-chunk `1024 m` coarse shell (`16 m` vertices) resident across the entire `8.2 × 8.2 km` mountain range for continuous 360° panoramas.
   - Dynamically streams higher-resolution chunks with edge skirts around the camera: **LOD0 (`2 m` exact physics match)** out to `420 m`, **LOD1 (`4 m`)** out to `1,150 m`, **LOD2 (`8 m`)** out to `2,600 m` — holding total terrain draw calls around `55–85` and triangle counts around `450K–750K` with millimeter-accurate ski contact everywhere!
3. **Deterministic Cell-Streaming Forest, Props & Collisions (`InstancedForest` + `SpatialObstacleIndex`)**:
   - Streams `128 m × 128 m` deterministic world cells within `~920 m` of the camera (conifers, boulders, crags, outcrops, shrubs, logs, piste markers) + global landmarks (buildings, lodges, lift terminals, lift towers, cabins) visible across the valley, while registering spatial-hash obstacle colliders only in the active neighborhood around the player (`~320 m`).
   - Renders distant forest canopies (`> 920 m`) seamlessly via terrain forest-biome shading in `SnowTerrain.shader` + sparse silhouette `LOD2` ridge trees out to `1,600 m`.
