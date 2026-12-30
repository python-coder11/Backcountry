using UnityEngine;
using static Backcountry.SkiRun;

namespace Backcountry
{
    /// <summary>
    /// Minimal alpine gameplay HUD (compass tape, elevation, location, traversal mode, speed,
    /// contextual prompts & Hide-HUD toggle) cleanly separated from Developer Diagnostics (F3)
    /// and Physics Lab (F2, preserving exact automated test layout coordinates).
    /// </summary>
    sealed class RunHud
    {
        static readonly Color Ink = new(.024f, .048f, .078f, .72f);
        static readonly Color InkDeep = new(.018f, .040f, .066f, .92f);
        static readonly Color Ice = new(.64f, .92f, .96f);
        static readonly Color Amber = new(.95f, .50f, .16f);
        static readonly Color Muted = new(.72f, .79f, .86f);
        static readonly Color Hairline = new(.64f, .92f, .96f, .22f);
        GUIStyle label;

        static void Box(float x, float y, float w, float h, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(float x, float y, float w, float h, string value, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
        {
            label.normal.textColor = color;
            label.alignment = align;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            GUI.Label(new Rect(x, y, w, h), value, label);
        }

        int page, focus = -1, dragging = -1, count;
        Trial trial;
        readonly string[] pages = { "Turns", "Glide", "Air", "Packed", "Powder", "Ice" };
        readonly int trialCount = System.Enum.GetValues(typeof(Trial)).Length;
        readonly string[] metrics = { "6 s", "End", "Brake", "Slip", "Air", "Hit" };
        static readonly (float deg, string tag)[] Cardinals = {
            (0f, "N"), (45f, "NE"), (90f, "E"), (135f, "SE"),
            (180f, "S"), (225f, "SW"), (270f, "W"), (315f, "NW")
        };
        float frameTime;
        // Cached HUD strings minimize per-frame GC allocations when HUD is visible
        int lastSpeed = -1, lastElevation = int.MinValue, lastDistHundredths = -1, lastDrop = -1, lastModeId = -1, lastStartId = int.MinValue;
        bool lastFp, lastMetric;
        string cachedSpeedStr = "0", cachedSubStr = "";
        string toastText;
        float toastUntil;

        public void ShowToast(string message, float duration = 2.0f)
        {
            toastText = message;
            toastUntil = Time.unscaledTime + duration;
        }

        void DrawCompass(float w, float headingDeg)
        {
            const float cw = 320f, ch = 36f;
            float cx = (w - cw) * 0.5f, cy = 22f;
            Box(cx, cy, cw, ch, Ink);
            Box(cx, cy + ch, cw, 1, Hairline);
            // Center carrot marker
            Box(cx + cw * 0.5f - 1f, cy, 2f, 8f, Amber);

            float pxPerDeg = 2.6f;
            float centerX = cx + cw * 0.5f;
            for (int d = -60; d <= 60; d += 15)
            {
                float tickDeg = Mathf.Round((headingDeg + d) / 15f) * 15f;
                float delta = Mathf.DeltaAngle(headingDeg, tickDeg);
                float tx = centerX + delta * pxPerDeg;
                if (tx < cx + 10f || tx > cx + cw - 10f) continue;

                float norm = Mathf.Repeat(tickDeg, 360f);
                string card = null;
                for (int i = 0; i < Cardinals.Length; i++)
                    if (Mathf.Abs(Mathf.DeltaAngle(norm, Cardinals[i].deg)) < 1f) { card = Cardinals[i].tag; break; }

                if (card != null)
                {
                    bool major = card.Length == 1;
                    Text(tx - 16f, cy + 8f, 32f, 22f, card, major ? 13 : 11, major ? Color.white : Ice, TextAnchor.MiddleCenter, bold: major);
                }
                else
                {
                    Box(tx, cy + 20f, 1f, 7f, new Color(0.68f, 0.78f, 0.88f, 0.45f));
                }
            }
        }

        void Panel(SkiRun run, float x, float scale)
        {
            var units = run.Settings;
            var lab = run.Lab;
            var t = lab.Live;
            var mouse = run.Pointer;
            var key = run.Keys;
            var pointer = mouse?.position.ReadValue() ?? Vector2.zero;
            pointer = new Vector2(pointer.x / scale - x, (Screen.height - pointer.y) / scale - 28);
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (mouse == null || !mouse.leftButton.isPressed) dragging = -1;
            if (key != null && key.tabKey.wasPressedThisFrame && count > 0)
                focus = (focus + (key.shiftKey.isPressed ? count - 1 : 1)) % count;
            count = 0;

            GUI.BeginGroup(new Rect(x, 28, 384, 664));
            Box(0, 0, 384, 664, InkDeep);
            Box(0, 0, 384, 4, Ice);
            Text(18, 13, 285, 32, "Physics Lab", 24, Color.white);

            bool Button(int left, int y, int width, string title, bool active = false, bool enabled = true)
            {
                int id = count++;
                bool hover = new Rect(left, y, width, 30).Contains(pointer);
                var fill = active ? Ice : hover && enabled ? new Color(.2f, .39f, .49f) : new Color(.09f, .19f, .25f);
                Box(left, y, width, 30, fill);
                if (focus == id) Box(left, y + 28, width, 2, Amber);
                Text(left, y, width, 30, title, 13, enabled ? active ? InkDeep : Color.white : Color.gray, TextAnchor.MiddleCenter);
                if (enabled && hover && click) focus = id;
                return enabled && (hover && click || focus == id && key != null && key.enterKey.wasPressedThisFrame);
            }

            if (Button(294, 14, 72, "Close")) lab.Open = false;
            for (int i = 0; i < pages.Length; i++)
                if (Button(18 + i * 59, 59, 54, pages[i], page == i)) page = i;

            int row = 0;
            void Slider(string name, ref float value, float min, float max, string format = "F2", float scaleValue = 1f)
            {
                int id = count++;
                int y = 102 + row++ * 30;
                if (!lab.Recording)
                {
                    if (click && new Rect(148, y, 149, 30).Contains(pointer)) dragging = focus = id;
                    if (dragging == id) value = Mathf.Lerp(min, max, (pointer.x - 152) / 141);
                    if (focus == id && key != null)
                    {
                        float step = (max - min) / 100;
                        if (key.minusKey.wasPressedThisFrame) value = Mathf.Clamp(value - step, min, max);
                        if (key.equalsKey.wasPressedThisFrame) value = Mathf.Clamp(value + step, min, max);
                    }
                }
                float w = 141 * Mathf.InverseLerp(min, max, value);
                Color color = lab.Recording ? Color.gray : id == focus ? Amber : Ice;
                Text(18, y, 131, 30, name, 14, Color.white);
                Box(152, y + 13, 141, 4, new Color(.2f, .33f, .4f));
                Box(152, y + 13, w, 4, color);
                Box(148 + w, y + 7, 8, 16, color);
                Text(300, y, 66, 30, (value * scaleValue).ToString(format), 15, color, TextAnchor.MiddleRight);
            }

            void Snow(ref SkiTuning.Snow snow)
            {
                Slider("Friction", ref snow.friction, 0, .12f, "F3");
                Slider("Snow drag", ref snow.speedDrag, 0, .02f, "F4");
                Slider("Edge grip / s", ref snow.edgeGrip, 0, 24);
                Slider($"Brake {units.LengthUnit}/s²", ref snow.braking, 0, 22, scaleValue: units.LengthScale);
            }

            switch (page)
            {
                case 0:
                    Slider("Edge rate / s", ref t.weightTransfer, 1, 12);
                    Slider($"Sidecut {units.LengthUnit}", ref t.carveRadius, 4, 25, scaleValue: units.LengthScale);
                    Slider("Max edge °", ref t.maxEdgeDegrees, 0, 70);
                    Slider("Lateral limit g", ref t.lateralG, .4f, 2.5f);
                    Slider("Recenter / s", ref t.recenter, 0, 1.5f);
                    break;
                case 1:
                    Slider($"Gravity {units.LengthUnit}/s²", ref t.gravity, 5, 15, scaleValue: units.LengthScale);
                    Slider("Upright drag", ref t.uprightDrag, .001f, .02f, "F4");
                    Slider("Tuck drag", ref t.tuckDrag, .001f, .02f, "F4");
                    break;
                case 2:
                    Slider($"Impulse {units.LengthUnit}/s", ref t.jumpSpeed, 0, 7, scaleValue: units.LengthScale);
                    Slider("Air yaw °/s", ref t.airTurnRate, 0, 90);
                    Slider("Recovery s", ref t.recoverySeconds, .05f, 1);
                    break;
                case 3: Snow(ref t.groomed); break;
                case 4: Snow(ref t.powder); break;
                case 5: Snow(ref t.ice); break;
            }

            if (Button(18, 258, 78, "Save A")) lab.Save(0);
            if (Button(102, 258, 78, "Load A", false, lab.Saved(0) && !lab.Recording)) lab.Load(0);
            if (Button(204, 258, 78, "Save B")) lab.Save(1);
            if (Button(288, 258, 78, "Load B", false, lab.Saved(1) && !lab.Recording)) lab.Load(1);
            if (Button(18, 295, 162, "Reset to defaults", false, !lab.Recording)) lab.Load(-1);
            if (Button(204, 295, 162, lab.Recording ? "Stop recording" : "Record ride", lab.Recording))
            {
                if (lab.Recording) lab.StopRecording();
                else lab.StartRecording(run.CourseName);
            }

            Box(18, 344, 348, 1, new Color(.2f, .33f, .4f));
            Text(18, 354, 348, 24, "10 SECOND TRIAL   /   120 HZ", 12, Ice);
            bool prev = Button(18, 384, 42, "<");
            if (Button(324, 384, 42, ">") || prev)
            {
                trial = (Trial)(((int)trial + (prev ? -1 : 1) + trialCount) % trialCount);
                lab.ClearResults();
            }
            Text(60, 384, 264, 30, trial.ToString(), 18, Color.white, TextAnchor.MiddleCenter);
            if (Button(18, 425, 162, "Ride live settings", false, !lab.Recording)) run.Watch(trial);
            if (Button(204, 425, 162, "Compare A / B", false, lab.Saved(0) && lab.Saved(1) && !lab.Recording))
                lab.Compare(trial, run.LabSnow);

            if (lab.Results == null)
            {
                Text(18, 473, 350, 24, "Ride follows a fixed input sequence.", 15, Color.white);
                Text(18, 499, 350, 24, "Save two setups to compare the same line.", 14, Ice);
                Text(18, 525, 350, 24, "Recordings lock sliders until you stop.", 14, Ice);
                Text(18, 551, 350, 24, "Tab   Select      - / +   Tune      Enter   Apply", 14, Ice);
            }
            else
            {
                bool braking = trial == Trial.Braking || trial == Trial.Powder || trial == Trial.Ice || trial == Trial.Skid;
                metrics[2] = braking ? "Brake" : "Width";
                for (int k = 0; k < metrics.Length; k++)
                    Text(45 + 53 * k, 468, 50, 22, metrics[k], 14, Ice, TextAnchor.MiddleRight);
                for (int i = 0; i < 2; i++)
                {
                    var r = lab.Results[i];
                    float f = units.LengthScale;
                    float[] values = { r.atSix * f, r.final * f, (braking ? r.brakingDistance : r.lateral) * f, r.peakSlip * f, r.airTime, r.impact * f };
                    Text(18, 494 + i * 27, 25, 25, i == 0 ? "A" : "B", 15, Amber);
                    for (int k = 0; k < values.Length; k++)
                        Text(45 + 53 * k, 494 + i * 27, 50, 25, values[k].ToString("F2"), 14, Color.white, TextAnchor.MiddleRight);
                }
                Text(18, 554, 348, 23, $"Speed in {units.LengthUnit}/s    •    Distance in {units.LengthUnit}    •    Air in s", 13, Ice);
            }
            Box(18, 592, 348, 1, new Color(.2f, .33f, .4f));
            Text(18, 602, 355, 24, lab.Status, 14, Amber);
            Text(18, 628, 355, 22, "T  Course    [ ]  Start    F3  Data    F4  Rec", 14, Color.white);
            GUI.EndGroup();
        }

        public void Draw(SkiRun run)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (run.State == Phase.Menu) return;

            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(), wordWrap = false };
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            var motor = run.Motor;
            var units = run.Settings;
            bool hudHidden = run.Settings != null && run.Settings.hideHud;
            bool menuOpen = run.MenuOpen;

            if (!hudHidden && !menuOpen)
            {
                // Top-center restrained alpine compass tape
                DrawCompass(w, run.CompassHeading);

                // Minimal alpine location + elevation + run telemetry badge (cached to avoid per-frame string churn!)
                Box(28, 22, 288, 58, Ink);
                Box(28, 22, 3, 58, Amber);
                int elevation = units.Length(WorldData.ElevDatum + motor.Position.y);
                int distHundredths = run.StartIndex < 0 && run.RunDistanceMeters > 25f ? Mathf.RoundToInt(units.Distance(run.RunDistanceMeters) * 100f) : -1;
                int drop = distHundredths >= 0 ? units.Length(run.RunVerticalDropMeters) : -1;
                int modeId = (int)motor.Mode;
                if (elevation != lastElevation || distHundredths != lastDistHundredths || drop != lastDrop
                    || modeId != lastModeId || lastStartId != run.StartIndex || lastFp != run.FirstPerson || lastMetric != units.metricUnits)
                {
                    lastElevation = elevation; lastDistHundredths = distHundredths; lastDrop = drop;
                    lastModeId = modeId; lastStartId = run.StartIndex; lastFp = run.FirstPerson; lastMetric = units.metricUnits;
                    string modeTag = motor.Mode == TraversalMode.OnFoot ? "FOOT" : motor.Mode == TraversalMode.SkiTouring ? "TOUR" : "SKI";
                    string distTag = distHundredths >= 0
                        ? $"  •  {distHundredths * .01f:F2} {units.DistanceUnit}  (-{drop:N0} {units.ElevationUnit})"
                        : $"  •  {(run.FirstPerson ? "1ST" : "3RD")}";
                    cachedSubStr = run.StartIndex < 0
                        ? $"{modeTag}  •  {elevation:N0} {units.ElevationUnit}{distTag}"
                        : $"PHYSICS LAB  /  {run.StartIndex + 1:00}";
                }
                Text(42, 27, 266, 18, cachedSubStr, 11, Ice);
                Text(42, 46, 266, 26, run.CourseName, 18, Color.white);

                // Clean minimal speed readout
                int displaySpeed = units.Speed(motor.Speed);
                if (displaySpeed != lastSpeed) { lastSpeed = displaySpeed; cachedSpeedStr = displaySpeed.ToString(); }
                float sx = run.Lab.Open ? 28 : w - 186, sy = h - 108;
                Box(sx, sy, 158, 82, Ink);
                Text(sx + 6, sy + 1, 88, 58, cachedSpeedStr, 46, Color.white, TextAnchor.MiddleRight);
                Text(sx + 102, sy + 22, 50, 26, units.SpeedUnit, 12, Ice);
                for (int i = 0; i < 25; i++)
                    Box(sx + 16 + i * 5, sy + 64, 3, 6, i < motor.Speed ? (i < 21 ? Ice : Amber) : new Color(.22f, .31f, .38f, .65f));

                // Ultra-clean 2-line start hint showing only the 6 core controls (disappears once moving!)
                if (run.State == Phase.Ready && !run.Lab.Open)
                {
                    const float left = 28;
                    Box(left, h - 88, 708, 62, Ink);
                    Box(left, h - 88, 3, 62, Ice);
                    string trick = run.Settings.swapTrickButtons ? "Q" : "Shift";
                    Text(left + 16, h - 82, 678, 24, $"W A S D  Ski     Space  Jump (hold for more height)     Click  Grab     {trick} + Direction  Air trick", 13, Color.white);
                    Text(left + 16, h - 55, 678, 20, "M  Trail Map & Park     C  Camera     Tab  Skis / Skins / Walk     R  Restart     Esc  Controls", 12, Ice, TextAnchor.MiddleLeft, bold: false);
                }

                // Subtle jump-charge meter when holding Space / A on snow so jump preload feels unmistakable!
                if (run.State == Phase.Skiing && motor.FreeExplore && motor.Grounded && !motor.Grinding && motor.Preload > 0.06f && !run.Lab.Open)
                {
                    const float pw = 148f, ph = 6f;
                    float pxBar = (w - pw) * 0.5f, pyBar = h - 42f;
                    Box(pxBar - 2, pyBar - 2, pw + 4, ph + 4, InkDeep);
                    Box(pxBar, pyBar, pw * Mathf.Clamp01(motor.Preload), ph, motor.Preload > 0.85f ? Amber : Ice);
                    Text(pxBar - 30, pyBar - 20, pw + 60, 16, "POP CHARGE", 10, Ice, TextAnchor.MiddleCenter);
                }

                // Live Freestyle Trick & Combo Callout (only shown while throwing or landing tricks!)
                var tr = run.Tricks;
                if (tr != null && !run.Lab.Open && run.State == Phase.Skiing)
                {
                    if (tr.IsActive && !string.IsNullOrEmpty(tr.LiveTitle))
                    {
                        const float bw = 420f, bh = 54f;
                        float bx = (w - bw) * 0.5f, by = h - 126f;
                        Box(bx, by, bw, bh, InkDeep);
                        Box(bx, by, bw, 2f, Ice);
                        Text(bx + 14, by + 6, bw - 28, 22, tr.LiveTitle, 14, Color.white, TextAnchor.MiddleCenter);
                        string sub = tr.ComboCount > 0
                            ? $"+{tr.LivePoints:N0} PTS   •   LINE COMBO ×{tr.ComboCount + 1}"
                            : $"+{tr.LivePoints:N0} PTS";
                        Text(bx + 14, by + 29, bw - 28, 18, sub, 11, Amber, TextAnchor.MiddleCenter);
                    }
                    else if (tr.BannerTimer > 0f && !string.IsNullOrEmpty(tr.BannerTitle))
                    {
                        float alpha = Mathf.Clamp01(tr.BannerTimer * 1.8f);
                        const float bw = 430f, bh = 58f;
                        float bx = (w - bw) * 0.5f, by = h - 128f;
                        Color accent = tr.BannerStomped ? Ice : Amber;
                        Box(bx, by, bw, bh, new Color(InkDeep.r, InkDeep.g, InkDeep.b, 0.88f * alpha));
                        Box(bx, by, bw, 3f, new Color(accent.r, accent.g, accent.b, alpha));
                        string badge = tr.BannerStomped ? $"{tr.BannerBadge}   +{tr.BannerPoints:N0}" : tr.BannerBadge;
                        Text(bx + 14, by + 7, bw - 28, 22, tr.BannerTitle, 14, new Color(1f, 1f, 1f, alpha), TextAnchor.MiddleCenter);
                        Text(bx + 14, by + 31, bw - 28, 19, badge, 12, new Color(accent.r, accent.g, accent.b, alpha), TextAnchor.MiddleCenter);
                    }
                }

                // End of !hudHidden block: still show toast notifications briefly even if player just pressed H to hide HUD!
            }
            if (!menuOpen && !string.IsNullOrEmpty(toastText) && Time.unscaledTime < toastUntil)
            {
                float remain = toastUntil - Time.unscaledTime;
                float alpha = Mathf.Clamp01(remain * 2.5f);
                const float tw = 310f, th = 32f;
                float tx = (w - tw) * 0.5f, ty = 68f;
                Box(tx, ty, tw, th, new Color(InkDeep.r, InkDeep.g, InkDeep.b, 0.86f * alpha));
                Box(tx, ty + th - 2f, tw, 2f, new Color(Amber.r, Amber.g, Amber.b, alpha));
                Text(tx, ty, tw, th, toastText, 12, new Color(1f, 1f, 1f, alpha), TextAnchor.MiddleCenter);
            }

            // Permanent Developer Performance Diagnostics (F3) & CSV Benchmark Recorder (F7)
            frameTime = Mathf.Lerp(frameTime, Time.unscaledDeltaTime, .08f);
            if (run.Diagnostics && !menuOpen)
            {
                var perf = run.Perf != null ? run.Perf.Latest : default;
                var q = run.Quality;
                var fs = run.ForestStats;
                var ss = run.StreamingStats;

                Box(28, 90, 412, 316, InkDeep);
                Box(28, 90, 412, 2, Ice);

                float fps = perf.currentFps > 0.5f ? perf.currentFps : (1f / Mathf.Max(0.001f, frameTime));
                string boundTag = perf.streamBound ? "STRM" : perf.gpuBound ? "GPU" : (perf.cpuBound ? "CPU" : "OK");
                Color boundCol = perf.streamBound || perf.gpuBound ? Amber : (perf.cpuBound ? new Color(1f, 0.35f, 0.35f) : Ice);
                string recTag = run.Perf != null && run.Perf.RecordingCsv ? "  ● CSV" : "";
                Text(42, 95, 326, 19, $"PERF • {fps:F0} FPS  AVG {perf.averageFps:F0}  1% LOW {perf.onePercentLowFps:F0}{recTag}", 12, Ice);
                Text(366, 95, 62, 19, $"[{boundTag}]", 11, boundCol, TextAnchor.MiddleRight);

                Text(42, 114, 386, 17, $"Active CPU {perf.activeCpuMs:F1}  Wait {perf.presentWaitMs:F1}  RT {perf.renderThreadMs:F1}  GPU {perf.gpuFrameMs:F1} ms", 11, Color.white);
                Text(42, 131, 386, 17, $"P50 {perf.p50FrameMs:F1}  P95 {perf.p95FrameMs:F1}  P99 {perf.p99FrameMs:F1}  Max {perf.maxFrameMs:F1} ms  ({q?.Pacing.CadenceLabel})", 10, Muted);

                // Live rolling frame-time bar graph (0..40 ms scale with dynamic target & 2x target lines)
                const float gx = 42f, gy = 152f, gw = 384f, gh = 44f;
                Box(gx, gy, gw, gh, new Color(0.01f, 0.022f, 0.038f, 0.92f));
                float budget = perf.targetBudgetMs > 1f ? perf.targetBudgetMs : 16.67f;
                float lineTarget = gy + gh - Mathf.Clamp01(budget / 40f) * gh;
                float lineDouble = gy + gh - Mathf.Clamp01((budget * 2f) / 40f) * gh;
                Box(gx, lineTarget, gw, 1f, new Color(0.32f, 0.85f, 0.62f, 0.45f));
                Box(gx, lineDouble, gw, 1f, new Color(0.95f, 0.50f, 0.16f, 0.45f));
                if (run.Perf != null && run.Perf.HistoryCount > 1)
                {
                    var hist = run.Perf.History;
                    int count = Mathf.Min(run.Perf.HistoryCount, 180);
                    int head = run.Perf.HistoryHead;
                    float barW = gw / 180f;
                    for (int i = 0; i < count; i++)
                    {
                        int idx = (head - count + i + PerformanceMonitor.HistoryLength) % PerformanceMonitor.HistoryLength;
                        float ms = hist[idx];
                        float bh = Mathf.Clamp01(ms / 40f) * (gh - 2f);
                        Color c = ms <= budget * 1.06f ? Ice : (ms <= budget * 1.55f ? Amber : new Color(0.96f, 0.28f, 0.25f));
                        Box(gx + i * barW, gy + gh - bh, Mathf.Max(1f, barW - 0.5f), bh, c);
                    }
                }

                // Subsystem & Streaming Diagnostics
                Text(42, 200, 386, 17, $"Work ms  Phys {perf.physicsMs:F2}  Terr {perf.terrainStreamMs:F2}  Cell {perf.cellStreamMs:F2}  Frst {perf.forestRenderMs:F2}  Pose {perf.poseCamMs:F2}", 10, Color.white);
                Text(42, 217, 386, 17, $"Stream   Chk {ss.activeChunks}  Pend {ss.pendingJobs}  Pool {ss.pooledTiles}  Cells {ss.activeCells}  (+{ss.commits}t/+{ss.cellsBuilt}c)", 10, Muted);

                string adaptTag = q != null && run.Settings != null && run.Settings.adaptiveGraphics ? q.Adaptive.StatusLabel : "Fixed";
                float effScale = q != null ? q.EffectiveRenderScale * 100f : 100f;
                string ssaoTag = q != null && q.EffectiveSsao ? "AO" : "NoAO";
                Text(42, 235, 386, 17, $"Preset {q?.Preset} • {effScale:F0}% • T{q?.EffectiveShaderTier} • {ssaoTag} • Sh {q?.EffectiveShadowDistance * units.LengthScale:F0}{units.LengthUnit} • {adaptTag}", 10, Ice);
                Text(42, 252, 386, 17, $"Draws {perf.drawCalls}  Tris {perf.triangles / 1000f:F0}K  Mem {perf.totalUsedMemoryMb:F0}MB  GC0 {perf.gcGen0Total}(+{perf.gcGen0Delta})  F7 CSV", 10, Muted);
                Text(42, 269, 386, 17, $"Trees L0/1/2 {fs.lod0}/{fs.lod1}/{fs.lod2}   Rocks {fs.rocks}   Towers {fs.towers}   >20ms {perf.spikesOver20Ms}", 10, Muted);

                Box(42, 289, 384, 1, Hairline);
                Text(42, 294, 386, 18, $"PHYS • {motor.Surface} / {(motor.Grounded ? motor.Mode.ToString() : "Air")}  {motor.Speed * units.LengthScale:F1} {units.LengthUnit}/s ({motor.Acceleration * units.LengthScale:+0.0;-0.0;0} {units.LengthUnit}/s²)  Slope {motor.Slope:F1}°", 11, Ice);
                Text(42, 313, 386, 18, $"Slip {motor.Slip * units.LengthScale:F1} {units.LengthUnit}/s  Edge {motor.Edge:F2}  Load {motor.Load:F2} g  L {motor.LeftPressure:P0}  Fric {motor.Friction:F3}", 11, Color.white);
                Text(42, 332, 386, 18, $"Spin {motor.Spin:F0}°  Flip {motor.Flip:F0}°  {(motor.Switch ? "Switch" : "Fwd")}  Hit {motor.LastHitSpeed * units.LengthScale:F1} {units.LengthUnit}/s  Flex {motor.Compression:P0}", 10, Amber);
                Text(42, 352, 386, 18, $"AdaptLog: {q?.Adaptive.LastActionLog}", 10, Muted);
                Box(28, 376, 412, 30, InkDeep);
                Text(42, 380, 386, 20, $"Res {Screen.width}×{Screen.height}  VSync {QualitySettings.vSyncCount}  LOD {q?.LodBias * 100f:F0}%  Steps {run.LastFrameFixedSteps}", 10, Muted);
            }
            if ((run.Lab.Recording || run.Replay.HasValue) && !menuOpen)
            {
                Box(28, 412, 412, 34, InkDeep);
                Text(42, 415, 386, 28, $"{run.Replay}  {(run.Lab.Recording ? $"REC   {run.Lab.Seconds:F1} s" : "Replay")}", 14, Amber);
            }
            if (run.Lab.Open && !menuOpen) Panel(run, w - 414, scale);

            // End-of-run or collision overlay (or compact pause overlay during automated orbit captures)
            if (!menuOpen && run.State != Phase.Skiing && run.State != Phase.Ready)
            {
                string title = run.State == Phase.Paused ? "Paused" :
                    run.State == Phase.Finish ? "Run complete" : "Off the run";
                Box(w / 2 - 165, h / 2 - 116, 330, 108, InkDeep);
                Box(w / 2 - 165, h / 2 - 116, 330, 3, Amber);
                Text(w / 2 - 165, h / 2 - 104, 330, 48, title, 30, Color.white, TextAnchor.MiddleCenter);
                Text(w / 2 - 165, h / 2 - 54, 330, 30, run.State == Phase.Paused ?
                    "Esc / Start   Resume    R / Y   Reset" : "Space / R / Y   Restart this line", 15, Ice, TextAnchor.MiddleCenter);
            }
            GUI.matrix = saved;
        }
    }
}
