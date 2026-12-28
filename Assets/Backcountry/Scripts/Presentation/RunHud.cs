using UnityEngine;
using static Backcountry.SkiRun;

namespace Backcountry
{
    sealed class RunHud
    {
        static readonly Color Ink = new(.024f, .052f, .082f, .82f);
        static readonly Color InkDeep = new(.018f, .042f, .068f, .94f);
        static readonly Color Ice = new(.64f, .92f, .96f);
        static readonly Color Amber = new(.96f, .54f, .18f);
        static readonly Color Muted = new(.72f, .79f, .86f);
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
        float frameTime;

        void Panel(SkiRun run, float x, float scale)
        {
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
            void Slider(string name, ref float value, float min, float max, string format = "F2")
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
                Text(300, y, 66, 30, value.ToString(format), 15, color, TextAnchor.MiddleRight);
            }

            void Snow(ref SkiTuning.Snow snow)
            {
                Slider("Friction", ref snow.friction, 0, .12f, "F3");
                Slider("Snow drag", ref snow.speedDrag, 0, .02f, "F4");
                Slider("Edge grip / s", ref snow.edgeGrip, 0, 24);
                Slider("Brake m/s²", ref snow.braking, 0, 22);
            }

            switch (page)
            {
                case 0:
                    Slider("Edge rate / s", ref t.weightTransfer, 1, 12);
                    Slider("Sidecut m", ref t.carveRadius, 4, 25);
                    Slider("Max edge °", ref t.maxEdgeDegrees, 0, 70);
                    Slider("Lateral limit g", ref t.lateralG, .4f, 2.5f);
                    Slider("Recenter / s", ref t.recenter, 0, 1.5f);
                    break;
                case 1:
                    Slider("Gravity m/s²", ref t.gravity, 5, 15);
                    Slider("Upright drag", ref t.uprightDrag, .001f, .02f, "F4");
                    Slider("Tuck drag", ref t.tuckDrag, .001f, .02f, "F4");
                    break;
                case 2:
                    Slider("Impulse m/s", ref t.jumpSpeed, 0, 7);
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
                    float[] values = { r.atSix, r.final, braking ? r.brakingDistance : r.lateral, r.peakSlip, r.airTime, r.impact };
                    Text(18, 494 + i * 27, 25, 25, i == 0 ? "A" : "B", 15, Amber);
                    for (int k = 0; k < values.Length; k++)
                        Text(45 + 53 * k, 494 + i * 27, 50, 25, values[k].ToString("F2"), 14, Color.white, TextAnchor.MiddleRight);
                }
                Text(18, 554, 348, 23, "Speed in m/s    •    Distance in m    •    Air in s", 13, Ice);
            }
            Box(18, 592, 348, 1, new Color(.2f, .33f, .4f));
            Text(18, 602, 355, 24, lab.Status, 14, Amber);
            Text(18, 628, 355, 22, "T  Course    [ ]  Start    F3  Data    F4  Rec", 14, Color.white);
            GUI.EndGroup();
        }

        public void Draw(SkiRun run)
        {
            if (Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(), wordWrap = false };
            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale, h = Screen.height / scale;
            var motor = run.Motor;

            // Minimal alpine location badge
            Box(30, 28, 232, 58, Ink);
            Box(30, 28, 3, 58, Amber);
            string sub = run.StartIndex < 0
                ? $"BACKCOUNTRY  •  {(motor.Mode == TraversalMode.OnFoot ? "FOOT" : motor.Mode == TraversalMode.SkiTouring ? "TOUR" : "SKI")}"
                : $"PHYSICS LAB   /   {run.StartIndex + 1:00}";
            Text(46, 33, 210, 19, sub, 11, Ice);
            Text(46, 50, 210, 28, run.CourseName, 20, Color.white);
            Box(30, 86, 232 * Mathf.Clamp01(motor.Position.z / Snowfield.Finish), 2, Ice);

            frameTime = Mathf.Lerp(frameTime, Time.unscaledDeltaTime, .08f);
            if (run.Diagnostics)
            {
                Box(30, 99, 266, 174, Ink);
                Text(46, 107, 240, 24, $"{motor.Surface}  /  {(motor.Grounded ? motor.Mode.ToString() : "Air")}", 15, Ice);
                Text(46, 133, 240, 22, $"{motor.Speed:F1} m/s      {motor.Acceleration:+0.0;-0.0;0} m/s²", 15, Color.white);
                Text(46, 158, 240, 22, $"Slope {motor.Slope:F1}°    Friction {motor.Friction:F3}", 14, Color.white);
                Text(46, 183, 240, 22, $"Slip {motor.Slip:F1} m/s   Edge {motor.Edge:F2}", 14, Color.white);
                Text(46, 208, 240, 22, $"{1 / frameTime:F0} FPS  {frameTime * 1000:F1} ms   [{run.Quality?.Preset}]", 14, Ice);
                Text(46, 236, 240, 24, $"Load {motor.Load:F2} g     Left {motor.LeftPressure:P0}", 14, Muted);
            }
            if (run.Lab.Recording || run.Replay.HasValue)
            {
                Box(30, 282, 266, 34, Ink);
                Text(46, 285, 240, 28, $"{run.Replay}  {(run.Lab.Recording ? $"REC   {run.Lab.Seconds:F1} s" : "Replay")}", 14, Amber);
            }
            if (run.Lab.Open) Panel(run, w - 414, scale);

            // Clean minimal speed readout
            float x = run.Lab.Open ? 30 : w - 190, y = h - 114;
            Box(x, y, 160, 86, Ink);
            Text(x + 6, y + 1, 90, 62, Mathf.RoundToInt(motor.Speed * 3.6f).ToString(), 48, Color.white, TextAnchor.MiddleRight);
            Text(x + 104, y + 24, 52, 28, "KM/H", 13, Ice);
            for (int i = 0; i < 26; i++)
                Box(x + 15 + i * 5, y + 66, 3, 8, i < motor.Speed ? (i < 21 ? Ice : Amber) : new Color(.22f, .31f, .38f));

            if (run.State == Phase.Ready && !run.Lab.Open)
            {
                const float left = 30;
                Box(left, h - 166, 560, 138, Ink);
                Box(left, h - 166, 3, 138, Ice);
                Text(left + 16, h - 158, 530, 26, "W / RT   Push off, pole & tuck", 17, Color.white);
                Text(left + 16, h - 130, 530, 21, "A D / Stick   Carve     S / LT   Brake / Skid     Space / A   Jump", 14, Ice);
                Text(left + 16, h - 105, 530, 21, "B   Touring Skins     E   Bootpack (On Foot)     1–6   Mountain Spawns", 14, Color.white);
                Text(left + 16, h - 80, 530, 21, "C / R3   View     R / Y   Reset     T   Physics Lab     F2 / F3 / F5   Tools", 13, Muted);
            }
            else if (run.State != Phase.Skiing && run.State != Phase.Ready)
            {
                string title = run.State == Phase.Paused ? "Paused" :
                    run.State == Phase.Finish ? "Run complete" : "Off the run";
                Box(w / 2 - 165, h / 2 - 116, 330, 108, InkDeep);
                Box(w / 2 - 165, h / 2 - 116, 330, 3, Amber);
                Text(w / 2 - 165, h / 2 - 104, 330, 48, title, 30, Color.white, TextAnchor.MiddleCenter);
                Text(w / 2 - 165, h / 2 - 54, 330, 30, run.State == Phase.Paused ?
                    "Esc / Start   Resume    R / Y   Reset" : "R / Y   Restart this line", 15, Ice, TextAnchor.MiddleCenter);
            }
            GUI.matrix = saved;
        }
    }
}
