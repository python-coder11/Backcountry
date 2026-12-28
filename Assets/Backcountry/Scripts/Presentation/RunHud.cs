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

        public void Draw(SkiRun run)
        {
            if (Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset() };
            float scale = Mathf.Min(Screen.width/1280f,Screen.height/720f);
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale,scale,1));
            float w = Screen.width/scale, h = Screen.height/scale;
            var motor = run.Motor;
            Box(30,28,205,60,Ink);
            Box(30,28,4,60,Amber);
            Text(49,34,170,20,"B A C K C O U N T R Y",12,Ice);
            Text(48,51,180,30,"Juniper Ridge",21,Color.white);
            Box(30,88,205*Mathf.Clamp01(motor.Position.z/Snowfield.Finish),3,Ice);

            float x = w-196, y = h-121;
            Box(x,y,166,92,Ink);
            Text(x+7,y+1,94,67,Mathf.RoundToInt(motor.Speed*3.6f).ToString(),50,Color.white,TextAnchor.MiddleRight);
            Text(x+110,y+26,55,30,"KM/H",14,Ice);
            for (int i = 0; i < 28; i++)
                Box(x+15+i*5,y+70,3,9,i < motor.Speed ? (i < 22 ? Ice : Amber) : new Color(.26f,.36f,.43f));

            if (run.State == Phase.Ready)
            {
                Box(30,h-121,470,92,Ink);
                Text(48,h-113,400,28,"W   /   Push off and tuck",19,Color.white);
                Text(48,h-83,432,20,"A   D   Carve      S   Brake      Space   Jump      R   Reset",14,Ice);
                Text(48,h-61,432,21,"Right drag   Look      Scroll   Zoom      Esc   Pause",14,Color.white,TextAnchor.MiddleLeft,false);
            }
            else if (run.State != Phase.Skiing)
            {
                string title = run.State == Phase.Paused ? "Paused" :
                    run.State == Phase.Finish ? "Run complete" : "Off the run";
                Box(w/2-165,h/2-56,330,112,Ink);
                Text(w/2-165,h/2-43,330,50,title,32,Color.white,TextAnchor.MiddleCenter);
                Text(w/2-165,h/2+9,330,32,run.State == Phase.Paused ?
                    "Esc   Resume      R   Reset" : "R   Return to the summit",16,Ice,TextAnchor.MiddleCenter);
            }
            GUI.matrix = saved;
        }
    }
}
