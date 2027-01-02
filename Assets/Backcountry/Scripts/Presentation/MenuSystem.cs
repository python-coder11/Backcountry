using UnityEngine;
using UnityEngine.InputSystem;
using static Backcountry.SkiRun;

namespace Backcountry
{
    public enum MenuScreen { None, Main, MountainSelect, Settings, Pause, Movie }

    /// <summary>
    /// Player-facing menus for Backcountry:
    ///  - Live cinematic Main Menu (Continue, Free Ski, Mountain Selection, Settings, Quit)
    ///  - Interactive Mountain Selection with procedurally rendered topographic contour mini-map
    ///  - Tabbed persistent Settings (Graphics, Camera, Audio, Controls)
    ///  - Functional Pause Menu (Resume, Respawn, Mountain Selection, Settings, Main Menu, Quit)
    /// Supports keyboard, mouse, and Xbox-style gamepad navigation cleanly.
    /// </summary>
    sealed class MenuSystem : AlpineUI
    {
        public MenuScreen ScreenState { get; private set; } = MenuScreen.None;
        MenuScreen returnScreen = MenuScreen.Main;
        int selectedIndex;
        Vector2 previousPointer;
        bool pointerMoved;
        float openedAt;
        bool confirmDiscard;
        int settingsTab; // 0=Graphics, 1=Camera, 2=Audio, 3=Controls
        int settingsRow;
        int selectedSpawn;
        int spawnPage;
        float mapZoom = 1f;
        Vector2 mapPan = Vector2.zero; // normalized [-0.5..0.5]
        bool draggingMap;
        Vector2 lastMapPointer;
        int draggingSlider = -1;
        float navCooldown;
        Texture2D fallbackTopoMap;

        public void Open(MenuScreen screen, MenuScreen backTo = MenuScreen.Main, int currentSpawn = 0)
        {
            openedAt = Time.unscaledTime;
            confirmDiscard = false;
            ScreenState = screen;
            returnScreen = backTo;
            selectedIndex = 0;
            settingsRow = 0;
            draggingSlider = -1;
            draggingMap = false;
            if (screen == MenuScreen.MountainSelect)
            {
                selectedSpawn = Mathf.Clamp(currentSpawn, 0, TerrainBlueprint.Spawns.Length - 1);
                spawnPage = selectedSpawn / 7;
            }
        }

        public void Close()
        {
            ScreenState = MenuScreen.None;
            draggingSlider = -1;
            draggingMap = false;
        }

        Texture2D GetTopoMap(SkiRun run)
        {
            if (run.visuals != null && run.visuals.worldTopoMap != null)
                return run.visuals.worldTopoMap;
            EnsureFallbackTopoMap(run.MainSnow);
            return fallbackTopoMap;
        }

        void EnsureFallbackTopoMap(Snowfield snow)
        {
            if (fallbackTopoMap != null || snow == null || snow.IsPractice) return;
            const int w = 256, h = 256;
            fallbackTopoMap = new Texture2D(w, h, TextureFormat.RGB24, false) {
                name = "WorldFallbackTopoMap",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[w * h];
            for (int py = 0; py < h; py++)
            {
                float vz = 1f - py / (float)(h - 1);
                float wz = Mathf.Lerp(snow.MinZ, snow.MaxZ, vz);
                for (int pxI = 0; pxI < w; pxI++)
                {
                    float ux = pxI / (float)(w - 1);
                    float wx = Mathf.Lerp(snow.MinX, snow.MaxX, ux);
                    float elev = snow.Height(wx, wz);
                    Vector3 n = snow.Normal(wx, wz);
                    var zone = snow.ZoneDataAt(wx, wz);

                    float shade = Mathf.Clamp01(Vector3.Dot(n, new Vector3(0.45f, 0.72f, 0.52f).normalized) * 0.65f + 0.35f);
                    Color c = Color.Lerp(new Color(0.11f, 0.17f, 0.25f), new Color(0.28f, 0.39f, 0.50f), shade);
                    if (zone.groomedWeight > 0.35f) c = Color.Lerp(c, new Color(0.58f, 0.85f, 0.94f), 0.55f);
                    else if (zone.forestDensity > 0.28f) c = Color.Lerp(c, new Color(0.12f, 0.26f, 0.24f), 0.52f);
                    else if (zone.rockWeight > 0.35f) c = Color.Lerp(c, new Color(0.18f, 0.19f, 0.22f), 0.60f);

                    float contour = Mathf.Abs(Mathf.Repeat(elev / 50f + 0.5f, 1f) - 0.5f);
                    if (contour < 0.045f) c = Color.Lerp(c, Ice, 0.30f);
                    px[py * w + pxI] = c;
                }
            }
            fallbackTopoMap.SetPixels32(px);
            fallbackTopoMap.Apply(false, true);
        }

        public override void Dispose()
        {
            base.Dispose();
            if (fallbackTopoMap != null) Object.Destroy(fallbackTopoMap);
            fallbackTopoMap = null;
        }

        public void Draw(SkiRun run)
        {
            if (ScreenState == MenuScreen.None) return;
            if (Event.current.type != EventType.Repaint) return;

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

            int tabDir = 0;
            if ((kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame))
                tabDir = -1;
            else if ((kb != null && (kb.eKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                  || (pad != null && pad.rightShoulder.wasPressedThisFrame))
                tabDir = 1;

            pointerMoved = pointer != previousPointer && navDir == 0;
            previousPointer = pointer;
            switch (ScreenState)
            {
                case MenuScreen.Main:
                    DrawMainMenu(run, w, h, pointer, click, navDir, confirm);
                    break;
                case MenuScreen.MountainSelect:
                    DrawMountainSelect(run, w, h, pointer, click, navDir, horizDir != 0 ? horizDir : tabDir, confirm, cancel);
                    break;
                case MenuScreen.Settings:
                    DrawSettings(run, w, h, pointer, click, navDir, horizDir, tabDir, confirm, cancel);
                    break;
                case MenuScreen.Movie:
                    DrawMovie(run, w, h, pointer, click, navDir, confirm, cancel);
                    break;
                case MenuScreen.Pause:
                    DrawPauseMenu(run, w, h, pointer, click, navDir, confirm, cancel);
                    break;
            }

            GUI.matrix = saved;
        }

        void Backdrop(float w, float h, bool full)
        {
            if (full) Box(0, 0, w, h, new Color(.035f, .09f, .16f, .987f));
            else Shade(0, 0, 940, h, vertical: .1f, opacity: 1);
        }

        void Header(float x, float y, string name)
        {
            Stripes(x, y + 19, 22);
            Title(x + 55, y, 440, 56, name, 46, Color.white);
        }

        void Tab(Rect rect, string title, bool active, bool hover)
        {
            Text(rect.x, rect.y, rect.width, rect.height, title, 16, active ? Amber : hover ? Color.white : Muted, TextAnchor.MiddleCenter);
            if (active || hover) Box(rect.x, rect.yMax + 2, rect.width, active ? 3 : 1, active ? Amber : Ice);
        }

        bool NavButton(float x, float y, float w, float h, string title, string subtitle, int index,
            Vector2 pointer, bool click, bool confirm)
        {
            bool hover = new Rect(x, y, w, h).Contains(pointer);
            if (hover && (pointerMoved || click)) selectedIndex = index;
            bool sel = selectedIndex == index;
            float shift = Mathf.SmoothStep(12, 0, (Time.unscaledTime - openedAt) * 6);
            float left = x + 42 + shift;
            if (sel) Stripes(x + shift, y + (h - 15) / 2, 15);
            if (string.IsNullOrEmpty(subtitle))
                Title(left, y, w - 42, h, title, h >= 60 ? 40 : 32, sel ? Amber : Color.white);
            else
            {
                Title(left, y, w - 42, h - 19, title, h >= 60 ? 40 : 31, sel ? Amber : Color.white);
                Text(left + 2, y + h - 21, w - 44, 21, subtitle, 16, Ice);
            }
            return (hover && click) || (sel && confirm);
        }

        void DrawMainMenu(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, bool confirm)
        {
            Backdrop(w, h, false);
            float top = (h - 720) * .5f;
            Stripes(67, top + 72, 19);
            Text(119, top + 68, 410, 26, "JUNIPER–CASCADE RANGE", 18, Ice);
            Title(56, top + 85, 680, 122, "BACKCOUNTRY", 108, Color.white);

            bool hasContinue = run.Settings != null && run.Settings.hasContinueSession;
            int itemCount = hasContinue ? 5 : 4;
            if (navDir != 0) selectedIndex = (selectedIndex + navDir + itemCount) % itemCount;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, itemCount - 1);

            float y = top + 245;
            int idx = 0;
            if (hasContinue)
            {
                var sp = TerrainBlueprint.Spawns[Mathf.Clamp(run.Settings.lastSpawnIndex, 0, TerrainBlueprint.Spawns.Length - 1)];
                if (NavButton(65, y, 470, 64, "CONTINUE", $"Resume near {sp.name}", idx++, pointer, click, confirm))
                {
                    run.ResumeSavedSession();
                    return;
                }
                y += 64f;
            }

            if (NavButton(65, y, 470, 64, "FREE SKI", null, idx++, pointer, click, confirm))
            {
                run.EnterFreeSki(run.MountainSpawnIndex);
                return;
            }
            y += 64f;

            if (NavButton(65, y, 470, 64, "TRAIL MAP", null, idx++, pointer, click, confirm))
            {
                Open(MenuScreen.MountainSelect, MenuScreen.Main, run.MountainSpawnIndex);
                return;
            }
            y += 64f;

            if (NavButton(65, y, 470, 64, "SETTINGS", null, idx++, pointer, click, confirm))
            {
                Open(MenuScreen.Settings, MenuScreen.Main);
                return;
            }
            y += 64f;

            if (NavButton(65, y, 470, 64, "QUIT GAME", null, idx++, pointer, click, confirm))
            {
                run.QuitGame();
                return;
            }

            Text(68, h - 74, 540, 32, "W / S  or  Stick     Navigate          Enter  or  A     Select", 16, Ice);
        }

        void DrawMountainSelect(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, int pageDir, bool confirm, bool cancel)
        {
            if (cancel)
            {
                if (returnScreen == MenuScreen.None) run.ResumePlay();
                else Open(returnScreen);
                return;
            }

            var units = run.Settings;
            var spawns = TerrainBlueprint.Spawns;
            if (pageDir != 0)
            {
                spawnPage = (spawnPage + pageDir + 3) % 3;
                selectedSpawn = Mathf.Clamp(spawnPage * 7, 0, spawns.Length - 1);
            }
            if (navDir != 0)
            {
                selectedSpawn = (selectedSpawn + navDir + spawns.Length) % spawns.Length;
                spawnPage = selectedSpawn / 7;
            }
            var mapTex = GetTopoMap(run);

            float px = (w - 1180) / 2, py = (h - 660) / 2, pw = 1180, ph = 660;
            Backdrop(w, h, true);
            Header(px, py, "TRAIL MAP");
            Text(px + 277, py + 5, 480, 48, $"Juniper–Cascade   /   {units.MapSize}   /   60 runs", 17, Ice);

            var backRect = new Rect(px + pw - 118, py + 7, 118, 42);
            bool backHover = backRect.Contains(pointer);
            Text(backRect.x, backRect.y, 118, 42, "Esc   Back", 18, backHover ? Amber : Ice, TextAnchor.MiddleRight);
            if (backHover && click)
            {
                if (returnScreen == MenuScreen.None) run.ResumePlay();
                else Open(returnScreen);
                return;
            }

            float listX = px, listY = py + 72, listW = 548;
            string[] pageTitles = { "JUNIPER", "PEAKS & PARKS", "BACK VALLEYS" };
            for (int p = 0; p < pageTitles.Length; p++)
            {
                var tr = new Rect(listX + p * 184, listY, 180, 34);
                bool hv = tr.Contains(pointer);
                bool active = spawnPage == p;
                Tab(tr, pageTitles[p], active, hv);
                if (hv && click)
                {
                    spawnPage = p;
                    if (selectedSpawn / 7 != p) selectedSpawn = p * 7;
                }
            }

            float cardsY = listY + 48;
            int startIdx = spawnPage * 7;
            int endIdx = Mathf.Min(spawns.Length, startIdx + 7);
            for (int i = startIdx; i < endIdx; i++)
            {
                var sp = spawns[i];
                float ry = cardsY + (i - startIdx) * 56;
                var r = new Rect(listX, ry, listW, 56);
                bool hover = r.Contains(pointer);
                if (hover && click) selectedSpawn = i;
                bool sel = selectedSpawn == i;
                if (hover || sel) Box(r.x, ry, listW, 56, sel ? Active : Hover);
                Box(r.x, ry + 55, listW, 1, Hairline);
                Text(r.x + 12, ry, 40, 56, (i + 1).ToString("00"), 18, sel ? Amber : Muted);
                Text(r.x + 56, ry + 3, 350, 27, sp.name, 21, sel ? Amber : Color.white);
                float elev = run.MainSnow != null ? WorldData.ElevDatum + run.MainSnow.Height(sp.x, sp.z) : 3000f;
                Text(r.xMax - 135, ry, 121, 56, $"{units.Length(elev):N0} {units.ElevationUnit}", 17, Ice, TextAnchor.MiddleRight);
                string tag = sp.descentMeters > 0
                    ? $"{sp.tag}  •  {units.Distance(sp.descentMeters):F1} {units.DistanceUnit} DESCENT"
                    : sp.tag;
                Text(r.x + 56, ry + 29, 420, 21, tag, 14, Muted);
            }

            float mapBoxX = px + 600, mapBoxY = listY, mapBoxW = 580;
            Text(mapBoxX, mapBoxY, 390, 34, $"{mapZoom:F1}×    Scroll to zoom    /    Drag to pan", 16, Ice);
            var zOutR = new Rect(mapBoxX + 420, mapBoxY, 48, 34);
            var zInR = new Rect(mapBoxX + 474, mapBoxY, 48, 34);
            var zRstR = new Rect(mapBoxX + 528, mapBoxY, 52, 34);
            Tab(zOutR, "−", false, zOutR.Contains(pointer));
            Tab(zInR, "+", false, zInR.Contains(pointer));
            Tab(zRstR, "1×", false, zRstR.Contains(pointer));
            if (zOutR.Contains(pointer) && click) mapZoom = Mathf.Clamp(mapZoom - 0.5f, 1f, 3.5f);
            if (zInR.Contains(pointer) && click) mapZoom = Mathf.Clamp(mapZoom + 0.5f, 1f, 3.5f);
            if (zRstR.Contains(pointer) && click) { mapZoom = 1f; mapPan = Vector2.zero; }

            const float mapSide = 516;
            float mapX = mapBoxX + (mapBoxW - mapSide) * .5f, mapY = mapBoxY + 44;
            var mapRect = new Rect(mapX, mapY, mapSide, mapSide);

            // Mouse wheel zoom & drag pan inside map viewport
            var mouse = run.Pointer;
            if (mapRect.Contains(pointer) && mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f)
                    mapZoom = Mathf.Clamp(mapZoom + Mathf.Sign(wheel) * 0.25f, 1f, 3.5f);
                if (click) { draggingMap = true; lastMapPointer = pointer; }
            }
            if (mouse == null || !mouse.leftButton.isPressed) draggingMap = false;
            if (draggingMap && mapZoom > 1.01f)
            {
                Vector2 d = (pointer - lastMapPointer) / (mapSide * mapZoom);
                mapPan.x -= d.x;
                mapPan.y += d.y; // Unity texture V=0 is bottom
                lastMapPointer = pointer;
            }
            float halfSpan = 0.5f / mapZoom;
            mapPan.x = Mathf.Clamp(mapPan.x, -(0.5f - halfSpan), 0.5f - halfSpan);
            mapPan.y = Mathf.Clamp(mapPan.y, -(0.5f - halfSpan), 0.5f - halfSpan);

            // UV window on 1024x1024 map texture (row 0 = north summits -> texture V=1 in Unity!)
            float uvX0 = 0.5f + mapPan.x - halfSpan;
            float uvY0 = 0.5f + mapPan.y - halfSpan;
            float uvSize = 1f / mapZoom;
            if (mapTex != null)
                GUI.DrawTextureWithTexCoords(mapRect, mapTex, new Rect(uvX0, uvY0, uvSize, uvSize));

            // Project world (x, z) -> zoomed map screen coords
            bool ProjectPin(float wx, float wz, out float sx, out float sy)
            {
                float u = Mathf.InverseLerp(run.MainSnow.MinX, run.MainSnow.MaxX, wx);
                float vNorthTop = Mathf.InverseLerp(run.MainSnow.MinZ, run.MainSnow.MaxZ, wz);
                float texV = 1f - vNorthTop; // Unity UV V=1 is top (MinZ)
                float nu = (u - uvX0) / uvSize;
                float nv = 1f - (texV - uvY0) / uvSize;
                sx = mapX + nu * mapSide;
                sy = mapY + nv * mapSide;
                return nu >= 0.01f && nu <= 0.99f && nv >= 0.01f && nv <= 0.99f;
            }

            if (run.MainSnow != null)
            {
                // Gentle zoom-attenuated de-overlapping offset for the 5 tightly clustered classic Juniper Ridge pins at 1x zoom
                float clusterSpread = Mathf.Clamp01((2.0f - mapZoom) / 1.0f);
                Vector2[] pinNudge = {
                    new(0f, -16f),  // 1 Juniper Ridge
                    new(-17f, -4f), // 2 West Cirque Bowl
                    new(15f, 8f),   // 3 Timberline Cut
                    new(19f, -9f),  // 4 Spruce Glades
                    new(-10f, 15f), // 5 Bumps Alley
                };

                for (int i = 0; i < spawns.Length; i++)
                {
                    var sp = spawns[i];
                    if (!ProjectPin(sp.x, sp.z, out float pinX, out float pinY)) continue;
                    if (i < pinNudge.Length)
                    {
                        pinX += pinNudge[i].x * clusterSpread;
                        pinY += pinNudge[i].y * clusterSpread;
                    }
                    // Offset backside starts from the frontside pins sharing their summit.
                    if (i == 14) { pinX -= 12 * clusterSpread; pinY -= 12 * clusterSpread; }
                    if (i == 16) pinX -= 16 * clusterSpread;
                    if (i == 18) pinY -= 15 * clusterSpread;
                    bool sel = selectedSpawn == i;
                    float sz = sel ? 26f : 18f;
                    var pinR = new Rect(pinX - sz * 0.5f, pinY - sz * 0.5f, sz, sz);
                    if (pinR.Contains(pointer) && click)
                    {
                        selectedSpawn = i;
                        spawnPage = i / 7;
                        draggingMap = false;
                    }

                    Box(pinR.x - 1.5f, pinR.y - 1.5f, pinR.width + 3f, pinR.height + 3f, sel ? Color.white : InkDeep);
                    Box(pinR.x, pinR.y, pinR.width, pinR.height, sel ? Amber : Ice);
                    Text(pinR.x, pinR.y, pinR.width, pinR.height, (i + 1).ToString(), sel ? 16 : 12, InkDeep, TextAnchor.MiddleCenter);
                }

                // Live player position marker when opened mid-run!
                if (run.Motor != null && run.State != Phase.Menu
                    && ProjectPin(run.Motor.Position.x, run.Motor.Position.z, out float pxS, out float pyS))
                {
                    Box(pxS - 6, pyS - 6, 12, 12, Color.white);
                    Box(pxS - 4, pyS - 4, 8, 8, new Color(0.22f, 0.95f, 0.45f, 1f));
                }
            }

            float legendY = mapY + mapSide + 6;
            Text(mapX, legendY, 90, 22, "●  Easy", 16, new Color(.5f, .96f, .66f));
            Text(mapX + 86, legendY, 145, 22, "■  Intermediate", 16, new Color(.48f, .8f, 1));
            Text(mapX + 236, legendY, 100, 22, "◆  Expert", 16, Color.white);
            Text(mapX + 348, legendY, 82, 22, "★  Park", 16, Ice);
            Text(mapX + 437, legendY, 79, 22, "—  Lift", 16, Amber, TextAnchor.MiddleRight);

            float footY = py + ph - 84;
            Text(listX, footY - 58, listW, 52, spawns[selectedSpawn].description, 17, Ice, wrap: true);
            var dropRect = new Rect(listX, footY, listW, 48);
            bool dropHover = dropRect.Contains(pointer);
            Box(listX, footY, listW, 48, dropHover ? Color.white : Amber);
            Title(listX + 14, footY, listW - 112, 48, $"DROP IN   /   {spawns[selectedSpawn].name.ToUpper()}", 25, InkDeep);
            Text(listX + listW - 104, footY, 88, 48, "Enter / A", 16, InkDeep, TextAnchor.MiddleRight);
            Text(listX, footY + 57, listW, 25, "W / S   Select drop       Tab / LB / RB   Change region", 16, Muted);
            if ((dropHover && click) || confirm)
                run.EnterFreeSki(selectedSpawn);
        }

        void DrawSettings(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, int horizDir, int tabDir, bool confirm, bool cancel)
        {
            if (cancel) { Open(returnScreen); return; }

            var s = run.Settings;
            float px = (w - 1140) / 2, py = (h - 660) / 2, pw = 1140, ph = 660;
            Backdrop(w, h, true);
            Header(px, py, "SETTINGS");

            // Tabs (click OR press Tab / Q E / LB RB)
            string[] tabs = { "GRAPHICS", "CAMERA & HUD", "AUDIO", "CONTROLS" };
            int[] tabRowCounts = { 14, 11, 3, 6 };
            if (tabDir != 0)
            {
                settingsTab = (settingsTab + tabDir + tabs.Length) % tabs.Length;
                settingsRow = 0;
            }
            for (int t = 0; t < tabs.Length; t++)
            {
                var tr = new Rect(px + 300 + t * 160, py + 12, 150, 40);
                bool hover = tr.Contains(pointer);
                bool active = settingsTab == t;
                Tab(tr, tabs[t], active, hover);
                if (hover && click) { settingsTab = t; settingsRow = 0; }
            }

            int maxRows = tabRowCounts[settingsTab];
            if (navDir != 0 && maxRows > 0)
                settingsRow = (settingsRow + navDir + maxRows) % maxRows;
            settingsRow = Mathf.Clamp(settingsRow, 0, Mathf.Max(0, maxRows - 1));

            // Done button
            var doneR = new Rect(px + pw - 112, py + 8, 112, 42);
            bool doneH = doneR.Contains(pointer);
            Text(doneR.x, doneR.y, 112, 42, "Esc   Done", 18, doneH ? Amber : Ice, TextAnchor.MiddleRight);
            if (doneH && click) { Open(returnScreen); return; }

            float rx = px, ry = py + 80, rw = pw;
            float rowPitch = settingsTab == 0 ? 38 : 46;
            float rowH = rowPitch - 1;
            int row = 0;
            bool graphicsChanged = false, resChanged = false, otherChanged = false, customTweak = false;

            bool DrawRow(int idx, float y, string name)
            {
                bool hover = new Rect(rx, y, rw, rowH).Contains(pointer);
                if (hover && click) settingsRow = idx;
                bool sel = settingsRow == idx;
                if (sel || hover) Box(rx, y, rw, rowH, sel ? Active : Hover);
                if (sel) Stripes(rx + 12, y + rowH / 2 - 6, 12);
                Box(rx, y + rowH, rw, 1, Hairline);
                Text(rx + 52, y, rw - 410, rowH, name, 18, sel ? Amber : Color.white);
                return sel;
            }

            void CycleRow(string name, string valueText, System.Action<int> step, bool isGraphics = false, bool marksCustom = false)
            {
                int idx = row++;
                float y = ry + idx * rowPitch;
                bool sel = DrawRow(idx, y, name);
                var prevR = new Rect(rx + rw - 340, y, 52, rowH);
                var nextR = new Rect(rx + rw - 52, y, 52, rowH);
                bool phv = prevR.Contains(pointer), nhv = nextR.Contains(pointer);
                Text(prevR.x, y, 52, rowH, "‹", 28, phv ? Amber : Muted, TextAnchor.MiddleCenter);
                Text(nextR.x, y, 52, rowH, "›", 28, nhv ? Amber : Muted, TextAnchor.MiddleCenter);
                Text(rx + rw - 288, y, 236, rowH, valueText, 18, sel ? Amber : Ice, TextAnchor.MiddleCenter);
                int delta = 0;
                if (phv && click) delta = -1;
                else if (nhv && click) delta = 1;
                else if (sel && horizDir != 0) delta = horizDir;
                else if (sel && confirm) delta = 1;
                if (delta != 0)
                {
                    step(delta);
                    if (isGraphics) graphicsChanged = true; else otherChanged = true;
                    if (marksCustom) customTweak = true;
                }
            }

            void SliderRow(int id, string name, ref float val, float min, float max, string fmt, float mult = 1f, string suffix = "", bool isGraphics = false, bool marksCustom = false)
            {
                int idx = row++;
                float y = ry + idx * rowPitch;
                bool sel = DrawRow(idx, y, name);
                float trackX = rx + rw - 320f, trackW = 210f;
                var hit = new Rect(trackX - 6, y, trackW + 12, rowH);
                if (click && hit.Contains(pointer)) draggingSlider = id;
                if (draggingSlider == id)
                {
                    float nv = Mathf.Lerp(min, max, Mathf.Clamp01((pointer.x - trackX) / trackW));
                    if (!Mathf.Approximately(nv, val))
                    {
                        val = nv;
                        if (isGraphics) graphicsChanged = true; else otherChanged = true;
                        if (marksCustom) customTweak = true;
                    }
                }
                else if (sel && horizDir != 0)
                {
                    float stepAmt = (max - min) * 0.05f;
                    float nv = Mathf.Clamp(val + horizDir * stepAmt, min, max);
                    if (!Mathf.Approximately(nv, val))
                    {
                        val = nv;
                        if (isGraphics) graphicsChanged = true; else otherChanged = true;
                        if (marksCustom) customTweak = true;
                    }
                }
                float fill = trackW * Mathf.InverseLerp(min, max, val);
                Box(trackX, y + rowH * 0.5f - 2f, trackW, 4, new Color(0.20f, 0.30f, 0.40f));
                Box(trackX, y + rowH * 0.5f - 2f, fill, 4, Ice);
                Box(trackX + fill - 5, y + rowH * 0.5f - 8f, 10, 16, (draggingSlider == id || sel) ? Amber : Ice);
                Text(rx + rw - 96, y, 82, rowH, (val * mult).ToString(fmt) + suffix, 17, sel ? Amber : Ice, TextAnchor.MiddleRight);
            }

            if (settingsTab == 0) // GRAPHICS
            {
                CycleRow("Display Mode", ((DisplayModeChoice)s.displayMode).ToString(), d => { s.displayMode = (s.displayMode + d + 3) % 3; resChanged = true; }, isGraphics: true);
                CycleRow($"Resolution  ·  {Screen.width} × {Screen.height}", s.ResolutionLabel(), d => { s.resolutionIndex = (s.resolutionIndex + d + GameSettings.Resolutions.Length) % GameSettings.Resolutions.Length; resChanged = true; }, isGraphics: true);
                CycleRow("Quality Preset", ((GraphicsPreset)s.preset).ToString(), d => { s.ApplyPreset((GraphicsPreset)((s.preset + d + 6) % 6)); }, isGraphics: true);
                CycleRow("Weather (Y)", s.WeatherName, s.CycleWeather);
                CycleRow("Color Grade (G)", s.ColorGradeName, d => { s.colorGrade = (s.colorGrade + d + 5) % 5; }, isGraphics: true);
                string paceSub = !string.IsNullOrEmpty(s.ActivePacing.CadenceLabel) ? $"  ·  {s.ActivePacing.CadenceLabel}" : "";
                CycleRow($"Target Frame Rate{paceSub}", s.TargetFpsLabel(), d => {
                    int idx = System.Array.IndexOf(GameSettings.TargetFrameRates, s.targetFrameRate);
                    if (idx < 0) idx = 1;
                    s.targetFrameRate = GameSettings.TargetFrameRates[(idx + d + GameSettings.TargetFrameRates.Length) % GameSettings.TargetFrameRates.Length];
                }, isGraphics: true);
                CycleRow("Adaptive Graphics", s.adaptiveGraphics ? "On" : "Off", _ => { s.adaptiveGraphics = !s.adaptiveGraphics; }, isGraphics: true, marksCustom: true);
                SliderRow(1, "Render Scale", ref s.renderScale, 0.65f, 1.20f, "F0", 100f, "%", isGraphics: true, marksCustom: true);
                SliderRow(2, "Shadow Distance", ref s.shadowDistance, 95f, 280f, "F0", s.LengthScale, " " + s.LengthUnit, isGraphics: true, marksCustom: true);
                SliderRow(3, "Vegetation Distance", ref s.vegetationLodBias, 0.55f, 1.35f, "F0", 100f, "%", isGraphics: true, marksCustom: true);
                SliderRow(4, "Atmospheric Effects", ref s.atmosphericEffects, 0f, 1.25f, "F0", 100f, "%", isGraphics: true, marksCustom: true);
                CycleRow("Ambient Occlusion (SSAO)", s.ssaoEnabled ? "On" : "Off", _ => { s.ssaoEnabled = !s.ssaoEnabled; }, isGraphics: true, marksCustom: true);
                CycleRow("Anti-Aliasing", ((AntiAliasingChoice)s.antiAliasing).ToString(), d => { s.antiAliasing = (s.antiAliasing + d + 5) % 5; }, isGraphics: true, marksCustom: true);
                CycleRow("Motion Blur", ((MotionBlurChoice)s.motionBlur).ToString(), d => { s.motionBlur = (s.motionBlur + d + 4) % 4; }, isGraphics: true, marksCustom: true);
            }
            else if (settingsTab == 1) // CAMERA
            {
                CycleRow("Primary Perspective", s.defaultFirstPerson ? "First-Person" : "Third-Person", _ => { s.defaultFirstPerson = !s.defaultFirstPerson; run.ApplyPerspective(s.defaultFirstPerson); });
                int lens = s.LensIndex;
                int count = GameSettings.Lenses.Length;
                CycleRow("First-Person Lens (V / Select)", lens < 0 ? "Custom" : GameSettings.Lenses[lens].name,
                    d => s.SelectLens(lens < 0 ? (d > 0 ? 0 : count - 1) : (lens + d + count) % count));
                SliderRow(10, "Vertical Field of View", ref s.baseFov, 64f, 120f, "F0", 1f, "°");
                SliderRow(13, "Lens Curvature", ref s.lensCurvature, 0f, 1f, "F0", 100f, "%");
                CycleRow("Dynamic Speed FOV", s.dynamicFov ? "On" : "Off", _ => { s.dynamicFov = !s.dynamicFov; });
                SliderRow(11, "Camera Movement", ref s.cameraMovement, 0f, 1f, "F0", 100f, "%");
                SliderRow(12, "Turn Banking", ref s.cameraBank, 0f, 1f, "F0", 100f, "%");
                CycleRow("Trick Camera", s.stabilizeTricks ? "Stabilized" : "Follow spin", _ => s.stabilizeTricks = !s.stabilizeTricks);
                CycleRow("Goggle Tint", s.goggleTint ? "Amber" : "Clear", _ => s.goggleTint = !s.goggleTint);
                CycleRow("Measurement Units", s.metricUnits ? "Metric (km/h, km, m)" : "US (mph, mi, ft)", _ => s.metricUnits = !s.metricUnits);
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

                CycleRow("Controller Vibration", s.controllerVibration ? "On" : "Off", _ => s.controllerVibration = !s.controllerVibration);
                CycleRow("Landing Assist", s.assistLandings ? "On (Recommended)" : "Off (Manual)", _ => s.assistLandings = !s.assistLandings);
                CycleRow("Trick / Grab Buttons", s.swapTrickButtons ? "Q / Shift   RB / LB" : "Shift / Q   LB / RB", _ => s.swapTrickButtons = !s.swapTrickButtons);
                string grabKey = s.swapTrickButtons ? "Shift / Click / LB" : "Click / Q / RB";
                string trickKey = s.swapTrickButtons ? "Q / RB" : "Shift / LB";
                float refY = ry + row * rowPitch + 12f;
                float cardW = (rw - 24f) / 3f;

                void DrawGuideCard(int col, string title, (string key, string desc)[] items)
                {
                    float cx = rx + col * (cardW + 12f);
                    Box(cx, refY, cardW, 2, Amber);
                    Text(cx + 14, refY + 10, cardW - 28, 22, title, 16, Amber);
                    for (int i = 0; i < items.Length; i++)
                    {
                        float iy = refY + 40 + i * 39f;
                        Text(cx + 14, iy, cardW - 28, 18, items[i].key, 15, Color.white);
                        Text(cx + 14, iy + 17, cardW - 28, 18, items[i].desc, 14, Muted, TextAnchor.MiddleLeft);
                    }
                }
                DrawGuideCard(0, "SKI, AIR & RAILS", new[] {
                    ("W A S D  /  Left Stick + Triggers", "Carve, tuck and brake. Steer lightly in air."),
                    ("Space  /  Controller A", "Tap to jump. Hold and release for more height."),
                    (grabKey, "Direction selects grab. Add Trick to spread."),
                    (trickKey, "Air + left/right to spin, up/down to flip."),
                    ("Trick + Grab on snow", "Press forward or back for a butter.")
                });
                DrawGuideCard(1, "CAMERA & GEAR", new[] {
                    ("C  /  Right Stick Click", "Switch First-Person & Third-Person Camera"),
                    ("Right-Click Drag  /  Right Stick", "Look around freely (Scroll wheel zooms chase cam)"),
                    ("Tab  (or B / E)", "Switch Alpine Skis ↔ Uphill Skins ↔ Walk on Foot"),
                    ("R  /  Controller Y", "Restart run cleanly from the top")
                });
                DrawGuideCard(2, "WORLD & MENUS", new[] {
                    ("M", "Open or close the Trail Map & Terrain Parks"),
                    ("Esc  /  Start", "Pause, Settings & Run Film"),
                    ("G  /  Y  /  H", "Cycle Color Grade • Weather • Show/Hide HUD"),
                    ("↑ ↓ ← →  +  Tab  in Menus", "Full keyboard & controller menu navigation")
                });
            }

            // Universal Settings keyboard/controller navigation footer
            Text(px + 44, py + ph - 30, pw - 88, 22,
                "W / S   Select        A / D   Adjust        Tab / Q / E / LB / RB   Change tab        Esc / B   Done",
                16, Muted, TextAnchor.MiddleCenter);

            // Decoupled settings apply: editing Camera/Audio/Controls NEVER resets GraphicsQuality or Adaptive state!
            if (graphicsChanged)
            {
                if (customTweak) s.preset = (int)GraphicsPreset.Custom;
                run.Quality?.ApplyCurrent(resChanged, run.IsAutomated, run.Perf);
            }
            else if (otherChanged)
            {
                run.ApplyAudioSettings();
                s.SaveAsync(run.IsAutomated);
            }
        }

        void DrawMovie(SkiRun run, float w, float h, Vector2 pointer, bool click, int nav, bool confirm, bool cancel)
        {
            if (cancel) { Open(MenuScreen.Pause); return; }
            bool clip = run.MovieSeconds > 0f && !run.RecordingMovie;
            bool reveal = !string.IsNullOrEmpty(run.MoviePath);
            int count = (clip ? 6 : 2) + (reveal ? 1 : 0);
            selectedIndex = (selectedIndex + nav + count) % count;
            Backdrop(w, h, false);
            float x = 70, y = (h - 580) / 2;
            Header(x, y, "RUN FILM");
            Text(x, y + 60, 444, 26, $"ULTRA   •   {run.MovieSeconds:0.0} s   •   STEREO", 17, Ice);
            int i = 0;
            bool Row(string title, string detail = null)
            {
                int row = i++;
                return NavButton(x, y + 104 + row * 61, 490, 56, title, detail, row, pointer, click, confirm);
            }
            if (!clip)
            {
                if (Row(run.RecordingMovie ? "STOP RECORDING" : "START RECORDING", "F8 while skiing   •   Up to 10 minutes"))
                { run.ToggleMovie(); return; }
            }
            else
            {
                if (Row("CAMERA", SkiRun.Shots[run.movieShot])) run.movieShot = (run.movieShot + 1) % SkiRun.Shots.Length;
                if (Row("RESOLUTION", run.fullHD ? "1080p   •   1920 × 1080" : "4K   •   3840 × 2160")) run.fullHD = !run.fullHD;
                if (Row("FRAME RATE", $"{SkiRun.Rates[run.movieRate]} fps")) run.movieRate = (run.movieRate + 1) % SkiRun.Rates.Length;
                if (Row("EXPORT MOVIE", "Render offline to Movies / Backcountry")) { run.ExportMovie(); return; }
                if (selectedIndex != 4) confirmDiscard = false;
                if (Row(confirmDiscard ? "CONFIRM DISCARD" : "DISCARD TAKE", "Clear this recording. Exported files stay safe."))
                {
                    if (confirmDiscard) { run.DiscardMovie(); selectedIndex = 0; }
                    confirmDiscard = !confirmDiscard;
                    return;
                }
            }
            if (reveal && Row("OPEN MOVIES FOLDER"))
                Application.OpenURL(new System.Uri(System.IO.Path.GetDirectoryName(run.MoviePath)).AbsoluteUri);
            if (Row("BACK")) Open(MenuScreen.Pause);
            Text(x, y + 114 + count * 61, 480, 58, string.IsNullOrEmpty(run.MovieStatus)
                ? "Your take stays in memory until you discard it or quit." : run.MovieStatus,
                16, Ice, wrap: true);
        }

        void DrawPauseMenu(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, bool confirm, bool cancel)
        {
            if (cancel) { run.ResumePlay(); return; }

            Backdrop(w, h, false);
            Shade(w - 980, 0, 980, h, mirror: true, vertical: .1f, opacity: 1);
            float bx = 70, by = (h - 546) / 2;
            const float bw = 510;
            Header(bx, by, "PAUSED");
            var units = run.Settings;
            int altitude = units.Length(WorldData.ElevDatum + run.Motor.Position.y);
            Text(bx, by + 59, bw, 30, $"{run.CourseName}   /   {altitude:N0} {units.ElevationUnit}", 21, Ice);

            bool inPractice = run.StartIndex >= 0;
            string mode = run.Motor.Mode == TraversalMode.OnFoot ? "On foot" :
                run.Motor.Mode == TraversalMode.SkiTouring ? "Touring" : "Skiing";
            int heading = Mathf.RoundToInt(Mathf.Repeat(run.CompassHeading, 360)) % 360;
            string stats = inPractice ? $"Physics Lab   /   {run.StartIndex + 1:00}" :
                $"{mode}   /   {heading:000}°   /   {units.Distance(run.RunDistanceMeters):F2} {units.DistanceUnit}   /   {units.Length(run.RunVerticalDropMeters):N0} {units.ElevationUnit} drop";
            Text(bx, by + 90, bw, 24, stats, 17, Muted);

            int count = inPractice ? 6 : 7;
            if (navDir != 0) selectedIndex = (selectedIndex + navDir + count) % count;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, count - 1);

            float y = by + 130;
            int idx = 0;
            if (NavButton(bx, y, bw, 46, "RESUME", null, idx++, pointer, click, confirm)) { run.ResumePlay(); return; }
            y += 54f;
            if (NavButton(bx, y, bw, 46, "RESTART RUN", null, idx++, pointer, click, confirm)) { run.Restart(); run.ResumePlay(); return; }
            y += 54f;
            if (inPractice)
            {
                if (NavButton(bx, y, bw, 46, "RETURN TO OPEN MOUNTAIN", null, idx++, pointer, click, confirm)) { run.EnterFreeSki(run.MountainSpawnIndex); return; }
            }
            else
            {
                if (NavButton(bx, y, bw, 46, "TRAIL MAP & PARKS", null, idx++, pointer, click, confirm)) { Open(MenuScreen.MountainSelect, MenuScreen.Pause, run.MountainSpawnIndex); return; }
            }
            y += 54f;
            if (NavButton(bx, y, bw, 46, "SETTINGS", null, idx++, pointer, click, confirm)) { Open(MenuScreen.Settings, MenuScreen.Pause); return; }
            y += 54f;
            if (NavButton(bx, y, bw, 46, "MAIN MENU", null, idx++, pointer, click, confirm)) { run.OpenMainMenu(); return; }
            y += 54f;
            if (!inPractice)
            {
                if (NavButton(bx, y, bw, 46, run.RecordingMovie ? "RUN FILM   •   REC" : "RUN FILM   /   F8", null, idx++, pointer, click, confirm)) { Open(MenuScreen.Movie); return; }
                y += 54f;
            }
            if (NavButton(bx, y, bw, 44, "QUIT GAME", null, idx++, pointer, click, confirm)) { run.QuitGame(); return; }

            float gx = w - 498;
            Title(gx, by + 2, 420, 52, "QUICK CONTROLS", 34, Color.white);
            (string k, string d)[] quick = {
                ("W A S D  /  Stick",       "Ski, Carve, Brake"),
                (run.Settings.swapTrickButtons ? "Q / RB in air" : "Shift / LB in air", "Left/right spin, up/down flip"),
                ("W A S D  on Rails",       "Boardslide & Nose/Tail Press"),
                ("Hold Space  /  A",        "Charge Jump & Release to Pop"),
                (run.Settings.swapTrickButtons ? "Click / Shift / LB" : "Click / Q / RB", "Grab + direction for style"),
                ("Trick + Grab",            "Butter on snow, spread in air"),
                ("C  /  Right Stick",       "1st / 3rd Person Camera"),
                ("Tab  (or B / E)",         "Switch Skis / Skins / Walk"),
                ("M  /  R",                 "Trail Map & Park  •  Restart"),
                ("Right-Drag  /  Scroll",   "Look Around  •  Zoom")
            };
            for (int i = 0; i < quick.Length; i++)
            {
                float qy = by + 68 + i * 48;
                Text(gx, qy, 426, 22, quick[i].k, 18, Amber);
                Text(gx, qy + 21, 426, 22, quick[i].d, 17, Ice);
            }
        }
    }
}
