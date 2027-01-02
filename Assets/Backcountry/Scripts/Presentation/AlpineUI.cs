using UnityEngine;

namespace Backcountry
{
    // Both overlays use 1280 × 720 design units and scale with the shorter screen edge.
    abstract class AlpineUI
    {
        protected static readonly Color InkDeep = new(.035f, .086f, .14f, .985f);
        protected static readonly Color Ice = new(.82f, .92f, .97f);
        protected static readonly Color Amber = new(1f, .79f, .29f);
        protected static readonly Color Muted = new(.72f, .81f, .87f);
        protected static readonly Color Hairline = new(.76f, .86f, .91f, .2f);
        protected static readonly Color Hover = new(.63f, .81f, .94f, .11f);
        protected static readonly Color Active = new(.42f, .66f, .84f, .11f);

        GUIStyle body, display;
        GUIStyle Body => body ??= new GUIStyle { font = Resources.Load<Font>("Barlow-SemiBold") };
        GUIStyle Display => display ??= new GUIStyle { font = Resources.Load<Font>("BarlowCondensed-ExtraBoldItalic") };
        readonly GUIContent measured = new();
        Texture2D fade;

        public virtual void Dispose()
        {
            if (fade != null) Object.Destroy(fade);
        }

        protected static void Box(float x, float y, float w, float h, Color color)
        {
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color.linear, 0, 0);
        }

        // A soft edge lets the live mountain show through around the lettering.
        protected void Shade(float x, float y, float w, float h, bool mirror = false, bool centered = false, float vertical = 1, float opacity = .94f)
        {
            if (fade == null)
            {
                const int size = 96;
                fade = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    float u = i / (size - 1f), v = j / (size - 1f);
                    float distance = 2 * Vector2.Distance(new Vector2(u, v), new Vector2(.5f, .5f));
                    var pixel = InkDeep.linear;
                    float t = Mathf.InverseLerp(.42f, 1, distance);
                    pixel.a *= 1 - Mathf.SmoothStep(0, 1, t) * t;
                    fade.SetPixel(i, j, pixel);
                }
                fade.Apply(false, true);
            }
            GUI.color = new Color(1, 1, 1, opacity);
            var uv = centered ? new Rect(0, 0, 1, 1)
                : new Rect(mirror ? 0 : .5f, vertical < 0 ? 0 : .5f, .5f, Mathf.Abs(vertical) * .5f);
            GUI.DrawTextureWithTexCoords(new Rect(x, y, w, h), fade, uv);
            GUI.color = Color.white;
        }

        protected static void Stripes(float x, float y, float height)
        {
            var saved = GUI.matrix;
            var slant = Matrix4x4.identity;
            slant.m01 = -.42f;
            slant.m03 = (y + height) * .42f;
            GUI.matrix *= slant;
            Box(x, y, height * .42f, height, new Color(.99f, .32f, .21f));
            Box(x + height * .55f, y, height * .42f, height, new Color(1, .53f, .17f));
            Box(x + height * 1.1f, y, height * .42f, height, Amber);
            GUI.matrix = saved;
        }

        protected float TextWidth(string value, int size, bool heading = false)
        {
            var style = heading ? Display : Body;
            style.fontSize = size;
            measured.text = value;
            return Mathf.Ceil(style.CalcSize(measured).x);
        }

        protected void Text(float x, float y, float w, float h, string value, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft, bool wrap = false)
        {
            var style = Body;
            style.wordWrap = wrap;
            style.alignment = align;
            style.fontSize = size;
            style.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), value, style);
        }

        protected void Title(float x, float y, float w, float h, string value, int size, Color color,
            TextAnchor align = TextAnchor.MiddleLeft)
        {
            var style = Display;
            style.alignment = align;
            style.fontSize = size;
            style.normal.textColor = color;
            GUI.Label(new Rect(x, y, w, h), value, style);
        }
    }
}
