using UnityEngine;
using static Backcountry.SkiRun;

namespace Backcountry
{
    sealed class RunHud
    {
        static readonly Color Ink = new(.025f,.081f,.126f,.89f);
        static readonly Color Ice = new(.54f,.94f,.94f);
        static readonly Color Amber = new(1,.56f,.21f);
        GUIStyle label;

        static void Box(float x,float y,float w,float h,Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(new Rect(x,y,w,h),Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        void Text(float x,float y,float w,float h,string value,int size,Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool bold = true)
        {
            label.normal.textColor = color;
            label.alignment = align;
            label.fontSize = size;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            GUI.Label(new Rect(x,y,w,h),value,label);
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

            GUI.BeginGroup(new Rect(x,28,384,664));
            Box(0,0,384,664,new Color(.018f,.053f,.084f,.96f));
            Box(0,0,384,4,Ice);
            Text(18,13,285,32,"Physics Lab",24,Color.white);

            bool Button(int left, int y, int width, string title, bool active = false, bool enabled = true)
            {
                int id = count++;
                bool hover = new Rect(left,y,width,30).Contains(pointer);
                var fill = active ? Ice : hover && enabled ? new Color(.2f,.39f,.49f) : new Color(.09f,.19f,.25f);
                Box(left,y,width,30,fill);
                if (focus == id) Box(left,y+28,width,2,Amber);
                Text(left,y,width,30,title,13,enabled ? active ? Ink : Color.white : Color.gray,TextAnchor.MiddleCenter);
                if (enabled && hover && click) focus = id;
                return enabled && (hover && click || focus == id && key != null && key.enterKey.wasPressedThisFrame);
            }

            if (Button(294,14,72,"Close")) lab.Open = false;
            for (int i = 0; i < pages.Length; i++)
                if (Button(18+i*59,59,54,pages[i],page == i)) page = i;

            int row = 0;
            void Slider(string name, ref float value, float min, float max, string format = "F2")
            {
                int id = count++;
                int y = 102 + row++ * 30;
                if (!lab.Recording)
                {
                    if (click && new Rect(148,y,149,30).Contains(pointer)) dragging = focus = id;
                    if (dragging == id) value = Mathf.Lerp(min,max,(pointer.x-152)/141);
                    if (focus == id && key != null)
                    {
                        float step = (max - min) / 100;
                        if (key.minusKey.wasPressedThisFrame) value = Mathf.Clamp(value - step,min,max);
                        if (key.equalsKey.wasPressedThisFrame) value = Mathf.Clamp(value + step,min,max);
                    }
                }
                float w = 141 * Mathf.InverseLerp(min,max,value);
                Color color = lab.Recording ? Color.gray : id == focus ? Amber : Ice;
                Text(18,y,131,30,name,14,Color.white);
                Box(152,y+13,141,4,new Color(.2f,.33f,.4f));
                Box(152,y+13,w,4,color);
                Box(148+w,y+7,8,16,color);
                Text(300,y,66,30,value.ToString(format),15,color,TextAnchor.MiddleRight);
            }

            void Snow(ref SkiTuning.Snow snow)
            {
                Slider("Friction",ref snow.friction,0,.12f,"F3");
                Slider("Snow drag",ref snow.speedDrag,0,.02f,"F4");
                Slider("Edge grip / s",ref snow.edgeGrip,0,24);
                Slider("Brake m/s²",ref snow.braking,0,22);
            }

            switch (page)
            {
                case 0:
                    Slider("Edge rate / s",ref t.weightTransfer,1,12);
                    Slider("Sidecut m",ref t.carveRadius,4,25);
                    Slider("Max edge °",ref t.maxEdgeDegrees,0,70);
                    Slider("Lateral limit g",ref t.lateralG,.4f,2.5f);
                    Slider("Recenter / s",ref t.recenter,0,1.5f);
                    break;
                case 1:
                    Slider("Gravity m/s²",ref t.gravity,5,15);
                    Slider("Upright drag",ref t.uprightDrag,.001f,.02f,"F4");
                    Slider("Tuck drag",ref t.tuckDrag,.001f,.02f,"F4");
                    break;
                case 2:
                    Slider("Impulse m/s",ref t.jumpSpeed,0,7);
                    Slider("Air yaw °/s",ref t.airTurnRate,0,90);
                    Slider("Recovery s",ref t.recoverySeconds,.05f,1);
                    break;
                case 3: Snow(ref t.groomed); break;
                case 4: Snow(ref t.powder); break;
                case 5: Snow(ref t.ice); break;
            }

            if (Button(18,258,78,"Save A")) lab.Save(0);
            if (Button(102,258,78,"Load A",false,lab.Saved(0) && !lab.Recording)) lab.Load(0);
            if (Button(204,258,78,"Save B")) lab.Save(1);
            if (Button(288,258,78,"Load B",false,lab.Saved(1) && !lab.Recording)) lab.Load(1);
            if (Button(18,295,162,"Reset to defaults",false,!lab.Recording)) lab.Load(-1);
            if (Button(204,295,162,lab.Recording ? "Stop recording" : "Record ride",lab.Recording))
            {
                if (lab.Recording) lab.StopRecording();
                else lab.StartRecording(run.CourseName);
            }

            Box(18,344,348,1,new Color(.2f,.33f,.4f));
            Text(18,354,348,24,"10 SECOND TRIAL   /   120 HZ",12,Ice);
            bool prev = Button(18,384,42,"<");
            if (Button(324,384,42,">") || prev)
            {
                trial = (Trial)(((int)trial + (prev ? -1 : 1) + trialCount) % trialCount);
                lab.ClearResults();
            }
            Text(60,384,264,30,trial.ToString(),18,Color.white,TextAnchor.MiddleCenter);
            if (Button(18,425,162,"Ride live settings",false,!lab.Recording)) run.Watch(trial);
            if (Button(204,425,162,"Compare A / B",false,lab.Saved(0) && lab.Saved(1) && !lab.Recording))
                lab.Compare(trial,run.LabSnow);

            if (lab.Results == null)
            {
                Text(18,473,350,24,"Ride follows a fixed input sequence.",15,Color.white);
                Text(18,499,350,24,"Save two setups to compare the same line.",14,Ice);
                Text(18,525,350,24,"Recordings lock sliders until you stop.",14,Ice);
                Text(18,551,350,24,"Tab   Select      - / +   Tune      Enter   Apply",14,Ice);
            }
            else
            {
                bool braking = trial == Trial.Braking || trial == Trial.Powder || trial == Trial.Ice || trial == Trial.Skid;
                metrics[2] = braking ? "Brake" : "Width";
                for (int k = 0; k < metrics.Length; k++)
                    Text(45+53*k,468,50,22,metrics[k],14,Ice,TextAnchor.MiddleRight);
                for (int i = 0; i < 2; i++)
                {
                    var r = lab.Results[i];
                    float[] values = { r.atSix,r.final,braking ? r.brakingDistance : r.lateral,r.peakSlip,r.airTime,r.impact };
                    Text(18,494+i*27,25,25,i == 0 ? "A" : "B",15,Amber);
                    for (int k = 0; k < values.Length; k++)
                        Text(45+53*k,494+i*27,50,25,values[k].ToString("F2"),14,Color.white,TextAnchor.MiddleRight);
                }
                Text(18,554,348,23,"Speed in m/s    •    Distance in m    •    Air in s",13,Ice);
            }
            Box(18,592,348,1,new Color(.2f,.33f,.4f));
            Text(18,602,355,24,lab.Status,14,Amber);
            Text(18,628,355,22,"T  Course    [ ]  Start    F3  Data    F4  Rec",14,Color.white);
            GUI.EndGroup();
        }

        public void Draw(SkiRun run)
        {
            if (Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(), wordWrap = false };
            float scale = Mathf.Min(Screen.width/1280f,Screen.height/720f);
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width/scale, h = Screen.height/scale;
            var motor = run.Motor;
            Box(30,28,205,60,Ink);
            Box(30,28,4,60,Amber);
            Text(49,34,170,20,run.StartIndex < 0 ? "B A C K C O U N T R Y" : $"PHYSICS LAB    /    {run.StartIndex+1:00}",12,Ice);
            Text(48,51,180,30,run.CourseName,21,Color.white);
            Box(30,88,205*Mathf.Clamp01(motor.Position.z/Snowfield.Finish),3,Ice);

            frameTime = Mathf.Lerp(frameTime,Time.unscaledDeltaTime,.08f);
            if (run.Diagnostics)
            {
                Box(30,101,262,150,Ink);
                Text(48,110,236,25,$"{motor.Surface}   /   {(motor.Grounded ? "Contact" : "Air")}",16,Ice);
                Text(48,137,236,22,$"{motor.Speed:F1} m/s      {motor.Acceleration:+0.0;-0.0;0} m/s²",15,Color.white);
                Text(48,163,236,22,$"Slope {motor.Slope:F1}°    Friction {motor.Friction:F3}",14,Color.white);
                Text(48,189,236,22,$"Slip {motor.Slip:F1} m/s   Edge {motor.Edge:F2}",14,Color.white);
                Box(30,251,262,30,Ink);
                Text(48,252,238,26,$"Load {motor.Load:F2} g     Left {motor.LeftPressure:P0}",14,Ice);
                Text(48,215,200,22,$"{1/frameTime:F0} FPS    {frameTime*1000:F1} ms",14,Ice);
            }
            if (run.Lab.Recording || run.Replay.HasValue)
            {
                Box(30,288,262,35,Ink);
                Text(48,291,236,28,$"{run.Replay}  {(run.Lab.Recording ? $"REC   {run.Lab.Seconds:F1} s" : "Replay")}",14,Amber);
            }
            if (run.Lab.Open) Panel(run,w-414,scale);

            float x = run.Lab.Open ? 30 : w-196, y = h-121;
            Box(x,y,166,92,Ink);
            Text(x+7,y+1,94,67,Mathf.RoundToInt(motor.Speed*3.6f).ToString(),50,Color.white,TextAnchor.MiddleRight);
            Text(x+110,y+26,55,30,"KM/H",14,Ice);
            for (int i = 0; i < 28; i++)
                Box(x+15+i*5,y+70,3,9,i < motor.Speed ? (i < 22 ? Ice : Amber) : new Color(.26f,.36f,.43f));

            if (run.State == Phase.Ready && !run.Lab.Open)
            {
                const float left = 30;
                Box(left,h-161,520,132,Ink);
                Text(left+18,h-153,485,28,"W  /  RT     Push off and tuck",19,Color.white);
                Text(left+18,h-122,485,22,"A D / Stick   Carve      S / LT   Brake      Space / A   Jump",15,Ice);
                Text(left+18,h-95,485,22,"C / R3   View      R / Y   Reset      Esc / Start   Pause",15,Color.white);
                Text(left+18,h-68,485,22,"T / X   Course      [ ] / D-pad   Start      F2 / Down   Lab",15,Ice);
            }
            else if (run.State != Phase.Skiing && run.State != Phase.Ready)
            {
                string title = run.State == Phase.Paused ? "Paused" :
                    run.State == Phase.Finish ? "Run complete" : "Off the run";
                Box(w/2-165,h/2-123,330,112,Ink);
                Text(w/2-165,h/2-110,330,50,title,32,Color.white,TextAnchor.MiddleCenter);
                Text(w/2-165,h/2-58,330,32,run.State == Phase.Paused ?
                    "Esc / Start   Resume    R / Y   Reset" : "R / Y   Restart this line",16,Ice,TextAnchor.MiddleCenter);
            }
            GUI.matrix = saved;
        }
    }
}
