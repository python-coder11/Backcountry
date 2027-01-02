using UnityEngine;
using static Backcountry.SkiRun;

namespace Backcountry
{
    sealed class RunHud : AlpineUI
    {
        int page, focus = -1, dragging = -1, count;
        Trial trial;
        readonly string[] pages = { "Turns", "Glide", "Air", "Packed", "Powder", "Ice" };
        readonly int trialCount = System.Enum.GetValues(typeof(Trial)).Length;
        readonly string[] metrics = { "6 s", "End", "Brake", "Slip", "Air", "Hit" };
        float frameTime;
        int lastSpeed = -1;
        string cachedSpeedStr = "0";
        string toastText;
        float toastUntil;

        public void ShowToast(string message, float duration = 2.0f)
        {
            toastText = message;
            toastUntil = Time.unscaledTime + duration;
        }

        static void Ribbon(float x, float y, float width, float height, float alpha = 1)
        {
            var matrix = GUI.matrix;
            var slant = Matrix4x4.identity;
            slant.m01 = -.25f;
            slant.m03 = (y + height * .5f) * .25f;
            GUI.matrix *= slant;
            var color = InkDeep;
            color.a *= alpha;
            Box(x, y, width, height, color);
            GUI.matrix = matrix;
        }

        void TrailMark(float x, float y, int difficulty)
        {
            if (difficulty == 4)
            {
                Text(x - 15, y - 16, 30, 32, "★", 23, Amber, TextAnchor.MiddleCenter);
                return;
            }
            if (difficulty < 2)
            {
                var color = difficulty == 0 ? new Color(.22f, .91f, .5f) : new Color(.22f, .64f, 1);
                GUI.DrawTexture(new Rect(x - 8, y - 8, 16, 16), Texture2D.whiteTexture,
                    ScaleMode.StretchToFill, true, 0, color.linear, 0, difficulty == 0 ? 8 : 0);
                return;
            }
            // White edges keep black diamonds distinct on the navy ribbon.
            var saved = GUI.matrix;
            for (int i = 0; i < difficulty - 1; i++)
            {
                GUI.matrix = saved * Matrix4x4.TRS(new Vector3(x + i * 17, y, 0), Quaternion.Euler(0, 0, 45), Vector3.one);
                Box(-7, -7, 14, 14, Color.white);
                Box(-5, -5, 10, 10, Color.black);
            }
            GUI.matrix = saved;
        }

        void DrawReadout(SkiRun run, float bottom)
        {
            var units = run.Settings;
            int speed = units.Speed(run.Motor.Speed);
            if (speed != lastSpeed)
            {
                lastSpeed = speed;
                cachedSpeedStr = speed.ToString();
            }
            var course = run.CurrentCourse;
            string trail = course.trail?.name ?? course.label;
            int difficulty = course.trail?.difficulty ?? (course.inPark ? 4 : -1);
            float markWidth = difficulty switch { 3 => 47, >= 0 and <= 4 => 30, _ => 0 };
            float y = bottom - 76;
            float divider = units.metricUnits ? 150 : 142;
            float speedWidth = TextWidth(cachedSpeedStr, 40, heading: true);
            float left = 32 + (divider - 32 - speedWidth - 5 - TextWidth(units.SpeedUnit, 16)) * .5f;
            float nameEnd = divider + 38 + TextWidth(trail, 21);
            Ribbon(32, y, nameEnd + markWidth + 17 - 32, 46);
            Title(left, y - 2, speedWidth + 4, 48, cachedSpeedStr, 40, Color.white);
            Text(left + speedWidth + 5, y + 4, 50, 46, units.SpeedUnit, 16, Amber);
            Stripes(divider, y + 16, 14);
            Text(divider + 38, y, 520, 46, trail, 21, Color.white);
            if (markWidth > 0) TrailMark(nameEnd + 19, y + 23, difficulty);
        }

        void Hint(float center, float y, string value, float alpha = 1)
        {
            float width = TextWidth(value, 18) + 32;
            Ribbon(center - width / 2, y, width, 34, alpha);
            Text(center - width / 2, y, width, 34, value, 18, new Color(1, 1, 1, alpha), TextAnchor.MiddleCenter);
        }

        void Callout(float w, float y, string title, string detail, Color accent, float alpha = 1)
        {
            float width = Mathf.Max(TextWidth(detail, 18), TextWidth(title, 30, heading: true)) + 44;
            float x = (w - width) / 2;
            Ribbon(x, y - 36, width, 72, alpha);
            accent.a = alpha;
            var ink = new Color(1, 1, 1, alpha);
            Title(x, y - 34, width, 38, title, 30, ink, TextAnchor.MiddleCenter);
            Text(x, y + 3, width, 26, detail, 18, accent, TextAnchor.MiddleCenter);
        }

        public void DrawExport(string status)
        {
            if (Event.current.type != EventType.Repaint) return;
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            var matrix = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            Callout(Screen.width / scale, Screen.height / scale - 72, "EXPORTING RUN FILM", status, Amber);
            GUI.matrix = matrix;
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
            Stripes(18, 22, 15);
            Title(57, 9, 226, 39, "PHYSICS LAB", 28, Color.white);

            bool Button(int left, int y, int width, string title, bool active = false, bool enabled = true)
            {
                int id = count++;
                bool hover = new Rect(left, y, width, 30).Contains(pointer);
                var fill = active ? Amber : hover && enabled ? Hairline : Hover;
                Box(left, y, width, 30, fill);
                if (focus == id) Box(left, y + 28, width, 2, Amber);
                Text(left, y, width, 30, title, 15, enabled ? active ? InkDeep : Color.white : Color.gray, TextAnchor.MiddleCenter);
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
                DrawReadout(run, h);
                if (run.State == Phase.Ready && !run.Lab.Open && !run.Diagnostics)
                    Hint(w / 2, 26, "WASD   Ski       M   Trail map       Esc   Controls");

                if (run.State == Phase.Skiing && motor.FreeExplore && motor.Grounded && !motor.Grinding && motor.Preload > .06f && !run.Lab.Open)
                {
                    Hint(w / 2, h - 80, "RELEASE TO JUMP");
                    Box(w / 2 - 91, h - 43, 182, 7, InkDeep);
                    Box(w / 2 - 90, h - 42, 180 * Mathf.Clamp01(motor.Preload), 5, motor.Preload > .85f ? Amber : Ice);
                }

                var tr = run.Tricks;
                if (tr != null && !run.Lab.Open && run.State == Phase.Skiing)
                {
                    if (tr.IsActive && !string.IsNullOrEmpty(tr.LiveTitle))
                    {
                        string sub = tr.ComboCount > 0
                            ? $"+{tr.LivePoints:N0} PTS   •   LINE COMBO ×{tr.ComboCount + 1}"
                            : $"+{tr.LivePoints:N0} PTS";
                        Callout(w, h - 152, tr.LiveTitle, sub, Amber);
                    }
                    else if (tr.BannerTimer > 0f && !string.IsNullOrEmpty(tr.BannerTitle))
                    {
                        string badge = tr.BannerStomped ? $"{tr.BannerBadge}   +{tr.BannerPoints:N0}" : tr.BannerBadge;
                        Callout(w, h - 152, tr.BannerTitle, badge, tr.BannerStomped ? Amber : Ice, Mathf.Clamp01(tr.BannerTimer * 1.8f));
                    }
                }
            }

            if (!menuOpen && run.RecordingMovie)
            {
                Hint(w - 146, 26, $"REC   {run.MovieSeconds:0.0}s     F8   Stop");
            }
            if (!menuOpen && !string.IsNullOrEmpty(toastText) && Time.unscaledTime < toastUntil)
            {
                float alpha = Mathf.Clamp01((toastUntil - Time.unscaledTime) * 2.5f);
                Hint(w / 2, 84, toastText, alpha);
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
                Callout(w, h / 2 - 60, title.ToUpperInvariant(), run.State == Phase.Paused ?
                    "Esc / Start   Resume     R / Y   Reset" : "Space / R / Y   Restart this line", Amber);
            }
            GUI.matrix = saved;
        }
    }
}
