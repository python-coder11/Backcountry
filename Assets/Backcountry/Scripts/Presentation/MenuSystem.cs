using UnityEngine;
using UnityEngine.InputSystem;
using static Backcountry.SkiRun;

namespace Backcountry
{
    public enum MenuScreen { None, Main, MountainSelect, Settings, Pause }

    /// <summary>
    /// Full player-facing UI presentation for Backcountry v0.4:
    ///  - Live cinematic Main Menu (Continue, Free Ski, Mountain Selection, Settings, Quit)
    ///  - Interactive Mountain Selection with procedurally rendered topographic contour mini-map
    ///  - Tabbed persistent Settings (Graphics, Camera, Audio, Controls)
    ///  - Functional Pause Menu (Resume, Respawn, Mountain Selection, Settings, Main Menu, Quit)
    /// Supports keyboard, mouse, and Xbox-style gamepad navigation cleanly.
    /// </summary>
    sealed class MenuSystem
    {
        static readonly Color RailBg = new(0.025f, 0.048f, 0.078f, 0.80f);
        static readonly Color PanelBg = new(0.022f, 0.042f, 0.070f, 0.88f);
        static readonly Color CardBg = new(0.055f, 0.095f, 0.145f, 0.82f);
        static readonly Color CardHover = new(0.11f, 0.21f, 0.30f, 0.92f);
        static readonly Color CardActive = new(0.08f, 0.20f, 0.31f, 0.96f);
        static readonly Color Ice = new(0.64f, 0.92f, 0.97f);
        static readonly Color Amber = new(0.95f, 0.50f, 0.16f);
        static readonly Color Muted = new(0.68f, 0.76f, 0.84f);
        static readonly Color Hairline = new(0.64f, 0.92f, 0.97f, 0.22f);

        static readonly string[] SpawnDescriptions = {
            "Wide alpine groomer dropping from the sunlit headwall with sweeping Teton vistas.",
            "Open high-alpine glacial cirque filled with untouched wind-drifted powder snow.",
            "Narrow winding blue trail carved straight through dense snow-draped old-growth spruce.",
            "Natural spaced evergreen glades for agile off-piste tree skiing & powder turns.",
            "Rhythmic steep mogul run testing knee absorption, quick edge changes & short turns.",
            "Open valley meadow facing uphill — ideal start for ski touring skins & bootpacking."
        };

        static readonly string[] SpawnTags = {
            "GROOMED  •  ALL-MOUNTAIN",
            "DEEP POWDER  •  CIRQUE BOWL",
            "NARROW TRAIL  •  FORESTED",
            "TREE SKIING  •  OFF-PISTE",
            "MOGULS  •  TECHNICAL",
            "UPHILL TOUR  •  VALLEY FLOOR"
        };

        public MenuScreen ScreenState { get; private set; } = MenuScreen.None;
        MenuScreen returnScreen = MenuScreen.Main;
        int selectedIndex;
        int settingsTab; // 0=Graphics, 1=Camera, 2=Audio, 3=Controls
        int selectedSpawn;
        int draggingSlider = -1;
        float navCooldown;
        Texture2D topoMap;
        GUIStyle label;

        public void Open(MenuScreen screen, MenuScreen backTo = MenuScreen.Main, int currentSpawn = 0)
        {
            ScreenState = screen;
            returnScreen = backTo;
            selectedIndex = 0;
            draggingSlider = -1;
            if (screen == MenuScreen.MountainSelect) selectedSpawn = currentSpawn;
        }

        public void Close()
        {
            ScreenState = MenuScreen.None;
            draggingSlider = -1;
        }

        public void EnsureTopoMap(Snowfield snow)
        {
            if (topoMap != null || snow == null || snow.IsPractice) return;
            const int w = 240, h = 340;
            topoMap = new Texture2D(w, h, TextureFormat.RGB24, false) {
                name = "JuniperTopoMap",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            for (int py = 0; py < h; py++)
            {
                // Top of map = Summit (MinZ), bottom = Valley Base (MaxZ)
                float vz = 1f - py / (float)(h - 1);
                float wz = Mathf.Lerp(snow.MinZ, snow.MaxZ, vz);
                for (int pxI = 0; pxI < w; pxI++)
                {
                    float ux = pxI / (float)(w - 1);
                    float wx = Mathf.Lerp(snow.MinX, snow.MaxX, ux);
                    float elev = snow.Height(wx, wz);
                    Vector3 n = snow.Normal(wx, wz);
                    var zone = snow.ZoneDataAt(wx, wz);

                    // Topographic hillshade from morning sun direction
                    float shade = Mathf.Clamp01(Vector3.Dot(n, new Vector3(0.45f, 0.72f, 0.52f).normalized) * 0.65f + 0.35f);
                    Color c = Color.Lerp(new Color(0.11f, 0.17f, 0.25f), new Color(0.28f, 0.39f, 0.50f), shade);

                    // Tint distinct alpine zones subtly on the topo map
                    if (zone.groomedWeight > 0.35f) c = Color.Lerp(c, new Color(0.58f, 0.85f, 0.94f), 0.55f);
                    else if (zone.forestDensity > 0.28f) c = Color.Lerp(c, new Color(0.12f, 0.26f, 0.24f), 0.52f);
                    else if (zone.zone == MountainZone.PowderBowl) c = Color.Lerp(c, new Color(0.42f, 0.58f, 0.76f), 0.40f);
                    else if (zone.zone == MountainZone.MogulField) c = Color.Lerp(c, new Color(0.56f, 0.44f, 0.34f), 0.40f);
                    else if (zone.rockWeight > 0.35f) c = Color.Lerp(c, new Color(0.18f, 0.19f, 0.22f), 0.60f);

                    // Crisp 25m topographic contour lines!
                    float contour = Mathf.Abs(Mathf.Repeat(elev / 25f + 0.5f, 1f) - 0.5f);
                    if (contour < 0.045f) c = Color.Lerp(c, Ice, 0.30f);

                    px[py * w + pxI] = c;
                }
            }
            topoMap.SetPixels32(px);
            topoMap.Apply(false, true);
        }

        public void Dispose()
        {
            if (topoMap != null) Object.Destroy(topoMap);
            topoMap = null;
        }

        public void Draw(SkiRun run)
        {
            if (ScreenState == MenuScreen.None) return;
            if (Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { padding = new RectOffset(), wordWrap = true };

            float scale = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            var saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = Screen.height / scale;

            var mouse = run.Pointer;
            var kb = run.Keys;
            var pad = Gamepad.current;
            Vector2 pointer = mouse?.position.ReadValue() ?? new Vector2(-999f, -999f);
            pointer = new Vector2(pointer.x / scale, (Screen.height - pointer.y) / scale);
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
            if (mouse == null || !mouse.leftButton.isPressed) draggingSlider = -1;

            // Keyboard & Gamepad vertical/confirm/back navigation
            navCooldown = Mathf.Max(0f, navCooldown - Time.unscaledDeltaTime);
            int navDir = 0;
            bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                        || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            // SkiRun.Update already toggled pause on Escape/Start before this repaint.
            bool cancel = pad != null && pad.buttonEast.wasPressedThisFrame;
            if (ScreenState != MenuScreen.Pause)
                cancel |= (kb != null && kb.escapeKey.wasPressedThisFrame)
                       || (pad != null && pad.startButton.wasPressedThisFrame);
            int horizDir = 0;
            if (navCooldown <= 0f)
            {
                bool up = (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame))
                       || (pad != null && (pad.dpad.up.wasPressedThisFrame || pad.leftStick.y.ReadValue() > 0.65f));
                bool dn = (kb != null && (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame))
                       || (pad != null && (pad.dpad.down.wasPressedThisFrame || pad.leftStick.y.ReadValue() < -0.65f));
                bool lt = (kb != null && (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame))
                       || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftStick.x.ReadValue() < -0.65f));
                bool rt = (kb != null && (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame))
                       || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.leftStick.x.ReadValue() > 0.65f));
                if (up) { navDir = -1; navCooldown = 0.16f; }
                else if (dn) { navDir = 1; navCooldown = 0.16f; }
                if (lt) { horizDir = -1; navCooldown = 0.16f; }
                else if (rt) { horizDir = 1; navCooldown = 0.16f; }
            }

            switch (ScreenState)
            {
                case MenuScreen.Main:
                    DrawMainMenu(run, w, h, pointer, click, navDir, confirm);
                    break;
                case MenuScreen.MountainSelect:
                    DrawMountainSelect(run, w, h, pointer, click, navDir, confirm, cancel);
                    break;
                case MenuScreen.Settings:
                    DrawSettings(run, w, h, pointer, click, horizDir, cancel);
                    break;
                case MenuScreen.Pause:
                    DrawPauseMenu(run, w, h, pointer, click, navDir, confirm, cancel);
                    break;
            }

            GUI.matrix = saved;
        }

        void Box(float x, float y, float w, float h, Color color)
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

        bool NavButton(float x, float y, float w, float h, string title, string subtitle, int index,
            Vector2 pointer, bool click, bool confirm, bool accent = false)
        {
            var r = new Rect(x, y, w, h);
            bool hover = r.Contains(pointer);
            if (hover) selectedIndex = index;
            bool sel = selectedIndex == index;

            Box(x, y, w, h, sel ? (accent ? new Color(0.18f, 0.36f, 0.46f, 0.96f) : CardActive) : CardBg);
            Box(x, y, sel ? 4 : 2, h, sel ? Amber : (accent ? Ice : Hairline));

            if (string.IsNullOrEmpty(subtitle))
            {
                Text(x + 20, y, w - 32, h, title, 18, sel ? Color.white : new Color(0.88f, 0.93f, 0.97f));
            }
            else
            {
                Text(x + 20, y + 6, w - 32, 24, title, 17, Color.white);
                Text(x + 20, y + 29, w - 32, 18, subtitle, 12, sel ? Ice : Muted, TextAnchor.MiddleLeft, bold: false);
            }
            return (hover && click) || (sel && confirm);
        }

        void DrawMainMenu(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, bool confirm)
        {
            // Restrained frosted obsidian left navigation rail letting 72% of the live alpine vista shine!
            const float railW = 360f;
            Box(0, 0, railW, h, RailBg);
            Box(railW, 0, 1, h, Hairline);

            // Title lockup
            Box(38, 66, 36, 3, Amber);
            Text(38, 78, 300, 44, "BACKCOUNTRY", 32, Color.white);
            Text(38, 122, 300, 22, "ALPINE FREERIDE  •  JUNIPER MASSIF", 11, Ice);

            bool hasContinue = run.Settings != null && run.Settings.hasContinueSession;
            int itemCount = hasContinue ? 5 : 4;
            if (navDir != 0) selectedIndex = (selectedIndex + navDir + itemCount) % itemCount;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, itemCount - 1);

            float y = 212f;
            int idx = 0;
            if (hasContinue)
            {
                var sp = TerrainBlueprint.Spawns[Mathf.Clamp(run.Settings.lastSpawnIndex, 0, TerrainBlueprint.Spawns.Length - 1)];
                if (NavButton(38, y, 284, 54, "CONTINUE", $"Resume near {sp.name}", idx++, pointer, click, confirm, accent: true))
                {
                    run.ResumeSavedSession();
                    return;
                }
                y += 66f;
            }

            if (NavButton(38, y, 284, 54, "FREE SKI", "Drop into Juniper Massif", idx++, pointer, click, confirm, accent: !hasContinue))
            {
                run.EnterFreeSki(run.MountainSpawnIndex);
                return;
            }
            y += 66f;

            if (NavButton(38, y, 284, 54, "MOUNTAIN SELECTION", "Choose starting ridge, bowl or glades", idx++, pointer, click, confirm))
            {
                Open(MenuScreen.MountainSelect, MenuScreen.Main, run.MountainSpawnIndex);
                return;
            }
            y += 66f;

            if (NavButton(38, y, 284, 54, "SETTINGS", "Graphics, camera, audio & controls", idx++, pointer, click, confirm))
            {
                Open(MenuScreen.Settings, MenuScreen.Main);
                return;
            }
            y += 66f;

            if (NavButton(38, y, 284, 48, "QUIT GAME", null, idx++, pointer, click, confirm))
            {
                run.QuitGame();
                return;
            }

            // Subtle alpine footer metadata
            Box(38, h - 86, 284, 1, Hairline);
            Text(38, h - 76, 284, 20, "v0.4  •  Clear Winter Morning  •  3,120 m", 12, Muted, TextAnchor.MiddleLeft, bold: false);
            Text(38, h - 52, 284, 22, "↑ ↓ / Stick  Navigate    Enter / A  Select", 11, Ice, TextAnchor.MiddleLeft, bold: false);
        }

        void DrawMountainSelect(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, bool confirm, bool cancel)
        {
            if (cancel) { Open(returnScreen); return; }

            var spawns = TerrainBlueprint.Spawns;
            if (navDir != 0) selectedSpawn = (selectedSpawn + navDir + spawns.Length) % spawns.Length;
            EnsureTopoMap(run.MainSnow);

            // Clean frost-glass container centered with breathing room around live alpine vista
            float px = 64f, py = 44f, pw = w - 128f, ph = h - 88f;
            Box(px, py, pw, ph, PanelBg);
            Box(px, py, pw, 3, Ice);

            Text(px + 32, py + 22, 460, 34, "MOUNTAIN SELECTION", 24, Color.white);
            Text(px + 32, py + 56, 620, 20, "JUNIPER MASSIF  •  OPEN-WORLD ALPINE SLICE (1.04 × 1.72 KM  •  467 M VERTICAL)", 12, Ice);

            // Back button top-right
            var backRect = new Rect(px + pw - 134, py + 24, 102, 34);
            bool backHover = backRect.Contains(pointer);
            Box(backRect.x, backRect.y, backRect.width, backRect.height, backHover ? CardHover : CardBg);
            Text(backRect.x, backRect.y, backRect.width, backRect.height, "BACK", 13, Color.white, TextAnchor.MiddleCenter);
            if (backHover && click) { Open(returnScreen); return; }

            // Left column: 6 interconnected starting areas
            float listX = px + 32f, listY = py + 94f, listW = 500f;
            for (int i = 0; i < spawns.Length; i++)
            {
                var sp = spawns[i];
                float ry = listY + i * 74f;
                var r = new Rect(listX, ry, listW, 66f);
                bool hover = r.Contains(pointer);
                bool sel = selectedSpawn == i;
                if (hover && click) selectedSpawn = i;

                Box(r.x, r.y, r.width, r.height, sel ? CardActive : (hover ? CardHover : CardBg));
                Box(r.x, r.y, sel ? 4 : 2, r.height, sel ? Amber : Hairline);

                float elev = run.MainSnow != null ? 3120f + run.MainSnow.Height(sp.x, sp.z) : 3000f;
                Text(r.x + 18, r.y + 7, 300, 24, $"{i + 1}.  {sp.name}", 16, Color.white);
                Text(r.x + r.width - 115, r.y + 7, 98, 24, $"{Mathf.RoundToInt(elev):N0} M", 13, Ice, TextAnchor.MiddleRight);
                Text(r.x + 18, r.y + 30, 464, 16, SpawnTags[i], 10, Amber);
                Text(r.x + 18, r.y + 46, 464, 16, SpawnDescriptions[i], 11, Muted, TextAnchor.MiddleLeft, bold: false);
            }

            // Right column: Live procedural Topographic Mountain Map with clickable pins!
            float mapBoxX = listX + listW + 32f, mapBoxY = listY, mapBoxW = pw - listW - 96f, mapBoxH = 440f;
            Box(mapBoxX, mapBoxY, mapBoxW, mapBoxH, new Color(0.03f, 0.06f, 0.10f, 0.92f));
            Box(mapBoxX, mapBoxY, mapBoxW, 2, Hairline);

            float mapW = Mathf.Min(mapBoxW - 28f, 290f);
            float mapH = mapBoxH - 58f;
            float mapX = mapBoxX + (mapBoxW - mapW) * 0.5f;
            float mapY = mapBoxY + 34f;
            Text(mapBoxX + 16, mapBoxY + 8, mapBoxW - 32, 20, "TOPOGRAPHIC MAP  •  CLICK PIN TO SELECT DROP", 11, Ice, TextAnchor.MiddleCenter);

            if (topoMap != null) GUI.DrawTexture(new Rect(mapX, mapY, mapW, mapH), topoMap, ScaleMode.StretchToFill);

            if (run.MainSnow != null)
            {
                for (int i = 0; i < spawns.Length; i++)
                {
                    var sp = spawns[i];
                    float u = Mathf.InverseLerp(run.MainSnow.MinX, run.MainSnow.MaxX, sp.x);
                    float v = Mathf.InverseLerp(run.MainSnow.MinZ, run.MainSnow.MaxZ, sp.z);
                    float pinX = mapX + u * mapW;
                    float pinY = mapY + v * mapH;
                    bool sel = selectedSpawn == i;
                    float sz = sel ? 26f : 20f;
                    var pinR = new Rect(pinX - sz * 0.5f, pinY - sz * 0.5f, sz, sz);
                    if (pinR.Contains(pointer) && click) selectedSpawn = i;

                    Box(pinR.x - 2, pinR.y - 2, pinR.width + 4, pinR.height + 4, sel ? Color.white : PanelBg);
                    Box(pinR.x, pinR.y, pinR.width, pinR.height, sel ? Amber : Ice);
                    Text(pinR.x, pinR.y, pinR.width, pinR.height, (i + 1).ToString(), sel ? 13 : 11, PanelBg, TextAnchor.MiddleCenter);
                }
            }

            // Bottom action bar
            float footY = py + ph - 66f;
            Text(listX, footY + 8, 520, 32, "Freely explore every ridge, bowl, glade & trail — switch to Touring (B) or Bootpack (E) anytime.", 12, Muted, TextAnchor.MiddleLeft, bold: false);

            var dropRect = new Rect(px + pw - 260, footY + 2, 228, 44);
            bool dropHover = dropRect.Contains(pointer);
            Box(dropRect.x, dropRect.y, dropRect.width, dropRect.height, dropHover ? Amber : new Color(0.86f, 0.43f, 0.14f, 0.96f));
            Text(dropRect.x, dropRect.y, dropRect.width, dropRect.height, $"DROP IN  —  {spawns[selectedSpawn].name.ToUpper()}", 13, Color.white, TextAnchor.MiddleCenter);
            if ((dropHover && click) || confirm)
            {
                run.EnterFreeSki(selectedSpawn);
            }
        }

        void DrawSettings(SkiRun run, float w, float h, Vector2 pointer, bool click, int horizDir, bool cancel)
        {
            if (cancel) { Open(returnScreen); return; }

            var s = run.Settings;
            float px = 110f, py = 48f, pw = w - 220f, ph = h - 96f;
            Box(px, py, pw, ph, PanelBg);
            Box(px, py, pw, 3, Ice);

            Text(px + 32, py + 22, 340, 34, "SETTINGS", 24, Color.white);

            // Tabs
            string[] tabs = { "GRAPHICS", "CAMERA", "AUDIO", "CONTROLS" };
            for (int t = 0; t < tabs.Length; t++)
            {
                var tr = new Rect(px + 220 + t * 140, py + 24, 130, 32);
                bool hover = tr.Contains(pointer);
                bool active = settingsTab == t;
                Box(tr.x, tr.y, tr.width, tr.height, active ? Ice : (hover ? CardHover : CardBg));
                Text(tr.x, tr.y, tr.width, tr.height, tabs[t], 12, active ? PanelBg : Color.white, TextAnchor.MiddleCenter);
                if (hover && click) settingsTab = t;
            }
            if (horizDir != 0) settingsTab = (settingsTab + horizDir + tabs.Length) % tabs.Length;

            // Done button
            var doneR = new Rect(px + pw - 134, py + 24, 102, 32);
            bool doneH = doneR.Contains(pointer);
            Box(doneR.x, doneR.y, doneR.width, doneR.height, doneH ? Amber : CardBg);
            Text(doneR.x, doneR.y, doneR.width, doneR.height, "DONE", 13, Color.white, TextAnchor.MiddleCenter);
            if (doneH && click) { Open(returnScreen); return; }

            Box(px + 32, py + 72, pw - 64, 1, Hairline);

            float rx = px + 44f, ry = py + 84f, rw = pw - 88f;
            float rowPitch = settingsTab == 0 ? 41f : 48f;
            float rowH = settingsTab == 0 ? 35f : 40f;
            int row = 0;
            bool changed = false, resChanged = false;

            void CycleRow(string name, string valueText, System.Action<int> step)
            {
                float y = ry + row++ * rowPitch;
                Box(rx, y, rw, rowH, new Color(0.05f, 0.09f, 0.14f, 0.62f));
                Text(rx + 18, y, 390, rowH, name, 14, Color.white);
                var prevR = new Rect(rx + rw - 246, y + (rowH - 26f) * 0.5f, 36, 26);
                var nextR = new Rect(rx + rw - 46, y + (rowH - 26f) * 0.5f, 36, 26);
                bool phv = prevR.Contains(pointer), nhv = nextR.Contains(pointer);
                Box(prevR.x, prevR.y, prevR.width, prevR.height, phv ? CardActive : CardBg);
                Box(nextR.x, nextR.y, nextR.width, nextR.height, nhv ? CardActive : CardBg);
                Text(prevR.x, prevR.y, prevR.width, prevR.height, "<", 14, Ice, TextAnchor.MiddleCenter);
                Text(nextR.x, nextR.y, nextR.width, nextR.height, ">", 14, Ice, TextAnchor.MiddleCenter);
                Text(rx + rw - 208, y, 160, rowH, valueText, 13, Ice, TextAnchor.MiddleCenter);
                if (phv && click) { step(-1); changed = true; }
                if (nhv && click) { step(1); changed = true; }
            }

            void SliderRow(int id, string name, ref float val, float min, float max, string fmt, float mult = 1f, string suffix = "")
            {
                float y = ry + row++ * rowPitch;
                Box(rx, y, rw, rowH, new Color(0.05f, 0.09f, 0.14f, 0.62f));
                Text(rx + 18, y, 320, rowH, name, 14, Color.white);
                float trackX = rx + rw - 320f, trackW = 210f;
                var hit = new Rect(trackX - 6, y, trackW + 12, rowH);
                if (click && hit.Contains(pointer)) draggingSlider = id;
                if (draggingSlider == id)
                {
                    float nv = Mathf.Lerp(min, max, Mathf.Clamp01((pointer.x - trackX) / trackW));
                    if (!Mathf.Approximately(nv, val)) { val = nv; changed = true; }
                }
                float fill = trackW * Mathf.InverseLerp(min, max, val);
                Box(trackX, y + rowH * 0.5f - 2f, trackW, 4, new Color(0.20f, 0.30f, 0.40f));
                Box(trackX, y + rowH * 0.5f - 2f, fill, 4, Ice);
                Box(trackX + fill - 5, y + rowH * 0.5f - 8f, 10, 16, draggingSlider == id ? Amber : Ice);
                Text(rx + rw - 96, y, 82, rowH, (val * mult).ToString(fmt) + suffix, 13, Ice, TextAnchor.MiddleRight);
            }

            if (settingsTab == 0) // GRAPHICS
            {
                CycleRow("Display Mode", ((DisplayModeChoice)s.displayMode).ToString(), d => { s.displayMode = (s.displayMode + d + 3) % 3; resChanged = true; });
                CycleRow($"Resolution  ·  {Screen.width} × {Screen.height}", s.ResolutionLabel(), d => { s.resolutionIndex = (s.resolutionIndex + d + GameSettings.Resolutions.Length) % GameSettings.Resolutions.Length; resChanged = true; });
                CycleRow("Quality Preset", ((GraphicsPreset)s.preset).ToString(), d => { s.ApplyPreset((GraphicsPreset)((s.preset + d + 5) % 5)); });
                CycleRow("Target Frame Rate", s.TargetFpsLabel(), d => {
                    int idx = System.Array.IndexOf(GameSettings.TargetFrameRates, s.targetFrameRate);
                    if (idx < 0) idx = 1;
                    s.targetFrameRate = GameSettings.TargetFrameRates[(idx + d + GameSettings.TargetFrameRates.Length) % GameSettings.TargetFrameRates.Length];
                });
                CycleRow("Adaptive Graphics", s.adaptiveGraphics ? "On" : "Off", _ => { s.adaptiveGraphics = !s.adaptiveGraphics; });
                SliderRow(1, "Render Scale", ref s.renderScale, 0.65f, 1.20f, "F0", 100f, "%");
                SliderRow(2, "Shadow Distance", ref s.shadowDistance, 95f, 280f, "F0", 1f, " m");
                SliderRow(3, "Vegetation Distance", ref s.vegetationLodBias, 0.55f, 1.35f, "F0", 100f, "%");
                SliderRow(4, "Atmospheric Effects", ref s.atmosphericEffects, 0f, 1.25f, "F0", 100f, "%");
                CycleRow("Ambient Occlusion (SSAO)", s.ssaoEnabled ? "On" : "Off", _ => { s.ssaoEnabled = !s.ssaoEnabled; });
                CycleRow("Anti-Aliasing", ((AntiAliasingChoice)s.antiAliasing).ToString(), d => { s.antiAliasing = (s.antiAliasing + d + 4) % 4; });
                CycleRow("Motion Blur", ((MotionBlurChoice)s.motionBlur).ToString(), d => { s.motionBlur = (s.motionBlur + d + 4) % 4; });
            }
            else if (settingsTab == 1) // CAMERA
            {
                CycleRow("Primary Perspective", s.defaultFirstPerson ? "First-Person" : "Third-Person", _ => { s.defaultFirstPerson = !s.defaultFirstPerson; run.ApplyPerspective(s.defaultFirstPerson); });
                SliderRow(10, "Field of View", ref s.baseFov, 64f, 92f, "F0", 1f, "°");
                CycleRow("Dynamic Speed FOV", s.dynamicFov ? "On" : "Off", _ => { s.dynamicFov = !s.dynamicFov; });
                SliderRow(11, "Camera Movement & Banking", ref s.cameraMovement, 0f, 1f, "F0", 100f, "%");
                CycleRow("Hide Gameplay HUD (H)", s.hideHud ? "Hidden" : "Visible", _ => { s.hideHud = !s.hideHud; });
            }
            else if (settingsTab == 2) // AUDIO
            {
                SliderRow(20, "Master Volume", ref s.masterVolume, 0f, 1f, "F0", 100f, "%");
                SliderRow(21, "Alpine Wind & Forest Ambience", ref s.windVolume, 0f, 1f, "F0", 100f, "%");
                SliderRow(22, "Ski Contact, Carving & Foley", ref s.skiFoleyVolume, 0f, 1f, "F0", 100f, "%");
            }
            else // CONTROLS
            {
                SliderRow(30, "Steering Sensitivity", ref s.steeringSensitivity, 0.4f, 1.8f, "F2");
                SliderRow(31, "Free-Look Sensitivity", ref s.lookSensitivity, 0.4f, 2.0f, "F2");
                CycleRow("Invert Vertical Look", s.invertLookY ? "Inverted" : "Normal", _ => { s.invertLookY = !s.invertLookY; });

                CycleRow("Landing tolerance", s.assistLandings ? "Assisted" : "Manual", _ => s.assistLandings = !s.assistLandings);
                CycleRow("Pivot / Grab", s.swapTrickButtons ? "Q / Shift   RB / LB" : "Shift / Q   LB / RB", _ => s.swapTrickButtons = !s.swapTrickButtons);
                string pivot = s.swapTrickButtons ? "Q / RB" : "Shift / LB";
                string grab = s.swapTrickButtons ? "Shift / LB" : "Q / RB";
                float refY = ry + row * 48f + 12f;
                Box(rx, refY, rw, 230, new Color(0.04f, 0.075f, 0.12f, 0.72f));
                Text(rx + 18, refY + 10, rw - 36, 22, "CONTROLS REFERENCE  (KEYBOARD / MOUSE  &  GAMEPAD)", 12, Amber);
                string[] leftLines = {
                    "W / RT              Push off, pole, tuck & climb",
                    "A D / Left Stick    Carve, pivot & steer",
                    "S / LT              Brake, skid & tight turns",
                    "Space / A           Jump & backcountry jump turn",
                    "Right Drag / R-Stick Free-look",
                    "T / X   Practice with free ski controls"
                };
                string[] rightLines = {
                    $"{pivot}    Load, spin + tap W/S or RT/LT to flip",
                    $"{grab}    Air grab • S + steer to sidestep",
                    "B / B   Tour     E / L3   Bootpack",
                    "C / R3              Switch First-Person / Third-Person",
                    "H / Esc             Hide HUD  /  Pause Menu",
                    "1–6 / R / F2 / F3   Spawns / Respawn / Lab / Diagnostics"
                };
                for (int i = 0; i < rightLines.Length; i++)
                {
                    Text(rx + 18, refY + 42 + i * 28, rw * 0.48f, 28, leftLines[i], 13, Color.white, TextAnchor.MiddleLeft, bold: false);
                    Text(rx + rw * 0.50f, refY + 42 + i * 28, rw * 0.48f, 28, rightLines[i], 13, Ice, TextAnchor.MiddleLeft, bold: false);
                }
            }

            if (changed)
            {
                run.Quality?.ApplyCurrent(resChanged, run.IsAutomated);
                run.ApplyAudioSettings();
            }
        }

        void DrawPauseMenu(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, bool confirm, bool cancel)
        {
            if (cancel) { run.ResumePlay(); return; }

            const float bw = 340f, bh = 426f;
            float bx = (w - bw) * 0.5f, by = (h - bh) * 0.5f;
            Box(bx, by, bw, bh, PanelBg);
            Box(bx, by, bw, 3, Amber);

            Text(bx, by + 18, bw, 34, "PAUSED", 24, Color.white, TextAnchor.MiddleCenter);
            Text(bx, by + 50, bw, 20, $"{run.CourseName.ToUpper()}  •  {Mathf.RoundToInt(3120f + run.Motor.Position.y):N0} M", 11, Ice, TextAnchor.MiddleCenter);

            const int count = 6;
            if (navDir != 0) selectedIndex = (selectedIndex + navDir + count) % count;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, count - 1);

            float y = by + 84f;
            if (NavButton(bx + 28, y, bw - 56, 46, "RESUME", null, 0, pointer, click, confirm, accent: true)) { run.ResumePlay(); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "RESPAWN / RESTART", null, 1, pointer, click, confirm)) { run.Restart(); run.ResumePlay(); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "MOUNTAIN SELECTION", null, 2, pointer, click, confirm)) { Open(MenuScreen.MountainSelect, MenuScreen.Pause, run.MountainSpawnIndex); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "SETTINGS", null, 3, pointer, click, confirm)) { Open(MenuScreen.Settings, MenuScreen.Pause); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "MAIN MENU", null, 4, pointer, click, confirm)) { run.OpenMainMenu(); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 44, "QUIT GAME", null, 5, pointer, click, confirm)) { run.QuitGame(); return; }
        }
    }
}
