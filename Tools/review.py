"""Check the latest player screenshots and assemble a labeled review sheet."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageStat
import re

root = Path(__file__).resolve().parents[1]
captures = root / "Captures"
log = (root / "Logs/capture.log").read_text(errors="replace")
if "SMOKE PASSED" not in log or re.search(r"Exception:|Shader error|SMOKE FAILED|MissingReference", log):
    raise SystemExit("Player smoke test failed. Inspect Logs/capture.log")
def latest_trace(suffix):
    path = max((captures / "PhysicsLab").glob("*-LinkedTurns" + suffix + ".csv"), key=lambda p: p.stat().st_mtime_ns)
    if path.stat().st_mtime_ns < (captures / ".started").stat().st_mtime_ns:
        raise SystemExit(f"Stale trace {path}")
    rows = path.read_bytes().splitlines()
    if len(rows) != 1201 or not path.with_suffix(".json").is_file():
        raise SystemExit(f"Incomplete trace {path}")
    return rows

live = latest_trace("")
if live != latest_trace("-B") or live == latest_trace("-A"):
    raise SystemExit("Rendered ride must reproduce B and differ from A")
print("Linked turns reproduced preset B for all 1200 ticks")

sheet = Image.new("RGB", (1280, 1950), "#102031")
draw = ImageDraw.Draw(sheet)
previous = None
for index, name in enumerate(["01-summit", "02-carve", "03-jump", "04-stop", "05-orbit", "06-finish",
                              "07-ice", "08-lab", "09-powder", "10-release"]):
    path = captures / (name + ".png")
    if path.stat().st_mtime_ns < (captures / ".started").stat().st_mtime_ns:
        raise SystemExit(f"{name} comes from an older run")
    with Image.open(path) as source:
        frame = source.convert("RGB")
    if frame.width < 960 or frame.height < 540:
        raise SystemExit(f"{name} rendered too small at {frame.size}")
    sample = frame.resize((160, 90))
    contrast = ImageStat.Stat(sample.convert("L")).stddev[0]
    pink = sum(r > 220 and g < 50 and b > 220 for r, g, b in sample.getdata())
    if contrast < 18 or pink > 12 or previous == sample.tobytes():
        raise SystemExit(f"{name} is flat, has a missing shader, or repeats the previous capture")
    previous = sample.tobytes()
    x, y = index % 2 * 640, index // 2 * 390
    sheet.paste(frame.resize((640, 360), Image.Resampling.LANCZOS), (x, y))
    draw.text((x+15, y+368), name.upper(), "#D5FAFF")
    print(f"{name}  {frame.width} x {frame.height}  contrast {contrast:.1f}  magenta samples {pink}")
sheet.save(captures / "review.jpg", quality=93)
