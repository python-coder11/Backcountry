# Backcountry — Abandoned Resort Historical & Geographical Master Plan

**Status:** Geographical foundation implemented (`v0.9-terrain-realism`) • Infrastructure & interiors deferred to future milestones • December 29, 2026

This document translates [Backcountry_Abandoned_Resort_Vision.md](../ROADMAP.md) into a concrete, coordinate-verified geographical master plan for the **8.2 × 8.2 km Juniper–Cascade Alpine Range**.

> **Scope boundary (`v0.9`):** No abandoned buildings, ruins, frozen lift stations, or enterable interiors are constructed in this phase. All base clearings, mid-mountain crossroads, summit pads, observatory overlooks, lift corridors, weathered pistes, and reclaimed trail-edge sapling margins are graded and verified in the live terrain so future architecture drops naturally into believable alpine geography without artificial flat platforms or abrupt run endings.

---

## 1. Historical Identity & Quiet Closure Premise

*Working fictional history (open for refinement before architecture production):*

- **Former Name:** **Juniper–Cascade Alpine Resort** (locally known simply as *Juniper–Cascade* or *The Twin Peaks*).
- **Era of Operation:** Expanded in the late 1970s through the 1990s from a classic timber-lodge hill on **Mount Juniper** into an ambitious twin-massif destination spanning **Glacier Horn** (`3,720 m`), **Silverhorn Peak** (`3,600 m`), and two remote back-valley pods (**Hidden Fork** and **East Fork**), linked across **Timber Creek Gorge** by a dramatic Peak-to-Peak cableway.
- **Why It Closed:** No catastrophe and no horror tropes. Remote alpine access roads, extreme snow loads across the high cirques, aging lift infrastructure, and rising avalanche-control costs made the sprawling multi-valley footprint unsustainable. After one quiet final spring season roughly 12–16 winters ago, the resort shuttered cleanly: base lodges were boarded, summit stations shut down, and the mountain was left to winter storms and returning evergreens.
- **Present-Day Mood:** Peaceful solitude, immense scale, untouched snow, and quiet curiosity. Nature is gradually softening the old resort's edges — wind-drifted snow covers former groomer tracks, young fir saplings creep onto outer trail shoulders, and broad alpine bowls sit completely untracked.

---

## 2. World Zoning: ~80% Former Resort / ~20% Untouched Wilderness

The **67.1 km²** playable massif naturally separates into a sprawling former destination resort wrapped inside wild, roadless alpine country:

| Domain | Approx. Share | Regions Included | Present-Day Character |
| --- | :---: | --- | --- |
| **Former Resort Core & Twin Peaks** | ~55% | Mount Juniper, Juniper Ridge, Juniper Valley, Cascade Gorge, Cascade Terrain Park, Cedar Crest, Silverhorn Peak, Sun Bowl, Silverhorn Park | 60 historic runs (`134.7 km`) with weathered wind-drifted snow, subtle reclaimed outer-edge saplings, 6 main lift corridors, 4 central hubs |
| **Former Outer Resort Pods** | ~25% | Glacier Cirque, Thunderhead Bowl, Northwind Quad / Hidden Fork, Divide Express / East Fork, Sunridge Overlook (Observatory Ridge) | High-altitude tram/chair corridors and remote valley exits where nature has reclaimed the margins fastest |
| **Untouched Alpine Wilderness** | ~20% | Glacier West Flank, Skyline Arête, Avalanche Basin, Ghost Basin, Hidden Tarns Valley, Far East Backcountry, Sunridge Backside, Pine Hollow, Lower River Flats | Zero lifts, zero historic grooming; natural rock ribs, 2 m wind-drifted off-piste snow swells, deep old-growth forest, and the quiet valley site for the player's **Restored Personal Cabin** |

---

## 3. Coherent Weathering & Reclamation Gradient

Rather than making every site look uniformly ruined, decay and reclamation vary logically with **elevation, wind exposure, and forest proximity**:

1. **High-Alpine Exposed (`3,150 – 3,720 m`):** Mount Juniper Summit, Glacier Horn, Silverhorn Peak, Skyline Arête.
   - *Environment:* Zero trees; wind-scoured snowfields, exposed granite ridges, and drifting cornices.
   - *Future architectural treatment:* Heavy rime ice on steelwork, snowdrifts banking halfway up south-facing walls, sun-bleached paint, wind humming through frozen cables.
2. **Subalpine Bowls & Crossroads (`2,450 – 3,150 m`):** Juniper Junction, Silverhorn Junction, Sunridge Overlook, West Cirque, Timberline Amphitheater.
   - *Environment:* Windblown pines at treeline, deep snow pillows, broad glacial basins.
   - *Future architectural treatment:* Partially buried timber decks, snow-loaded standing-seam roofs, tilted weathered trail signs, clear sightlines down into the valleys.
3. **Reclaimed Forest Corridors (`1,950 – 2,450 m`):** Cascade Gorge, Cedar Crest Glades, Hidden Fork, East Fork, Timber Creek Gorge.
   - *Environment (live in `v0.9`):* Wind-softened former pistes (`SnowTerrain.shader` weathered snow patches replacing uniform factory corduroy) and sparse young `FirSapling` encroachment creeping onto weathered outer trail margins (`InstancedForest.cs`, strictly keeping centerlines and classic Juniper Boulevard open).
   - *Future architectural treatment:* Heavier snow intrusion around sheltered doors, fallen timber leaning against trailhead kiosks, encroaching winter brush.
4. **Valley Floors & Sheltered Destinations (`1,750 – 2,000 m`):** The Forgotten Village (*Juniper Base*), Silverhorn Outpost (*Silverhorn Base*), Pine Hollow (*Restored Cabin*).
   - *Environment:* Broad, natural snow-covered valley run-outs flattening gently (`~1.4°`) into spacious clearings ringed by tall valley spruces.
   - *Future architectural treatment:* Deep undisturbed winter blankets over former pedestrian plazas and access roads — contrasted against the single warm, cleared porch and lantern light of the **Restored Personal Cabin** in Pine Hollow.

---

## 4. Site-by-Site Historical Infrastructure Plan (Verified Terrain Coordinates)

All coordinates below use Unity world space (`+Y` up, `+Z` south/downhill along Juniper Boulevard, `Elevation ASL = 3,120 m + y`) and match the live graded terrain in [WorldMasterPlan.json](../Assets/Backcountry/Art/Terrain/WorldMasterPlan.json).

### Major Destinations & Graded Clearings

| Vision Region | Map / World Anchor | World `(X, Z)` | Elevation ASL | Graded Footprint | Historical Role & Future Construction Notes |
| --- | --- | :---: | :---: | :---: | --- |
| **The Forgotten Village** | `Juniper Base` | `(120, 5180)` | `1,758 m` | `72 m` plaza / `175 m` blend | Former flagship resort village & valley gateway. Planned cluster: main timber-and-stone day lodge (selective enterable main hall & panoramic windows), boarded village hotels/shops along a snow-buried pedestrian mall, ticket office, maintenance garage with abandoned snowcats, and the **Juniper Base Gondola** lower terminal. Receives every major central descent (*Cascade Highway*, *Juniper Parkway*, *Timber Creek Trail*, *Village Canyon Drop*) with a broad, natural stopping apron. |
| **Silverhorn Outpost** | `Silverhorn Base` | `(2260, 4400)` | `1,969 m` | `62 m` plaza / `150 m` blend | Secondary eastern base area across Timber Creek Gorge. Planned: weathered base lodge, equipment rental shed, snow-covered parking apron, and **Silverhorn Base Express** terminal. Connects southwest toward the Forgotten Village via *Timber Gorge Drop* and *Silver Valley Way*. |
| **Mid-Mountain Crossroads** | `Juniper Junction` | `(110, 1390)` | `2,652 m` | `55 m` terrace / `125 m` blend | **Primary candidate for the first vertical-slice abandoned location.** Sits directly at the natural exit of *Juniper Boulevard* and *West Cirque*, acting as the historic 4-lift hub (*Base Gondola*, *Summit Express*, *Glacier Peak Tram*, *Peak-to-Peak Connector*) plus a panoramic cafeteria lodge and ski-patrol shack. |
| **Eastern Mid-Station** | `Silverhorn Junction` | `(2140, 1940)` | `2,556 m` | `55 m` terrace / `120 m` blend | Mid-mountain shelf beneath *Silverhorn Main Bowl* and *Sun Bowl*, anchoring the eastern landing of the **Peak-to-Peak Connector** and **Silverhorn Summit Quad**, plus a sheltered timber warming hut. |
| **The Summits** | `Mount Juniper` / `Glacier Horn` / `Silverhorn Peak` | `(0, -760)` / `(-1550, -920)` / `(2450, -280)` | `3,637 m` / `3,720 m` / `3,600 m` | Natural summit shoulders | Exposed high-alpine summit terminals: **Glacier Peak Tram** upper concrete-and-timber dock perched beside the cirque rim, **Mount Juniper** patrol & summit unload deck overlooking the full 5.9 km valley, and **Silverhorn** upper quad return station. |
| **The Observatory** | `Sunridge Overlook` | `(-980, 2150)` | `2,928 m` | Elevated lateral ridge crest | Prominent panoramic spur separating central Juniper Valley from western Pine Hollow. Direct unbroken sightlines to Glacier Horn, Mount Juniper, Cascade Gorge, and the Forgotten Village. Planned site for a weathered octagonal alpine weather/snow-science observatory with frozen anemometers, panoramic glass, and historical snowpack logs. |
| **Restored Personal Cabin** | `Pine Hollow` | `(-2180, 4420)` | `~1,810 m` | Sheltered wooded meadow | Quiet, welcoming personal base contrasting sharply with the silent resort. Tucked in the wooded western valley below *Sunridge Powder Bowl* and *Hidden Tarns Valley*, reachable by skiing *Sunridge Backside*, *Hollow Express*, or *Hidden Fork → Pine Hollow Way*. Planned hub for trail map wall, session log, weather readout, and equipment loadout. |
| **Back-Valley Clearings** | `Hidden Fork` / `East Fork` | `(-3460, 1930)` / `(3460, 2190)` | `2,368 m` / `2,406 m` | `48 m` / `46 m` clearings | Former remote lift-loading pockets serving the far western and eastern valleys. Ideal for minimalist frozen drive terminals, a small weathered patrol shed, and snow-drifted trailhead maps. |

---

## 5. Eight Historical Abandoned Lift Corridors

Every lift corridor is already cleared (`11–15 m` forest cut) and mapped across the terrain so future frozen terminals, sagging cables, and silent suspended chairs align seamlessly with the historic run network:

| # | Corridor Name | Lower Terminal `(X, Z)` | Upper Terminal `(X, Z)` | Horizontal Span | Vertical Rise | Historic Role |
| :---: | --- | :---: | :---: | ---: | ---: | --- |
| 1 | **Juniper Base Gondola** | `(165, 5110)` | `(154, 1412)` | `3,698 m` | `~894 m` | Main spine out of Forgotten Village to Juniper Crossroads |
| 2 | **Juniper Summit Express** | `(96, 1362)` | `(35, -730)` | `2,093 m` | `~985 m` | High-speed chair climbing Juniper Ridge to Mount Juniper Summit |
| 3 | **Glacier Peak Tram** | `(56, 1352)` | `(-1490, -880)` | `2,715 m` | `~1,067 m` | Dramatic long-span alpine tram soaring over West Cirque & Thunderhead Bowl |
| 4 | **Silverhorn Base Express** | `(2220, 4340)` | `(2130, 1982)` | `2,360 m` | `~587 m` | Primary climb from Silverhorn Outpost to Silverhorn Mid-Station |
| 5 | **Silverhorn Summit Quad** | `(2152, 1906)` | `(2430, -250)` | `2,174 m` | `~1,044 m` | Alpine summit chair serving Silverhorn Main Bowl & Sun Bowl |
| 6 | **Peak-to-Peak Connector** | `(164, 1378)` | `(2092, 1935)` | `2,007 m` | `~96 m` (gorge span) | Iconic high-wire gondola spanning Timber Creek Gorge & Cedar Crest |
| 7 | **Northwind Quad** | `(-3490, 1935)` | `(-2690, 605)` | `1,552 m` | `~1,001 m` | Remote outer-pod chair rising out of Hidden Fork to Northwind Spire |
| 8 | **Divide Express** | `(3490, 2195)` | `(2992, 160)` | `2,095 m` | `~1,190 m` | Far-eastern ridge lift climbing from East Fork to High Divide |

*Note:* In `v0.9`, the existing lightweight scenic lift towers/chairs remain as optional spatial placeholders along these corridors; when the dedicated Abandoned Infrastructure milestone begins, they will be replaced with weathered, frozen, snow-draped towers, sagging cables, and proper loading/unloading terminals with verified LODs and colliders.

---

## 6. Historic Trail Network & Gold-Standard Pilot Corridor

To ensure the mountain plays as an exciting, varied alpine destination rather than flat transfer lanes, the **60 historic runs (`134.7 km`)** were reconstructed in `v0.9` with a real big-mountain distribution modeled after Jackson Hole and Revelstoke:

- **6 Green (`10.0%`)** — Genuine gentle warm-ups and valley return lines (*Easy Street*, *Meadow Loop*, *Village Green*, *Silver Valley Way*, *Pine Hollow Way*, *East Fork Return*).
- **29 Blue (`48.3%`)** — Flowing banked cruisers, ridge descents, and undulating forest runs (`13.3°` median, only `6.8%` `< 10°`).
- **16 Black Diamond (`26.7%`)** — Steep fall-line headwalls, natural mogul slopes, and technical tree cuts (`16.6°` median, `32.3°` p90).
- **8 Double-Black Diamond (`13.3%`)** — Dramatic alpine couloirs, chutes, and corniced entries (`19.2°` median, `35.9°` p90, `0.0%` uphill).
- **1 Dedicated Freestyle Line (`1.7%`)** — *Cascade Park Line* (`13.4°` median across organic snow-feathered kickers, rollers, and halfpipe walls, flanked by *Silverhorn Progression Park*).

### Gold-Standard Pilot Region (Mount Juniper Summit → Forgotten Village)
The benchmark region for all upcoming first-person, rendering, audio, and abandoned-resort vertical-slice milestones runs continuously down the central massif:
1. **Mount Juniper Summit (`3,637 m`)** — Panoramic exposed start & future summit station site.
2. **Upper Juniper Express (`3,637 → 3,120 m`)** — Dramatic `28.8°` median upper headwall plunging between granite crags.
3. **Juniper Ridge & Bowls (`3,120 → 2,652 m`)** — Multiple parallel lines: *Juniper Boulevard*, *West Cirque Bowl* (cirque powder), *Spruce Glades* (technical trees), *Timberline Cut*, and *Bumps Alley* (moguls).
4. **Juniper Mid-Crossroads (`2,652 m`)** — Central 4-lift junction & planned first abandoned-lodge vertical slice.
5. **Cascade Headwall, Gorge & Terrain Park (`2,652 → 2,050 m`)** — Banked turns, sweeping forest plunges, reclaimed trail-edge saplings, and adjacent *Cascade Terrain Park*.
6. **Lower Timber Gorge → Forgotten Village (`2,050 → 1,758 m`)** — Sustained `12°–20°` forest descent opening naturally onto the broad snow clearing at **Juniper Base**.

---

## 7. Phased Future Rollout (Aligned with Vision Quality Gates)

1. **Completed (`v0.9`):** Mountain realism, steepness reconstruction (`9.05%` `< 10°` overall, `1,959 m` relief), 4 distinct bowl archetypes, weathered snow shader, reclaimed outer-trail saplings, natural base run-outs, Gold-Standard 3–5+ min benchmark descent (`Tools/unity.sh goldrun`), and this historical master plan.
2. **Next (`v1.0` — First-Person Contact, Rendering & Sound):** Refine ski-snow contact events, snow spray, lighting/exposure, hero conifer/impostor transitions, and wind/shelter environmental audio across the Gold-Standard Pilot.
3. **Abandoned Resort Vertical Slice (Single Location First):** Lock final fictional name, graphic signage identity, and build **Juniper Mid-Crossroads** (or **Mount Juniper Summit Station**) as one complete, museum-grade abandoned location with verified M5 Air frame-time budgets before expanding across the remaining 5 hubs.
4. **Full Resort World-Building & Exploration Loop:** Roll out weathered lifts, selective enterable interiors, the **Observatory** at *Sunridge Overlook*, the **Restored Personal Cabin** at *Pine Hollow*, recoverable historical trail maps, discovery journal, and fast-travel/uphill balance.
