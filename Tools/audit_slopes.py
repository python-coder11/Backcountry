"""Measure signed downhill angles on the shipped base map, before runtime moguls and jumps."""
import csv
import json
import sys

import numpy as np

from build_alpine_world import TERRAIN_DIR, build_trail_definitions, sample_catmull_rom, sample_height_grid

plan = json.loads((TERRAIN_DIR / "WorldMasterPlan.json").read_text())
grid = np.fromfile(TERRAIN_DIR / "WorldHeightmap.bytes", "<u2").reshape((plan["heightRes"],) * 2)
height = plan["minY"] + grid.astype(float) * ((plan["maxY"] - plan["minY"]) / 65535)
assert abs(sample_height_grid(height, np.array([0]), np.array([0]))[0]) < 0.1
writer = csv.writer(sys.stdout, lineterminator="\n")
writer.writerow(["trail", "difficulty", "length_m", "drop_m", "segments", "p10_deg", "median_deg",
                 "p90_deg", "max_deg", "max100m_deg", "below10_pct", "over25_pct", "crossfall_median_deg", "steepening5_pct"])
groups = {}
for name, rating, _, _, points in build_trail_definitions():
    path = sample_catmull_rom(points, samples_per_seg=14)
    arc = np.r_[0, np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]
    distance = np.arange(0, arc[-1], 20)
    x, z = [np.interp(distance, arc, axis) for axis in path.T]
    y = sample_height_grid(height, x, z)
    angles = np.degrees(np.arctan(-np.diff(y) / 20))
    # Signed fall along the route can be very different from the hillside's steepest descent.
    dx, dz = np.gradient(x), np.gradient(z)
    scale = 4 / np.hypot(dx, dz)
    left = sample_height_grid(height, x - dz * scale, z + dx * scale)
    right = sample_height_grid(height, x + dz * scale, z - dx * scale)
    cross = np.degrees(np.arctan(abs(left - right) / 8))
    ends = sample_height_grid(height, *path[[0, -1]].T)
    assert np.isfinite(angles).all() and len(angles) > 1 and np.isfinite(cross).all()
    groups.setdefault(rating, []).append(angles)
    steepest = np.degrees(np.arctan(np.max(y[:-5] - y[5:]) / 100))
    stats = [*np.percentile(angles, [10, 50, 90, 100]), steepest, 100 * np.mean(angles < 10),
             100 * np.mean(angles > 25), np.median(cross), 100 * np.mean(np.diff(angles) >= 5)]
    writer.writerow([name, rating, round(float(arc[-1])), round(float(ends[0] - ends[1])),
                     len(angles), *(f"{v:.1f}" for v in stats)])
assert sum(map(len, groups.values())) == len(plan["trails"])
for key, values in [*sorted(groups.items()), ("all", sum(groups.values(), []))]:
    a = np.concatenate(values)
    print(key, len(values), len(a), "p10/50/90", np.percentile(a, [10, 50, 90]).round(2),
          "% <10, >25, uphill", (100 * np.array([np.mean(a < 10), np.mean(a > 25), np.mean(a < 0)])).round(2),
          file=sys.stderr)

dz, dx = np.gradient(height, 4)
print("Whole grid fall-line p10/50/90", np.percentile(np.degrees(np.arctan(np.hypot(dx, dz))),
                                                  [10, 50, 90]).round(2), file=sys.stderr)
for spawn in plan["spawns"]:
    heading = np.radians(spawn["heading"])
    d = np.array([0, 10, 24, 60, 100])
    line = [spawn["x"], spawn["z"]] + d[:, None] * [np.sin(heading), np.cos(heading)]
    y = sample_height_grid(height, *line.T)
    print(spawn["name"], "10/24/60/100 m", np.degrees(np.arctan((y[0] - y[1:]) / d[1:])).round(1),
          file=sys.stderr)
