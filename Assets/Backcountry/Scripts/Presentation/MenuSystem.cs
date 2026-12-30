using UnityEngine;
using UnityEngine.InputSystem;
using static Backcountry.SkiRun;

namespace Backcountry
{
    public enum MenuScreen { None, Main, MountainSelect, Settings, Pause, Movie }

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

        public MenuScreen ScreenState { get; private set; } = MenuScreen.None;
        MenuScreen returnScreen = MenuScreen.Main;
        int selectedIndex;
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
        GUIStyle label;

        public void Open(MenuScreen screen, MenuScreen backTo = MenuScreen.Main, int currentSpawn = 0)
        {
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

        public void Dispose()
        {
            if (fallbackTopoMap != null) Object.Destroy(fallbackTopoMap);
            fallbackTopoMap = null;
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

            int tabDir = 0;
            if ((kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame))
                tabDir = -1;
            else if ((kb != null && (kb.eKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
                  || (pad != null && pad.rightShoulder.wasPressedThisFrame))
                tabDir = 1;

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
            Text(38, 122, 300, 22, $"JUNIPER–CASCADE RANGE  •  {run.Settings.MapSize}", 11, Ice);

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
            Text(38, h - 76, 284, 20, "6 Peaks  •  60 Runs  •  21 Drop Points", 12, Muted, TextAnchor.MiddleLeft, bold: false);
            Text(38, h - 52, 284, 22, "↑ ↓ / Stick  Navigate    Enter / A  Select", 11, Ice, TextAnchor.MiddleLeft, bold: false);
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

            float px = 48f, py = 32f, pw = w - 96f, ph = h - 64f;
            Box(px, py, pw, ph, PanelBg);
            Box(px, py, pw, 3, Ice);

            Text(px + 28, py + 18, 460, 32, "MOUNTAIN SELECTION & TRAIL MAP", 22, Color.white);
            Text(px + 28, py + 50, 740, 20, $"JUNIPER–CASCADE ALPINE RANGE  •  {units.MapSize}  •  6 PEAKS  •  60 RUNS  •  21 DROP POINTS", 11, Ice);

            var backRect = new Rect(px + pw - 126, py + 20, 98, 32);
            bool backHover = backRect.Contains(pointer);
            Box(backRect.x, backRect.y, backRect.width, backRect.height, backHover ? CardHover : CardBg);
            Text(backRect.x, backRect.y, backRect.width, backRect.height, "BACK", 13, Color.white, TextAnchor.MiddleCenter);
            if (backHover && click)
            {
                if (returnScreen == MenuScreen.None) run.ResumePlay();
                else Open(returnScreen);
                return;
            }

            float listX = px + 28f, listY = py + 80f, listW = 520f;
            string[] pageTitles = { "JUNIPER", "PEAKS & PARKS", "BACK VALLEYS" };
            for (int p = 0; p < pageTitles.Length; p++)
            {
                var tr = new Rect(listX + p * 175f, listY, 170f, 28f);
                bool hv = tr.Contains(pointer);
                bool active = spawnPage == p;
                Box(tr.x, tr.y, tr.width, tr.height, active ? Ice : (hv ? CardHover : CardBg));
                Text(tr.x, tr.y, tr.width, tr.height, pageTitles[p], 11, active ? PanelBg : Color.white, TextAnchor.MiddleCenter);
                if (hv && click)
                {
                    spawnPage = p;
                    if (selectedSpawn / 7 != p) selectedSpawn = p * 7;
                }
            }

            float cardsY = listY + 36f;
            int startIdx = spawnPage * 7;
            int endIdx = Mathf.Min(spawns.Length, startIdx + 7);
            for (int i = startIdx; i < endIdx; i++)
            {
                var sp = spawns[i];
                float ry = cardsY + (i - startIdx) * 63f;
                var r = new Rect(listX, ry, listW, 57f);
                bool hover = r.Contains(pointer);
                bool sel = selectedSpawn == i;
                if (hover && click) selectedSpawn = i;

                Box(r.x, r.y, r.width, r.height, sel ? CardActive : (hover ? CardHover : CardBg));
                Box(r.x, r.y, sel ? 4 : 2, r.height, sel ? Amber : Hairline);

                float elev = run.MainSnow != null ? WorldData.ElevDatum + run.MainSnow.Height(sp.x, sp.z) : 3000f;
                Text(r.x + 16, r.y + 4, 330, 22, $"{i + 1}.  {sp.name}", 15, Color.white);
                Text(r.x + r.width - 108, r.y + 4, 94, 22, $"{units.Length(elev):N0} {units.ElevationUnit}", 12, Ice, TextAnchor.MiddleRight);
                string tag = sp.descentMeters > 0
                    ? $"{sp.tag}  •  {units.Distance(sp.descentMeters):F1} {units.DistanceUnit} DESCENT"
                    : sp.tag;
                Text(r.x + 16, r.y + 24, 488, 14, tag, 10, Amber);
                Text(r.x + 16, r.y + 39, 488, 15, sp.description, 11, Muted, TextAnchor.MiddleLeft, bold: false);
            }

            // Right column: Interactive Zoomable/Pannable 8.2 km Topographic Ski Trail Map!
            float mapBoxX = listX + listW + 24f, mapBoxY = listY, mapBoxW = pw - listW - 80f, mapBoxH = 478f;
            Box(mapBoxX, mapBoxY, mapBoxW, mapBoxH, new Color(0.03f, 0.06f, 0.10f, 0.94f));
            Box(mapBoxX, mapBoxY, mapBoxW, 2, Hairline);

            Text(mapBoxX + 14, mapBoxY + 6, mapBoxW - 140, 20, $"{units.Distance(WorldData.WorldSpan):F1} {units.DistanceUnit} SKI TRAIL MAP  •  ZOOM {mapZoom:F1}×  (DRAG TO PAN)", 11, Ice);

            // Zoom +/- & Reset controls
            var zOutR = new Rect(mapBoxX + mapBoxW - 116, mapBoxY + 4, 28, 22);
            var zInR  = new Rect(mapBoxX + mapBoxW - 84,  mapBoxY + 4, 28, 22);
            var zRstR = new Rect(mapBoxX + mapBoxW - 52,  mapBoxY + 4, 44, 22);
            Box(zOutR.x, zOutR.y, zOutR.width, zOutR.height, zOutR.Contains(pointer) ? CardActive : CardBg);
            Box(zInR.x,  zInR.y,  zInR.width,  zInR.height,  zInR.Contains(pointer)  ? CardActive : CardBg);
            Box(zRstR.x, zRstR.y, zRstR.width, zRstR.height, zRstR.Contains(pointer) ? CardActive : CardBg);
            Text(zOutR.x, zOutR.y, zOutR.width, zOutR.height, "−", 14, Ice, TextAnchor.MiddleCenter);
            Text(zInR.x,  zInR.y,  zInR.width,  zInR.height,  "+", 14, Ice, TextAnchor.MiddleCenter);
            Text(zRstR.x, zRstR.y, zRstR.width, zRstR.height, "1×", 11, Ice, TextAnchor.MiddleCenter);
            if (zOutR.Contains(pointer) && click) mapZoom = Mathf.Clamp(mapZoom - 0.5f, 1f, 3.5f);
            if (zInR.Contains(pointer)  && click) mapZoom = Mathf.Clamp(mapZoom + 0.5f, 1f, 3.5f);
            if (zRstR.Contains(pointer) && click) { mapZoom = 1f; mapPan = Vector2.zero; }

            float mapSide = Mathf.Min(mapBoxW - 24f, mapBoxH - 54f);
            float mapX = mapBoxX + (mapBoxW - mapSide) * 0.5f;
            float mapY = mapBoxY + 30f;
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
                    new(0f, -10f),  // 1 Juniper Ridge
                    new(-12f, -2f), // 2 West Cirque Bowl
                    new(12f, 8f),   // 3 Timberline Cut
                    new(13f, -6f),  // 4 Spruce Glades
                    new(-10f, 12f), // 5 Bumps Alley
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
                    float sz = sel ? 22f : 16f;
                    var pinR = new Rect(pinX - sz * 0.5f, pinY - sz * 0.5f, sz, sz);
                    if (pinR.Contains(pointer) && click)
                    {
                        selectedSpawn = i;
                        spawnPage = i / 7;
                        draggingMap = false;
                    }

                    Box(pinR.x - 1.5f, pinR.y - 1.5f, pinR.width + 3f, pinR.height + 3f, sel ? Color.white : PanelBg);
                    Box(pinR.x, pinR.y, pinR.width, pinR.height, sel ? Amber : Ice);
                    Text(pinR.x, pinR.y, pinR.width, pinR.height, (i + 1).ToString(), sel ? 11 : 9, PanelBg, TextAnchor.MiddleCenter);
                }

                // Live player position marker when opened mid-run!
                if (run.Motor != null && run.State != Phase.Menu
                    && ProjectPin(run.Motor.Position.x, run.Motor.Position.z, out float pxS, out float pyS))
                {
                    Box(pxS - 6, pyS - 6, 12, 12, Color.white);
                    Box(pxS - 4, pyS - 4, 8, 8, new Color(0.22f, 0.95f, 0.45f, 1f));
                }
            }

            Text(mapBoxX + 14, mapBoxY + mapBoxH - 22, mapBoxW - 28, 18,
                "● Green Easy   ■ Blue Interm.   ◆ Black Adv/Exp   ★ Park   Amber Lift Lines",
                10, Muted, TextAnchor.MiddleCenter, bold: false);

            // Bottom action bar
            float footY = py + ph - 58f;
            Text(listX, footY + 6, 620, 32,
                "↑ ↓  Pick Drop    ← → / Tab / LB RB  Switch Page    Enter / A  Drop In    M / Esc  Close",
                11, Muted, TextAnchor.MiddleLeft, bold: false);

            var dropRect = new Rect(px + pw - 290, footY + 2, 262, 42);
            bool dropHover = dropRect.Contains(pointer);
            Box(dropRect.x, dropRect.y, dropRect.width, dropRect.height, dropHover ? Amber : new Color(0.86f, 0.43f, 0.14f, 0.96f));
            Text(dropRect.x, dropRect.y, dropRect.width, dropRect.height, $"DROP IN  —  {spawns[selectedSpawn].name.ToUpper()}", 12, Color.white, TextAnchor.MiddleCenter);
            if ((dropHover && click) || confirm)
                run.EnterFreeSki(selectedSpawn);
        }

        void DrawSettings(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, int horizDir, int tabDir, bool confirm, bool cancel)
        {
            if (cancel) { Open(returnScreen); return; }

            var s = run.Settings;
            float px = 110f, py = 44f, pw = w - 220f, ph = h - 88f;
            Box(px, py, pw, ph, PanelBg);
            Box(px, py, pw, 3, Ice);

            Text(px + 32, py + 20, 340, 34, "SETTINGS", 24, Color.white);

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
                var tr = new Rect(px + 220 + t * 140, py + 22, 130, 32);
                bool hover = tr.Contains(pointer);
                bool active = settingsTab == t;
                Box(tr.x, tr.y, tr.width, tr.height, active ? Ice : (hover ? CardHover : CardBg));
                Text(tr.x, tr.y, tr.width, tr.height, tabs[t], 12, active ? PanelBg : Color.white, TextAnchor.MiddleCenter);
                if (hover && click) { settingsTab = t; settingsRow = 0; }
            }

            int maxRows = tabRowCounts[settingsTab];
            if (navDir != 0 && maxRows > 0)
                settingsRow = (settingsRow + navDir + maxRows) % maxRows;
            settingsRow = Mathf.Clamp(settingsRow, 0, Mathf.Max(0, maxRows - 1));

            // Done button
            var doneR = new Rect(px + pw - 134, py + 22, 102, 32);
            bool doneH = doneR.Contains(pointer);
            Box(doneR.x, doneR.y, doneR.width, doneR.height, doneH ? Amber : CardBg);
            Text(doneR.x, doneR.y, doneR.width, doneR.height, "DONE", 13, Color.white, TextAnchor.MiddleCenter);
            if (doneH && click) { Open(returnScreen); return; }

            Box(px + 32, py + 68, pw - 64, 1, Hairline);

            float rx = px + 44f, ry = py + 78f, rw = pw - 88f;
            float rowPitch = settingsTab == 0 ? 35.5f : 44f;
            float rowH = settingsTab == 0 ? 31.5f : 38f;
            int row = 0;
            bool graphicsChanged = false, resChanged = false, otherChanged = false, customTweak = false;

            void CycleRow(string name, string valueText, System.Action<int> step, bool isGraphics = false, bool marksCustom = false)
            {
                int idx = row++;
                float y = ry + idx * rowPitch;
                var fullR = new Rect(rx, y, rw, rowH);
                if (fullR.Contains(pointer) && click) settingsRow = idx;
                bool sel = settingsRow == idx;
                Box(rx, y, rw, rowH, sel ? CardActive : new Color(0.05f, 0.09f, 0.14f, 0.62f));
                if (sel) Box(rx, y, 3, rowH, Amber);
                Text(rx + 18, y, 390, rowH, name, 14, Color.white);
                var prevR = new Rect(rx + rw - 246, y + (rowH - 26f) * 0.5f, 36, 26);
                var nextR = new Rect(rx + rw - 46, y + (rowH - 26f) * 0.5f, 36, 26);
                bool phv = prevR.Contains(pointer), nhv = nextR.Contains(pointer);
                Box(prevR.x, prevR.y, prevR.width, prevR.height, phv ? CardHover : CardBg);
                Box(nextR.x, nextR.y, nextR.width, nextR.height, nhv ? CardHover : CardBg);
                Text(prevR.x, prevR.y, prevR.width, prevR.height, "<", 14, Ice, TextAnchor.MiddleCenter);
                Text(nextR.x, nextR.y, nextR.width, nextR.height, ">", 14, Ice, TextAnchor.MiddleCenter);
                Text(rx + rw - 208, y, 160, rowH, valueText, 13, sel ? Color.white : Ice, TextAnchor.MiddleCenter);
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
                var fullR = new Rect(rx, y, rw, rowH);
                if (fullR.Contains(pointer) && click) settingsRow = idx;
                bool sel = settingsRow == idx;
                Box(rx, y, rw, rowH, sel ? CardActive : new Color(0.05f, 0.09f, 0.14f, 0.62f));
                if (sel) Box(rx, y, 3, rowH, Amber);
                Text(rx + 18, y, 320, rowH, name, 14, Color.white);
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
                Text(rx + rw - 96, y, 82, rowH, (val * mult).ToString(fmt) + suffix, 13, sel ? Color.white : Ice, TextAnchor.MiddleRight);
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
                float cardH = 224f;
                void DrawGuideCard(int col, string title, (string key, string desc)[] items)
                {
                    float cx = rx + col * (cardW + 12f);
                    Box(cx, refY, cardW, cardH, new Color(0.04f, 0.075f, 0.12f, 0.78f));
                    Box(cx, refY, cardW, 2, col == 0 ? Amber : Ice);
                    Text(cx + 14, refY + 10, cardW - 28, 22, title, 12, col == 0 ? Amber : Ice);
                    for (int i = 0; i < items.Length; i++)
                    {
                        float iy = refY + 40 + i * 35f;
                        Text(cx + 14, iy, cardW - 28, 16, items[i].key, 12, Color.white);
                        Text(cx + 14, iy + 15, cardW - 28, 16, items[i].desc, 11, Muted, TextAnchor.MiddleLeft, bold: false);
                    }
                }
                DrawGuideCard(0, "1. SKI, AIR & RAILS", new[] {
                    ("W A S D  /  Left Stick + Triggers", "Carve, tuck and brake. Steer lightly in air."),
                    ("Space  /  Controller A", "Tap to jump. Hold and release for more height."),
                    (grabKey, "Direction selects grab. Add Trick to spread."),
                    (trickKey, "Air + left/right to spin, up/down to flip."),
                    ("Trick + Grab on snow", "Press forward or back for a butter.")
                });
                DrawGuideCard(1, "2. CAMERA & GEAR", new[] {
                    ("C  /  Right Stick Click", "Switch First-Person & Third-Person Camera"),
                    ("Right-Click Drag  /  Right Stick", "Look around freely (Scroll wheel zooms chase cam)"),
                    ("Tab  (or B / E)", "Switch Alpine Skis ↔ Uphill Skins ↔ Walk on Foot"),
                    ("R  /  Controller Y", "Restart run cleanly from the top")
                });
                DrawGuideCard(2, "3. WORLD & MENUS", new[] {
                    ("M", "Open or close the Trail Map & Terrain Parks"),
                    ("Esc  /  Start", "Pause, Settings & Run Film"),
                    ("G  /  Y  /  H", "Cycle Color Grade • Weather • Show/Hide HUD"),
                    ("↑ ↓ ← →  +  Tab  in Menus", "Full keyboard & controller menu navigation")
                });
            }

            // Universal Settings keyboard/controller navigation footer
            Text(px + 44, py + ph - 30, pw - 88, 22,
                "↑ ↓  Select Row    ← →  Adjust Value    Tab / Q E / LB RB  Switch Tab    Esc / B  Done",
                11, Muted, TextAnchor.MiddleCenter, bold: false);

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
            float height = 154 + 60 * count;
            float x = (w - 444) / 2, y = (h - height) / 2;
            Box(x, y, 444, height, PanelBg);
            Box(x, y, 444, 3, Amber);
            Text(x, y + 18, 444, 34, "RUN FILM", 24, Color.white, TextAnchor.MiddleCenter);
            Text(x, y + 55, 444, 20, $"ULTRA   •   {run.MovieSeconds:0.0} s   •   STEREO", 12, Ice, TextAnchor.MiddleCenter);
            int i = 0;
            bool Row(string title, string detail = null, bool accent = false)
            {
                int row = i++;
                return NavButton(x + 24, y + 90 + row * 60, 396, 54, title, detail, row, pointer, click, confirm, accent);
            }
            if (!clip)
            {
                if (Row(run.RecordingMovie ? "STOP RECORDING" : "START RECORDING", "F8 while skiing   •   Up to 10 minutes", true))
                { run.ToggleMovie(); return; }
            }
            else
            {
                if (Row("CAMERA", SkiRun.Shots[run.movieShot])) run.movieShot = (run.movieShot + 1) % SkiRun.Shots.Length;
                if (Row("RESOLUTION", run.fullHD ? "1080p   •   1920 × 1080" : "4K   •   3840 × 2160")) run.fullHD = !run.fullHD;
                if (Row("FRAME RATE", $"{SkiRun.Rates[run.movieRate]} fps")) run.movieRate = (run.movieRate + 1) % SkiRun.Rates.Length;
                if (Row("EXPORT MOVIE", "Render offline to Movies / Backcountry", true)) { run.ExportMovie(); return; }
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
            Text(x + 16, y + height - 58, 412, 44, string.IsNullOrEmpty(run.MovieStatus)
                ? "Your take stays in memory until you discard it or quit." : run.MovieStatus,
                13, Ice, TextAnchor.MiddleCenter);
        }

        void DrawPauseMenu(SkiRun run, float w, float h, Vector2 pointer, bool click, int navDir, bool confirm, bool cancel)
        {
            if (cancel) { run.ResumePlay(); return; }

            const float bw = 340f, bh = 490f, guideW = 330f, gap = 18f;
            float totalW = bw + gap + guideW;
            float bx = (w - totalW) * 0.5f, by = (h - bh) * 0.5f;
            Box(bx, by, bw, bh, PanelBg);
            Box(bx, by, bw, 3, Amber);

            Text(bx, by + 18, bw, 34, "PAUSED", 24, Color.white, TextAnchor.MiddleCenter);
            Text(bx, by + 50, bw, 20, $"{run.CourseName.ToUpper()}  •  {run.Settings.Length(WorldData.ElevDatum + run.Motor.Position.y):N0} {run.Settings.ElevationUnit}", 11, Ice, TextAnchor.MiddleCenter);

            bool inPractice = run.StartIndex >= 0;
            int count = inPractice ? 6 : 7;
            if (navDir != 0) selectedIndex = (selectedIndex + navDir + count) % count;
            selectedIndex = Mathf.Clamp(selectedIndex, 0, count - 1);

            float y = by + 84f;
            int idx = 0;
            if (NavButton(bx + 28, y, bw - 56, 46, "RESUME", null, idx++, pointer, click, confirm, accent: true)) { run.ResumePlay(); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "RESPAWN / RESTART", null, idx++, pointer, click, confirm)) { run.Restart(); run.ResumePlay(); return; }
            y += 54f;
            if (inPractice)
            {
                if (NavButton(bx + 28, y, bw - 56, 46, "RETURN TO OPEN MOUNTAIN", null, idx++, pointer, click, confirm)) { run.EnterFreeSki(run.MountainSpawnIndex); return; }
            }
            else
            {
                if (NavButton(bx + 28, y, bw - 56, 46, "MOUNTAIN MAP & PARKS", null, idx++, pointer, click, confirm)) { Open(MenuScreen.MountainSelect, MenuScreen.Pause, run.MountainSpawnIndex); return; }
            }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "SETTINGS", null, idx++, pointer, click, confirm)) { Open(MenuScreen.Settings, MenuScreen.Pause); return; }
            y += 54f;
            if (NavButton(bx + 28, y, bw - 56, 46, "MAIN MENU", null, idx++, pointer, click, confirm)) { run.OpenMainMenu(); return; }
            y += 54f;
            if (!inPractice)
            {
                if (NavButton(bx + 28, y, bw - 56, 46, run.RecordingMovie ? "RUN FILM   •   REC" : "RUN FILM   /   F8", null, idx++, pointer, click, confirm)) { Open(MenuScreen.Movie); return; }
                y += 54f;
            }
            if (NavButton(bx + 28, y, bw - 56, 44, "QUIT GAME", null, idx++, pointer, click, confirm)) { run.QuitGame(); return; }

            // Clean glanceable Quick Controls card right beside Pause so players never have to guess keys!
            float gx = bx + bw + gap;
            Box(gx, by, guideW, bh, PanelBg);
            Box(gx, by, guideW, 3, Ice);
            Text(gx + 22, by + 20, guideW - 44, 24, "QUICK CONTROLS", 16, Ice);
            Box(gx + 22, by + 50, guideW - 44, 1, Hairline);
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
                float qy = by + 64f + i * 40f;
                Text(gx + 22, qy, guideW - 44, 18, quick[i].k, 12, Color.white);
                Text(gx + 22, qy + 17, guideW - 44, 18, quick[i].d, 11, Muted, TextAnchor.MiddleLeft, bold: false);
            }
        }
    }
}
