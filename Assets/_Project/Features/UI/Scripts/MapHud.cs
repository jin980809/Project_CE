using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 오른쪽 아래 사각 미니맵(위가 북쪽 고정, HUD 시안과 같은 상자)과 N으로 여는 전체 지도.
    /// 섬 그림은 섬 생성 쪽(IIslandMap)이, 내 위치·방향은 생존 기능(ISurvivalStatus)이 알려 준다.
    /// 모닥불은 Core의 FireSource 목록에서 찾는다. SurvivalHud가 같은 오브젝트에 붙인다.
    /// 12-11: 처음에는 빈 양피지만 보이고(섬 모양도 안 보임), 내가 지나간 곳(Core MapReveal)만 컬러 지도로 밝혀진다(기획서 9-3).
    /// 밝히기(지나간 자리 알리기)도 여기서 한다. 동료가 보여 준 지도·저장본은 다른 기능이 MapReveal에 넣는다.
    /// </summary>
    public sealed class MapHud : MonoBehaviour
    {
        // 720 높이 기준 크기(시안 200px의 0.8배).
        const float Margin = 16, MapSize = 160, Pad = 7, Radius = 13, LegendHeight = 16;
        // 미니맵 한 변이 보여 주는 거리(m).
        const float MiniSpan = 90;
        const float ArrowSize = 15, FireSize = 9, HomeSize = 12, SummitSize = 14;
        // 둥근 미니맵(시안 13): 한 변 크기, 바닥에서 띄우는 높이, 지도가 보이는 구멍 지름 비율, 해·달이 도는 띠의 반지름 비율.
        // RoundLift: 테두리 그림 아래에 빈 여백이 있어서, 밧줄 고리의 아래 끝이 퀵슬롯 틀의 아래 선과 맞도록 살짝 내린다(12-22).
        const float RoundSize = 180, RoundLift = -1.5f, RoundHole = .78f, RoundBand = .43f;
        const string MaskShader = "UI/Shaders/MinimapMask";
        static readonly int MaskId = Shader.PropertyToID("_Mask"), UvRectId = Shader.PropertyToID("_UvRect");
        static readonly Color MoonColor = new Color(.78f, .85f, 1f);

        static readonly Color Sea = new Color(36 / 255f, 80 / 255f, 106 / 255f);
        static readonly Color FireColor = new Color(240 / 255f, 160 / 255f, 75 / 255f);
        static readonly Color OutColor = new Color(.45f, .43f, .4f);
        static readonly Color Ink = new Color(14 / 255f, 18 / 255f, 16 / 255f);
        static readonly Color Paper = new Color(242 / 255f, 238 / 255f, 227 / 255f);
        static readonly Color Muted = new Color(200 / 255f, 194 / 255f, 178 / 255f);

        // 밝히기는 걸음마다 할 필요가 없어 이 간격(초)으로 하고, 지도 그림도 이 간격으로만 다시 섞는다.
        const float RevealInterval = .2f, ComposeInterval = .25f, FadeInterval = .06f;

        ISurvivalStatus status;
        IIslandMap island;
        SurvivalHudArt art;
        Texture2D arrow, peak, sun;
        GUIStyle label;
        bool open;
        // 둥근 미니맵을 그리는 동안 마커를 원 안에서만 보이게 한다.
        bool round;
        Material maskMaterial;
        bool maskTried;

        /// <summary>N 전체 지도가 떠 있는지. Esc 메뉴가 지도를 닫는 Esc로 같이 열리지 않게 본다.</summary>
        internal static bool IsOpen { get; private set; }

        // 밝힌 곳만 컬러 지도, 나머지는 빈 양피지로 섞은 그림(기획서 9-3, MapReveal).
        Texture2D shown, shownColor, shownBlank, shownChart;
        Color32[] colorPixels, blankPixels, shownPixels, chartPixels;
        // 큰 지도 닫기(X) 단추를 마지막에 그린 자리(클릭은 Repaint가 아닌 때 받는다).
        Rect lastCloseRect;
        int shownSize, shownVersion = -1;
        float nextReveal, nextCompose, nextFade;

        internal void Init(ISurvivalStatus source, SurvivalHudArt sharedArt)
        {
            status = source;
            art = sharedArt;
        }

        private void Start()
        {
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                if (behaviour is IIslandMap map)
                {
                    island = map;
                    break;
                }
            arrow = MakeArrow(64);
            peak = MakePeak(64);
            sun = Resources.Load<Texture2D>("Shared/UI/Marks/Sun");
            MapReveal.Shared += OnShared;
        }

        // 모닥불에서 동료 지도를 받았다: 큰 지도를 열어 새로 밝혀진 곳이 서서히 드러나는 것을 보여 준다.
        void OnShared() => open = true;

        private void OnDestroy()
        {
            IsOpen = false;
            MapReveal.Shared -= OnShared;
            if (arrow) Destroy(arrow);
            if (peak) Destroy(peak);
            if (shown) Destroy(shown);
            if (shownChart) Destroy(shownChart);
            if (maskMaterial) Destroy(maskMaterial);
            if (dome) Destroy(dome);
            if (stars) Destroy(stars);
        }

        // 미니맵 테두리에 낮밤을 그리므로, 낮밤 기능의 개발용 시간 상자는 숨긴다.
        private void OnEnable() => HudPresence.Clock = true;

        private void Update()
        {
            // 내가 지나가는 곳을 밝힌다(절벽 고원 꼭대기에서는 넓게).
            if (status != null && Time.unscaledTime >= nextReveal)
            {
                nextReveal = Time.unscaledTime + RevealInterval;
                MapReveal.Visit(status.Position);
            }
            var keys = Keyboard.current;
            if (keys == null || PlayerFocus.Typing) return;
            // N: 전체 지도 열기/닫기. 가방 창 같은 커서 UI가 떠 있으면 열지 않는다. Esc로도 닫힌다.
            // Esc 메뉴가 떠 있는 동안에는 열지 않는다.
            if (GameKeys.Pressed(GameAction.Map) && (open || !PlayerFocus.CursorWanted || holdingCursor) && !PauseMenu.IsOpen && !GamePopup.IsOpen) open = !open;
            else if (open && keys.escapeKey.wasPressedThisFrame && !GamePopup.IsOpen) open = false;
            // 기절하면 지도가 안 그려지므로 커서를 쥔 채 남지 않게 닫는다.
            if (FaintScreen.Active) open = false;
            if (open && !IsOpen) OnOpened();
            else if (!open && IsOpen) OnClosed();
            IsOpen = open;
            if (open) PanAndZoom();
        }

        // ---- 전체 지도 열기·닫기 (드래그·휠로 이동·확대, 우클릭 핀). 12-21부터 열어도 시간이 흐르고 걸을 수 있다.

        bool holdingCursor, cursorBefore;
        // 전체 지도에서 보고 있는 가운데(월드 XZ)와 확대 배율(1 = 섬 전체).
        Vector2 fullCenter;
        float fullZoom = 1;
        Rect lastFullView;
        Vector2 lastMouse;
        bool dragging;
        const float MaxZoom = 4;

        void OnOpened()
        {
            fullZoom = 1;
            if (island != null) fullCenter = island.MapArea.center;
            // 드래그하려면 커서가 필요하다. 원래 값을 기억했다가 닫을 때 돌려준다.
            holdingCursor = true;
            cursorBefore = PlayerFocus.CursorNeeded;
            PlayerFocus.CursorNeeded = true;
            // 12-21 피드백: 기획서는 싱글이면 시간을 멈추게 했지만, 지도를 보면서도 시간이 흐르고 걸을 수 있게 바꿨다.
            // 시간은 멈추지 않고, 이동은 PlayerFocus.MapOpen으로 커서가 떠 있어도 막지 않는다.
            PlayerFocus.MapOpen = true;
        }

        void OnClosed()
        {
            dragging = false;
            PlayerFocus.MapOpen = false;
            if (holdingCursor)
            {
                holdingCursor = false;
                PlayerFocus.CursorNeeded = cursorBefore;
            }
        }

        private void OnDisable()
        {
            HudPresence.Clock = false;
            if (IsOpen) OnClosed();
            open = IsOpen = false;
        }

        // 마우스 휠: 마우스가 가리키는 곳을 기준으로 확대·축소. 왼쪽 드래그: 지도 옮기기.
        void PanAndZoom()
        {
            var mouse = Mouse.current;
            if (mouse == null || island == null || lastFullView.width <= 0) return;
            var raw = mouse.position.ReadValue();
            var gui = new Vector2(raw.x, Screen.height - raw.y);
            var area = island.MapArea;
            var world = FullWorld(area);
            float scroll = mouse.scroll.ReadValue().y;
            if (scroll != 0 && lastFullView.Contains(gui))
            {
                var before = ScreenToWorld(lastFullView, world, gui);
                fullZoom = Mathf.Clamp(fullZoom * (scroll > 0 ? 1.25f : .8f), 1, MaxZoom);
                world = FullWorld(area);
                var after = ScreenToWorld(lastFullView, world, gui);
                fullCenter += before - after;
            }
            // 12-21: 우클릭으로 내 핀을 꽂거나, 이미 꽂은 핀 위를 우클릭하면 뽑는다.
            if (mouse.rightButton.wasPressedThisFrame && lastFullView.Contains(gui))
                TogglePin(ScreenToWorld(lastFullView, world, gui), PinPickPixels * world.width / lastFullView.width);
            if (mouse.leftButton.wasPressedThisFrame && lastFullView.Contains(gui)) dragging = true;
            if (!mouse.leftButton.isPressed) dragging = false;
            if (dragging)
            {
                var delta = gui - lastMouse;
                fullCenter += new Vector2(-delta.x / lastFullView.width * world.width, delta.y / lastFullView.height * world.height);
            }
            lastMouse = gui;
            ClampCenter(area);
        }

        void ClampCenter(Rect area)
        {
            float hw = area.width / fullZoom * .5f, hh = area.height / fullZoom * .5f;
            fullCenter.x = Mathf.Clamp(fullCenter.x, area.xMin + hw, area.xMax - hw);
            fullCenter.y = Mathf.Clamp(fullCenter.y, area.yMin + hh, area.yMax - hh);
        }

        // 전체 지도 칸이 지금 보여 주는 월드 네모.
        Rect FullWorld(Rect area)
        {
            float w = area.width / fullZoom, h = area.height / fullZoom;
            return new Rect(fullCenter.x - w * .5f, fullCenter.y - h * .5f, w, h);
        }

        // ---- 내 핀(12-21): 큰 지도에서 우클릭으로 꽂는 표시. 이번 판 동안만 내 화면에 남는다(저장·공유하지 않음).
        const int MaxPins = 12;
        const float PinPickPixels = 14;
        static readonly System.Collections.Generic.List<Vector2> pins = new System.Collections.Generic.List<Vector2>();

        static void TogglePin(Vector2 at, float pickRadius)
        {
            for (int i = 0; i < pins.Count; i++)
                if ((pins[i] - at).sqrMagnitude <= pickRadius * pickRadius)
                {
                    pins.RemoveAt(i);
                    return;
                }
            if (pins.Count >= MaxPins) pins.RemoveAt(0);
            pins.Add(at);
        }

        // 핀은 아래 끝이 그 자리를 가리키므로 그림을 위로 올려 그린다. 그림이 없으면 붉은 점.
        void DrawPins(Rect view, Rect world, float s, bool clip)
        {
            float size = (onChart ? 22 : 15) * s;
            foreach (var pin in pins)
            {
                var p = ToScreen(view, world, new Vector3(pin.x, 0, pin.y));
                if (clip && !Inside(view, p)) continue;
                if (Marker("ChartPin", p, size, Color.white, size * .42f)) continue;
                Rounded(new Rect(p.x - 5 * s, p.y - 5 * s, 10 * s, 10 * s), Texture2D.whiteTexture, GameUi.Danger, 5 * s);
            }
        }

        static Vector2 ScreenToWorld(Rect view, Rect world, Vector2 p) =>
            new Vector2(world.x + (p.x - view.x) / view.width * world.width, world.y + (view.yMax - p.y) / view.height * world.height);

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered || FaintScreen.Active) return;
            // 지도는 Repaint 때만 그려서 닫기(X) 단추가 클릭을 못 받는다. 마지막에 그린 단추 자리로 클릭을 직접 받는다(12-21).
            if (open && Event.current.type == EventType.MouseDown && Event.current.button == 0 && lastCloseRect.Contains(Event.current.mousePosition))
            {
                open = false;
                Event.current.Use();
                return;
            }
            if (Event.current.type != EventType.Repaint || status == null || art == null) return;
            var texture = Revealed();
            if (texture == null) return;
            EnsureStyles();
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (!PlayerFocus.BuildMenuOpen) DrawMini(texture, s);
            if (open) DrawFull(texture, s);
        }

        // ---- 밝힌 곳 섞기

        // 밝힌 곳만 컬러 지도로 보이는 그림. 섬이 밝힌 곳 격자를 아직 안 맞췄으면(테스트 씬 등) 컬러 지도를 그대로 쓴다.
        Texture2D Revealed()
        {
            var color = island?.MapTexture;
            if (color == null) return null;
            var blank = island.BlankTexture;
            if (!MapReveal.Ready || blank == null || !color.isReadable || !blank.isReadable
                || blank.width != color.width || blank.height != color.height) return color;

            if (shown == null || shownColor != color || shownBlank != blank)
            {
                if (shown) Destroy(shown);
                if (shownChart) Destroy(shownChart);
                shownColor = color;
                shownBlank = blank;
                shownSize = color.width;
                colorPixels = color.GetPixels32();
                blankPixels = blank.GetPixels32();
                shownPixels = new Color32[colorPixels.Length];
                chartPixels = new Color32[colorPixels.Length];
                shown = new Texture2D(shownSize, shownSize, TextureFormat.RGBA32, false)
                {
                    name = "IslandMapRevealed",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                shownChart = new Texture2D(shownSize, shownSize, TextureFormat.RGBA32, false)
                {
                    name = "IslandMapRevealedOnChart",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                MapReveal.TakeDirty(out _);
                Compose(0, 0, shownSize - 1, shownSize - 1);
                shownVersion = MapReveal.Version;
                nextCompose = Time.unscaledTime + ComposeInterval;
                return shown;
            }

            if (shownVersion != MapReveal.Version && Time.unscaledTime >= nextCompose)
            {
                shownVersion = MapReveal.Version;
                nextCompose = Time.unscaledTime + ComposeInterval;
                if (MapReveal.TakeDirty(out var cells)) ComposeCells(cells);
            }
            // 공유받은 곳이 서서히 드러나는 동안은 그 범위만 FadeInterval마다 다시 그린다(다 드러난 마지막 모습까지).
            if (Time.unscaledTime >= nextFade && MapReveal.UpdateFade(out var fading))
            {
                nextFade = Time.unscaledTime + FadeInterval;
                ComposeCells(fading);
            }
            return shown;
        }

        // 칸 범위(칸 좌표, 양 끝 포함)를 그림 픽셀로 바꿔 다시 그린다. 가장자리가 옆 칸과 섞이므로 한 칸씩 넓힌다.
        void ComposeCells(RectInt cells)
        {
            var area = island.MapArea;
            float perCell = MapReveal.CellSize / area.width * shownSize;
            int x0 = Mathf.FloorToInt((cells.xMin - 1) * perCell), y0 = Mathf.FloorToInt((cells.yMin - 1) * perCell);
            int x1 = Mathf.CeilToInt((cells.xMax + 2) * perCell), y1 = Mathf.CeilToInt((cells.yMax + 2) * perCell);
            Compose(x0, y0, x1, y1);
        }

        // 그림 픽셀 범위(양 끝 포함)를 밝힌 정도로 섞어 다시 올린다.
        void Compose(int x0, int y0, int x1, int y1)
        {
            x0 = Mathf.Clamp(x0, 0, shownSize - 1); x1 = Mathf.Clamp(x1, 0, shownSize - 1);
            y0 = Mathf.Clamp(y0, 0, shownSize - 1); y1 = Mathf.Clamp(y1, 0, shownSize - 1);
            var area = island.MapArea;
            float step = area.width / shownSize;
            for (int y = y0; y <= y1; y++)
            {
                float z = area.y + (y + .5f) * step;
                for (int x = x0; x <= x1; x++)
                {
                    int i = y * shownSize + x;
                    float t = MapReveal.Sample(area.x + (x + .5f) * step, z);
                    shownPixels[i] = t <= 0f ? blankPixels[i] : t >= 1f ? colorPixels[i] : Color32.Lerp(blankPixels[i], colorPixels[i], t);
                    // 해도용: 안 가 본 곳은 투명해서 해도 종이가 그대로 보이고, 밝힌 곳만 컬러 지도가 번져 나온다.
                    var c = colorPixels[i];
                    c.a = (byte)(Mathf.Clamp01(t) * c.a);
                    chartPixels[i] = c;
                }
            }
            shown.SetPixels32(shownPixels);
            shown.Apply(false, false);
            shownChart.SetPixels32(chartPixels);
            shownChart.Apply(false, false);
        }

        // ---- 미니맵

        // 시안 13 둥근 미니맵: 리소스 Map/Mask로 지도를 원으로 자르고 Map/Bezel 테두리를 얹는다.
        // Mask와 Bezel은 같은 크기의 정사각형이고, 지도가 보이는 구멍은 그 지름의 RoundHole만큼이다.
        void DrawMini(Texture2D texture, float s)
        {
            var bezel = GameSkin.Bezel;
            var mask = GameSkin.MapMask;
            if (bezel == null || mask == null || MaskMaterial == null)
            {
                DrawMiniSquare(texture, s);
                return;
            }
            float size = RoundSize * s;
            var view = new Rect(Screen.width - (Margin + RoundSize) * s, Screen.height - (Margin + RoundLift + RoundSize) * s, size, size);
            // 말풍선이 비켜 갈 자리. 원판 둘레의 해·달 띠와 그 위 "N일차"까지.
            float above = (WorldClock.Running ? DomeOut + 30 : DomeOut) * s;
            HudAreas.Mark(HudAreas.Part.Map, new Rect(view.x - DomeOut * s, view.y - above, size + DomeOut * 2 * s, size + above));
            var area = island.MapArea;
            var me = status.Position;
            // 구멍에 MiniSpan m가 보이도록 네모 전체에는 그보다 넓게 잘라 준다.
            float span = MiniSpan / RoundHole;
            var world = new Rect(me.x - span * .5f, me.z - span * .5f, span, span);
            var uv = ToUv(world, area);
            MaskMaterial.SetTexture(MaskId, mask);
            MaskMaterial.SetVector(UvRectId, new Vector4(uv.x, uv.y, uv.width, uv.height));
            DrawSkyDome(view, s);
            // 섬 밖은 바다색 바탕이 보이게 먼저 원을 칠한다.
            var hole = new Rect(view.center.x - size * RoundHole * .5f, view.center.y - size * RoundHole * .5f, size * RoundHole, size * RoundHole);
            Rounded(hole, Texture2D.whiteTexture, Sea, hole.width * .5f);
            Graphics.DrawTexture(view, texture, new Rect(0, 0, 1, 1), 0, 0, 0, 0, Color.white, MaskMaterial);

            round = true;
            DrawSummit(view, world, s, true);
            DrawFires(view, world, s, true);
            DrawPlane(view, world, s, true);
            DrawPins(view, world, s, true);
            DrawParty(view, world, s, false);
            round = false;
            DrawArrow(view, world, me, s);

            GameSkin.Draw(view, bezel, Color.white);
            DrawDayMarker(view, s);
            // 버틴 날 수(12-22): 하늘 띠 바로 위 가운데.
            if (WorldClock.Running) GameUi.Prompt(new Vector2(view.center.x, view.y - (DomeOut + 17) * s), WorldClock.Day + "일차 · " + WorldWeather.Korean(WorldWeather.Today), 11);
            GameUi.KeyCap(new Vector2(view.x - 2 * s, view.yMax - 14 * s), "N", 10); // 지도 키(설정에서 바꾸면 따라 바뀐다)
        }

        // 낮밤(12-21 피드백 그림): 미니맵 테두리 위에 반달 모양 하늘 띠를 얹고, 그 띠 안을 해·달이 지나간다.
        // 해는 10시 자리에서 떠서 위를 지나 2시 자리에서 지고, 밤에는 달이 10시 자리에서 다시 떠서 같은 길을 간다.
        // 띠 색은 시간에 맞는 하늘: 아침 노을 → 해 쨍쨍 → 뉘엿뉘엿 저녁 → 어두운 밤(별) → 새벽.
        const float ArcHalf = 60 * Mathf.Deg2Rad, ArcFade = .06f;
        // 하늘 띠: 테두리 밖으로 DomeOut만큼 나오고, 안쪽 끝은 테두리 밑(지름의 DomeIn)에 숨는다. 해·달은 드러난 띠 가운데를 지난다.
        const float DomeOut = 22, DomeIn = .44f, DomeTexWidth = 256;
        Texture2D dome, stars;

        // 지금 하루 중 어디인지: night, t(낮이면 0 해 뜸 ~ 1 해 짐, 밤이면 0 해 짐 ~ 1 해 뜸).
        static float DayPhase(out bool night)
        {
            night = WorldClock.IsNight;
            float t = night
                ? (WorldClock.NightSeconds > 0 ? (WorldClock.Time - WorldClock.DaySeconds) / WorldClock.NightSeconds : 0)
                : (WorldClock.DaySeconds > 0 ? WorldClock.Time / WorldClock.DaySeconds : 0);
            return Mathf.Clamp01(t);
        }

        // 테두리보다 먼저 그린다(안쪽 끝이 테두리 밑에 깔리게).
        void DrawSkyDome(Rect view, float s)
        {
            if (!WorldClock.Running) return;
            if (dome == null) MakeDome(out dome, out stars);
            float t = DayPhase(out bool night);
            float outer = view.width * .5f + DomeOut * s;
            var c = view.center;
            // 바깥 테두리 선: 같은 그림을 조금 크게 짙은 색으로 먼저 깐다.
            float rim = 2 * s;
            GUI.DrawTexture(new Rect(c.x - outer - rim, c.y - outer - rim, (outer + rim) * 2, outer + rim), dome, ScaleMode.StretchToFill, true, 0, Ink, 0, 0);
            var r = new Rect(c.x - outer, c.y - outer, outer * 2, outer);
            GUI.DrawTexture(r, dome, ScaleMode.StretchToFill, true, 0, SkyAt(night, t), 0, 0);
            // 밤에는 별이 떴다가 새벽에 진다.
            float starry = night && WorldWeather.Today == WeatherKind.Clear ? Mathf.Clamp01(Mathf.Min(t, 1 - t) / .12f) : 0;
            if (starry > 0) GUI.DrawTexture(r, stars, ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, starry), 0, 0);
        }

        void DrawDayMarker(Rect view, float s)
        {
            if (!WorldClock.Running) return;
            float t = DayPhase(out bool night);
            float outer = view.width * .5f + DomeOut * s;
            float angle = Mathf.Lerp(-ArcHalf, ArcHalf, t), radius = (view.width * .5f + outer) * .5f;
            var c = new Vector2(view.center.x + Mathf.Sin(angle) * radius, view.center.y - Mathf.Cos(angle) * radius);
            // 떠오를 때와 질 때는 흐리게 나타나고 사라진다.
            float alpha = Mathf.Clamp01(Mathf.Min(t, 1 - t) / ArcFade);
            if (alpha <= 0) return;

            float d = 22 * s;
            var r = new Rect(c.x - d * .5f, c.y - d * .5f, d, d);
            if (night)
            {
                var moon = new Rect(r.x + d * .18f, r.y + d * .16f, d * .64f, d * .64f);
                Rounded(new Rect(moon.x - s, moon.y - s, moon.width + 2 * s, moon.height + 2 * s), Texture2D.whiteTexture, Fade(new Color(.7f, .8f, 1f, .25f), alpha), moon.width);
                Rounded(moon, Texture2D.whiteTexture, Fade(MoonColor, alpha), moon.width * .5f);
                // 달 오른쪽을 그 자리 하늘색 원으로 가려 초승달을 만든다(띠 가운데 밝기에 맞춤).
                var cut = SkyAt(true, t) * DomeShade(.5f);
                cut.a = 1;
                Rounded(new Rect(moon.x + moon.width * .34f, moon.y - moon.height * .1f, moon.width, moon.height), Texture2D.whiteTexture, Fade(cut, alpha), moon.width * .5f);
            }
            else if (sun != null)
            {
                // 아침·저녁에는 해도 조금 붉게, 둘레에 옅은 햇무리.
                float low = 1 - Mathf.Clamp01(Mathf.Min(t, 1 - t) / .2f);
                var tint = Color.Lerp(Color.white, new Color(1f, .7f, .5f), low * .6f);
                tint.a = alpha;
                Rounded(new Rect(r.x - 3 * s, r.y - 3 * s, r.width + 6 * s, r.height + 6 * s), Texture2D.whiteTexture, Fade(new Color(1f, .93f, .6f, .3f), alpha), d);
                GUI.DrawTexture(r, sun, ScaleMode.ScaleToFit, true, 0, tint, 0, 0);
            }
            DrawCloud(r, s, alpha);
        }

        // 흐린 날은 해·달 앞에 구름을, 비 오는 날은 그 아래 빗줄기까지 그린다.
        static void DrawCloud(Rect r, float s, float alpha)
        {
            var today = WorldWeather.Today;
            if (today == WeatherKind.Clear) return;
            bool rain = WorldWeather.IsRain(today);
            float d = r.width, top = r.y + d * (rain ? .18f : .32f);
            var color = Fade(rain ? new Color(.7f, .75f, .82f) : new Color(.93f, .95f, .97f), alpha);
            void Puff(float x, float y, float w, float h) => Rounded(new Rect(r.x + d * x, top + d * y, d * w, d * h), Texture2D.whiteTexture, color, d * h * .5f);
            Puff(-.08f, .24f, 1.16f, .34f);
            Puff(.1f, .06f, .44f, .44f);
            Puff(.42f, -.06f, .5f, .5f);
            if (!rain) return;
            var drop = Fade(new Color(.55f, .78f, 1f), alpha);
            for (int i = 0; i < 3; i++)
                Rounded(new Rect(r.x + d * (.16f + .3f * i), top + d * (i == 1 ? .72f : .64f), 2 * s, 5 * s), Texture2D.whiteTexture, drop, s);
        }

        // 띠 밝기: 안쪽(테두리 쪽) 1, 바깥쪽으로 조금 어둡게. 0 = 안쪽 끝, 1 = 바깥 끝(드러난 부분 기준 아님, 띠 전체).
        static float DomeShade(float radial01) => Mathf.Lerp(1f, .8f, radial01);

        // 위쪽 반원 띠 그림(흰색, 하늘색으로 물들여 쓴다)과 같은 모양의 별 그림. 아래 가운데가 미니맵 중심.
        static void MakeDome(out Texture2D dome, out Texture2D stars)
        {
            int w = (int)DomeTexWidth, h = w / 2;
            float outerPx = w * .5f;
            float innerPx = outerPx * (RoundSize * DomeIn) / (RoundSize * .5f + DomeOut);
            dome = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "MinimapSkyDome", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            stars = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "MinimapSkyStars", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave };
            var px = new Color32[w * h];
            var sp = new Color32[w * h];
            var rng = new System.Random(7);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    // 텍스처 0행이 아래(지평선)다.
                    float dx = x + .5f - outerPx, dy = y + .5f;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(outerPx - dist) * Mathf.Clamp01(dist - innerPx + 1);
                    // 양 끝(지평선 가까이)은 흐리게 사라져 반달 끝이 부드럽다.
                    float above = Mathf.Atan2(dy, Mathf.Abs(dx)) * Mathf.Rad2Deg;
                    a *= Mathf.Clamp01(above / 14f);
                    float radial = Mathf.InverseLerp(innerPx, outerPx, dist);
                    byte v = (byte)(255 * DomeShade(radial));
                    px[y * w + x] = new Color32(v, v, v, (byte)(255 * a));
                    sp[y * w + x] = new Color32(255, 255, 255, 0);
                }
            // 드러난 띠(테두리 밖) 안에 작은 별 점.
            float showPx = outerPx * (RoundSize * .5f) / (RoundSize * .5f + DomeOut);
            for (int i = 0; i < 46; i++)
            {
                float ang = Mathf.Lerp(12, 168, (float)rng.NextDouble()) * Mathf.Deg2Rad;
                float rad = Mathf.Lerp(showPx + 3, outerPx - 4, (float)rng.NextDouble());
                int sx = Mathf.RoundToInt(outerPx + Mathf.Cos(ang) * rad), sy = Mathf.RoundToInt(Mathf.Sin(ang) * rad);
                byte bright = (byte)rng.Next(150, 256);
                for (int oy = -1; oy <= 1; oy++)
                    for (int ox = -1; ox <= 1; ox++)
                    {
                        int qx = sx + ox, qy = sy + oy;
                        if (qx < 0 || qy < 0 || qx >= w || qy >= h) continue;
                        byte alpha = (byte)(ox == 0 && oy == 0 ? bright : bright / 4);
                        if (sp[qy * w + qx].a < alpha) sp[qy * w + qx] = new Color32(255, 255, 255, alpha);
                    }
            }
            dome.SetPixels32(px);
            dome.Apply(false, true);
            stars.SetPixels32(sp);
            stars.Apply(false, true);
        }

        static Color Fade(Color c, float a)
        {
            c.a *= a;
            return c;
        }

        // 하늘색 눈금. 낮: 0 해 뜸 ~ 1 해 짐, 밤: 0 해 짐 ~ 1 해 뜸.
        static readonly (float t, Color c)[] DaySkies =
        {
            (0f, new Color(.93f, .55f, .42f)),   // 아침 노을
            (.18f, new Color(.55f, .74f, .88f)), // 맑은 아침
            (.35f, new Color(.3f, .63f, .95f)),  // 해 쨍쨍
            (.7f, new Color(.3f, .63f, .95f)),
            (.86f, new Color(.95f, .55f, .26f)), // 뉘엿뉘엿 저녁
            (1f, new Color(.52f, .27f, .42f)),   // 해 질 녘 보랏빛
        };
        static readonly (float t, Color c)[] NightSkies =
        {
            (0f, new Color(.26f, .17f, .36f)),   // 막 어두워짐
            (.2f, new Color(.06f, .08f, .19f)),  // 어두운 밤
            (.8f, new Color(.05f, .07f, .17f)),
            (1f, new Color(.27f, .24f, .45f)),   // 새벽
        };

        // 흐리거나 비가 오면 하늘 띠도 잿빛.
        static Color SkyAt(bool night, float t)
        {
            var sky = ClearSkyAt(night, t);
            var today = WorldWeather.Today;
            if (today == WeatherKind.Clear) return sky;
            float gray = sky.grayscale * (today == WeatherKind.Cloudy ? 1f : .75f);
            return Color.Lerp(sky, new Color(gray * .95f, gray, gray * 1.06f, sky.a), .85f);
        }

        static Color ClearSkyAt(bool night, float t)
        {
            var keys = night ? NightSkies : DaySkies;
            for (int i = 1; i < keys.Length; i++)
                if (t <= keys[i].t) return Color.Lerp(keys[i - 1].c, keys[i].c, Mathf.InverseLerp(keys[i - 1].t, keys[i].t, t));
            return keys[keys.Length - 1].c;
        }

        // 마커가 미니맵 안에 들어가는지(둥근 미니맵이면 구멍 안).
        bool Inside(Rect view, Vector2 p)
        {
            if (!round) return view.Contains(p);
            float r = view.width * RoundHole * .5f - 3;
            return (p - view.center).sqrMagnitude <= r * r;
        }

        Material MaskMaterial
        {
            get
            {
                if (maskMaterial == null && !maskTried)
                {
                    maskTried = true;
                    var shader = Resources.Load<Shader>(MaskShader);
                    if (shader != null && shader.isSupported) maskMaterial = new Material(shader) { name = "MinimapMask", hideFlags = HideFlags.DontSave };
                }
                return maskMaterial;
            }
        }

        // 리소스·셰이더가 없을 때 쓰는 예전 네모 미니맵.
        void DrawMiniSquare(Texture2D texture, float s)
        {
            float size = MapSize * s, pad = Pad * s;
            var box = new Rect(Screen.width - (Margin + Pad * 2 + MapSize) * s, Screen.height - (Margin + Pad * 2 + MapSize + LegendHeight) * s,
                (MapSize + Pad * 2) * s, (MapSize + Pad * 2 + LegendHeight) * s);
            HudAreas.Mark(HudAreas.Part.Map, box);
            DrawBox(box, s);
            var view = new Rect(box.x + pad, box.y + pad, size, size);
            var area = island.MapArea;
            var me = status.Position;
            // 내 위치를 가운데로 MiniSpan m 네모를 잘라 보여 준다. 섬 밖은 바다색(텍스처 가장자리)으로 채워진다.
            var world = new Rect(me.x - MiniSpan * .5f, me.z - MiniSpan * .5f, MiniSpan, MiniSpan);
            Solid(view, Sea);
            GUI.DrawTextureWithTexCoords(view, texture, ToUv(world, area), false);
            Inset(view, s);
            DrawSummit(view, world, s, true);
            DrawFires(view, world, s, true);
            DrawPlane(view, world, s, true);
            DrawPins(view, world, s, true);
            DrawParty(view, world, s, false);
            DrawArrow(view, world, me, s);
            label.alignment = TextAnchor.UpperRight;
            Text(new Rect(view.x, view.y + 2 * s, view.width - 5 * s, 14 * s), "N", Paper, s);
            // 범례
            var legend = new Rect(view.x, view.yMax + 2 * s, view.width, LegendHeight * s);
            Rounded(new Rect(legend.x + 2 * s, legend.center.y - 4 * s, 8 * s, 8 * s), Texture2D.whiteTexture, FireColor, 2 * s);
            label.alignment = TextAnchor.MiddleLeft;
            Text(new Rect(legend.x + 13 * s, legend.y, 60 * s, legend.height), "모닥불", Muted, s);
            label.alignment = TextAnchor.MiddleRight;
            Text(new Rect(legend.x, legend.y, legend.width - 2 * s, legend.height), "N 전체 지도", Muted, s);
        }

        // ---- 전체 지도

        // ---- 큰 지도(12-21: BrewBurn Vintage 시안 UI_22_Map의 양피지 해도 ChartFrame)
        // 해도 그림(1896×1392)에서 안쪽 테두리 선 바로 안(지도 칸)과 아래 띠(범례·닫기)가 차지하는 자리(그림 픽셀).
        static readonly Vector2 ChartSize = new Vector2(1896, 1392);
        static readonly string[] ChartHints = { "휠로 확대·축소", "드래그로 이동", "우클릭으로 핀 추가·제거" };
        static readonly Rect ChartInner = new Rect(52, 47, 1792, 1191);
        static readonly Rect ChartFooter = new Rect(300, 1262, 1540, 100);
        // 생존 HUD(아래 왼쪽 패널 + 상태 태그 두 줄)와 퀵슬롯 위로 띄우는 높이, 오른쪽 아래 둥근 미니맵을 피하는 옆 여백(기준 화면 픽셀).
        const float ChartBottomClear = 149, ChartTop = 12, ChartSideClear = 16 + RoundSize + 12;
        static readonly Color ChartInk = new Color(.27f, .19f, .1f);
        // 해도 위에 그리는 중: 범례 글씨를 짙은 먹으로, 나·비행기 마커를 해도 시안 그림으로.
        bool onChart;

        void DrawFull(Texture2D texture, float s)
        {
            var chart = GameSkin.Marker("Chart");
            if (chart == null)
            {
                DrawFullPanel(texture, s);
                return;
            }
            Solid(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .55f));
            var area = island.MapArea;
            // 위로는 화면 끝, 아래로는 생존 HUD·퀵슬롯 위, 옆으로는 미니맵 안쪽까지만 써서 다른 UI와 겹치지 않게 한다.
            float top = ChartTop * s, maxH = Screen.height - ChartBottomClear * s - top;
            float maxW = Screen.width - ChartSideClear * s * 2;
            // 그림 자체 크기가 아니라 원본 비율을 쓴다: 2의 거듭제곱이 아닌 그림은 Unity가 가져올 때 2048×1024처럼 늘려 비율이 바뀐다.
            float aspect = ChartSize.x / ChartSize.y;
            float h = Mathf.Max(10, Mathf.Min(maxH, maxW / aspect)), w = h * aspect;
            var box = new Rect((Screen.width - w) * .5f, top + (maxH - h) * .5f, w, h);
            float k = w / ChartSize.x;
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(box, chart, ScaleMode.StretchToFill, true);

            var inner = new Rect(box.x + ChartInner.x * k, box.y + ChartInner.y * k, ChartInner.width * k, ChartInner.height * k);
            float scale = Mathf.Min(inner.width / area.width, inner.height / area.height);
            var view = new Rect(0, 0, area.width * scale, area.height * scale);
            view.position = new Vector2(inner.center.x - view.width * .5f, inner.center.y - view.height * .5f);
            lastFullView = view;
            ClampCenter(area);
            var world = FullWorld(area);

            onChart = true;
            // 12-21 피드백: 지도 칸이 네모난 다른 종이처럼 보여서, 안 가 본 곳은 투명하게 그려 해도 종이에 밝힌 곳만 번지게 하고 테두리도 뺐다.
            var onPaper = texture == shown && shownChart != null ? shownChart : texture;
            GUI.DrawTextureWithTexCoords(view, onPaper, ToUv(world, area), true);
            // 지도 위 표시는 내 핀과 내 위치만(모닥불·비행기·동료·산꼭대기는 큰 지도에서 뺐다).
            DrawPins(view, world, s, true);
            if (view.Contains(ToScreen(view, world, status.Position))) DrawArrow(view, world, status.Position, s);

            // 아래 띠: 왼쪽(나침반 그림 오른쪽)부터 범례, 가운데 조작 안내, 오른쪽 [N] / [Esc] 와 닫기(X).
            var foot = new Rect(box.x + ChartFooter.x * k, box.y + ChartFooter.y * k, ChartFooter.width * k, ChartFooter.height * k);
            float closeSize = Mathf.Min(foot.height * .8f, 24 * s);
            var closeRect = new Rect(foot.xMax - closeSize, foot.center.y - closeSize * .5f, closeSize, closeSize);
            lastCloseRect = closeRect;
            ChartClose(closeRect, s);
            float x = closeRect.x - 8 * s;
            float escW = GameUi.TextWidth("Esc", 10, true) + 10 * s;
            x -= escW;
            GameUi.KeyCap(new Vector2(x, foot.center.y), "Esc");
            GameUi.Text(new Rect(x - 12 * s, foot.y, 12 * s, foot.height), "/", 10, ChartInk);
            x -= 12 * s + GameUi.KeyCapWidth("N");
            GameUi.KeyCap(new Vector2(x, foot.center.y), "N");

            float lx = foot.x;
            // 12-21 피드백: 범례는 내 위치와 핀만, 나머지 자리에는 지도·핀 조작법(시안 UI_22_Map 아래 줄).
            lx = LegendMarker(foot, lx, GameSkin.Marker("ChartPlayer") != null ? "ChartPlayer" : "Player", Color.white, "내 위치", s);
            lx = LegendMarker(foot, lx, "ChartPin", Color.white, "핀", s);
            foreach (var hint in ChartHints)
            {
                float hintW = GameUi.TextWidth(hint, 10, true);
                if (lx + hintW > x - 18 * s) break; // 좁은 화면에서는 키 안내와 겹치기 전에 멈춘다
                GameUi.Text(new Rect(lx, foot.y, hintW + 2 * s, foot.height), hint, 10, ChartInk, TextAnchor.MiddleLeft, true);
                lx += hintW + 18 * s;
            }
            onChart = false;
        }

        // 해도 닫기(X): 시안 UI_22_Map처럼 짙은 갈색 네모. 공용 단추 그림(가로로 긴 판)을 작은 정사각형으로 줄이면
        // 위·아래 테두리가 가운데로 몰려 가로 줄처럼 보여서(12-21 피드백) 해도에서는 단추를 직접 그린다.
        void ChartClose(Rect r, float s)
        {
            bool hover = r.Contains(Event.current.mousePosition);
            float radius = 4 * s;
            Rounded(new Rect(r.x, r.y + 1.5f * s, r.width, r.height), Texture2D.whiteTexture, new Color(0, 0, 0, .3f), radius);
            Rounded(r, Texture2D.whiteTexture, hover ? new Color(.36f, .25f, .14f) : new Color(.27f, .19f, .1f), radius);
            GameUi.Rounded(r, Texture2D.whiteTexture, hover ? GameUi.Gold : new Color(.55f, .42f, .24f), radius, Mathf.Max(1, s));
            var cross = GameSkin.Control("Close");
            float icon = r.width * .58f;
            var at = new Rect(r.center.x - icon * .5f, r.center.y - icon * .5f, icon, icon);
            if (cross != null) GameSkin.Draw(at, cross, hover ? GameUi.Gold : Paper);
            else GameUi.Text(r, "X", 11, hover ? GameUi.Gold : Paper);
        }

        // 해도 그림이 없을 때 쓰는 예전 창(시안 20).
        void DrawFullPanel(Texture2D texture, float s)
        {
            Solid(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .55f));
            var area = island.MapArea;
            float head = 34 * s, foot = 30 * s, pad = 14 * s;
            float maxW = Screen.width * .8f, maxH = Screen.height * .8f - head - foot;
            float scale = Mathf.Min(maxW / area.width, maxH / area.height);
            var view = new Rect(0, 0, area.width * scale, area.height * scale);
            var box = new Rect((Screen.width - view.width) * .5f - pad, (Screen.height - view.height - head - foot) * .5f - pad,
                view.width + pad * 2, view.height + head + foot + pad * 2);
            view.position = new Vector2(box.x + pad, box.y + pad + head);
            lastFullView = view;
            ClampCenter(area);
            var world = FullWorld(area);
            GameUi.Panel(box);

            // 머리줄(시안 20): 왼쪽 지도 아이콘 + "섬 지도", 오른쪽 [N] / [Esc] 와 닫기(X) 단추.
            // 12-21: 인게임 시안 묶음(Headers/Map, Controls/Close)을 다른 창과 같이 쓴다.
            var top = new Rect(box.x + pad, box.y + pad - 4 * s, view.width, head - 10 * s);
            float iconW = GameUi.HeaderIcon(new Rect(top.x - 6 * s, top.y, top.width, top.height), "Map");
            GameUi.Text(new Rect(top.x + iconW, top.y, top.width - iconW, top.height), "섬 지도", 15, Paper, TextAnchor.MiddleLeft, true);
            float closeSize = Mathf.Min(top.height, 24 * s);
            var closeRect = new Rect(top.xMax - closeSize, top.center.y - closeSize * .5f, closeSize, closeSize);
            lastCloseRect = closeRect;
            GameUi.Close(closeRect);
            float x = closeRect.x - 8 * s;
            float escW = GameUi.TextWidth("Esc", 10, true) + 10 * s;
            x -= escW + 6 * s;
            GameUi.KeyCap(new Vector2(x, top.center.y), "Esc");
            GameUi.Text(new Rect(x - 12 * s, top.y, 12 * s, top.height), "/", 10, Muted);
            x -= 12 * s + GameUi.KeyCapWidth("N");
            GameUi.KeyCap(new Vector2(x, top.center.y), "N");
            // 확대 중이면 배율과 조작 안내.
            string zoomText = fullZoom > 1.01f ? "x" + fullZoom.ToString("0.0") + "   드래그: 이동 · 휠: 확대/축소" : "휠: 확대 · 드래그: 이동";
            GameUi.Text(new Rect(top.x + iconW + 80 * s, top.y, view.width * .5f, top.height), zoomText, 10, GameUi.Faint, TextAnchor.MiddleLeft);
            Solid(new Rect(view.x, top.yMax + 3 * s, view.width, Mathf.Max(1, s)), GameUi.GoldLine);

            Solid(view, Sea);
            GUI.DrawTextureWithTexCoords(view, texture, ToUv(world, area), false);
            Inset(view, s);
            DrawSummit(view, world, s, true);
            DrawFires(view, world, s, true);
            DrawPlane(view, world, s, true);
            DrawPins(view, world, s, true);
            DrawParty(view, world, s, true);
            if (view.Contains(ToScreen(view, world, status.Position))) DrawArrow(view, world, status.Position, s);
            GameUi.Rounded(view, Texture2D.whiteTexture, new Color(0, 0, 0, .5f), 3 * s, Mathf.Max(1, s));

            // 범례(시안 20처럼 아래 한 줄).
            var legend = new Rect(view.x, view.yMax + 8 * s, view.width, foot - 10 * s);
            float lx = legend.x;
            lx = LegendMarker(legend, lx, "Diamond", FireColor, "켜진 모닥불", s);
            lx = LegendMarker(legend, lx, "Diamond", OutColor, "꺼진 모닥불", s);
            lx = GameSkin.Marker("Player") != null ? LegendMarker(legend, lx, "Player", Color.white, "나", s) : LegendIcon(legend, lx, arrow, Paper, "나", s);
            if (PartyMembers.All.Count > 0) lx = LegendMarker(legend, lx, "Dot", PartyColor, "동료", s);
            if (EscapeSites.HasCaptain) lx = LegendMarker(legend, lx, "Pin", PlaneColor, "비행기", s);
            if (island.Summit.HasValue) LegendIcon(legend, lx, peak, Paper, "산꼭대기", s);
        }

        // 12-21: 인게임 시안 묶음의 지도 마커(Map/Player·Dot·Diamond·Pin). 검은 테두리가 그림에 들어 있어 색만 곱한다.
        // 그림이 없으면 예전처럼 코드로 그린 네모·점으로 대신한다.
        float LegendMarker(Rect legend, float x, string marker, Color color, string text, float s)
        {
            var tex = GameSkin.Marker(marker);
            if (tex == null)
                return marker == "Diamond" ? LegendSquare(legend, x, color, text, s) : LegendDot(legend, x, color, text, s);
            if (Event.current.type == EventType.Repaint) GameSkin.Draw(new Rect(x - 1 * s, legend.center.y - 7 * s, 14 * s, 14 * s), tex, color);
            return LegendText(legend, x + 17 * s, text, s);
        }

        // 마커 그림 하나를 p 가운데에 그린다(lift만큼 위로). 그림이 없으면 false라 부른 쪽이 예전 모양으로 그린다.
        static bool Marker(string name, Vector2 p, float size, Color color, float lift = 0)
        {
            var tex = GameSkin.Marker(name);
            if (tex == null) return false;
            if (Event.current.type == EventType.Repaint)
                GameSkin.Draw(new Rect(p.x - size * .5f, p.y - size * .5f - lift, size, size), tex, color);
            return true;
        }

        float LegendSquare(Rect legend, float x, Color color, string text, float s)
        {
            Rounded(new Rect(x, legend.center.y - 5 * s, 10 * s, 10 * s), Texture2D.whiteTexture, color, 2 * s);
            return LegendText(legend, x + 15 * s, text, s);
        }

        float LegendDot(Rect legend, float x, Color color, string text, float s)
        {
            Rounded(new Rect(x, legend.center.y - 5 * s, 10 * s, 10 * s), Texture2D.whiteTexture, color, 5 * s);
            return LegendText(legend, x + 15 * s, text, s);
        }

        float LegendIcon(Rect legend, float x, Texture2D icon, Color color, string text, float s)
        {
            GUI.DrawTexture(new Rect(x, legend.center.y - 6 * s, 12 * s, 12 * s), icon, ScaleMode.StretchToFill, true, 0, color, 0, 0);
            return LegendText(legend, x + 17 * s, text, s);
        }

        float LegendText(Rect legend, float x, string text, float s)
        {
            GameUi.Text(new Rect(x, legend.y, 140 * s, legend.height), text, 10, onChart ? ChartInk : Muted, TextAnchor.MiddleLeft, onChart);
            return x + GameUi.TextWidth(text, 10, onChart) + 18 * s;
        }

        static readonly Color PartyColor = new Color(.42f, .8f, 1f);
        static readonly Color PlaneColor = new Color(.95f, .95f, .95f);

        // 동료(기획서: 멀티일 때 파티원 위치). 기절한 동료는 붉게. 미니맵에서는 이름 없이 점만.
        void DrawParty(Rect view, Rect world, float s, bool names)
        {
            foreach (var member in PartyMembers.All)
            {
                if (member == null) continue;
                var p = ToScreen(view, world, member.Position);
                if (!Inside(view, p)) continue;
                float size = 9 * s;
                var r = new Rect(p.x - size * .5f, p.y - size * .5f, size, size);
                if (!Marker("Dot", p, 13 * s, member.Down ? GameUi.Danger : PartyColor))
                {
                    Rounded(new Rect(r.x - 1.5f * s, r.y - 1.5f * s, r.width + 3 * s, r.height + 3 * s), Texture2D.whiteTexture, Ink, size);
                    Rounded(r, Texture2D.whiteTexture, member.Down ? GameUi.Danger : PartyColor, size);
                }
                if (names && !string.IsNullOrEmpty(member.Name))
                    GameUi.Text(new Rect(p.x - 60 * s, r.yMax + 1 * s, 120 * s, 14 * s), member.Down ? member.Name + " (기절)" : member.Name, 9, member.Down ? GameUi.Danger : Paper);
            }
        }

        // 기장과 수상비행기(탈출 지점). 연료통 위치는 기획서에 따라 절대 그리지 않는다.
        void DrawPlane(Rect view, Rect world, float s, bool clip)
        {
            if (!EscapeSites.HasCaptain) return;
            var p = ToScreen(view, world, EscapeSites.CaptainPosition);
            if (clip && !Inside(view, p)) return;
            // 핀은 아래 끝이 그 자리를 가리키므로 그림 반만큼 위로 올려 그린다.
            if (Marker("Pin", p, 18 * s, PlaneColor, 8 * s)) return;
            float size = 11 * s;
            var r = new Rect(p.x - size * .5f, p.y - size * .5f, size, size);
            Rounded(new Rect(r.x - 1.5f * s, r.y - 1.5f * s, r.width + 3 * s, r.height + 3 * s), Texture2D.whiteTexture, Ink, size);
            Rounded(r, Texture2D.whiteTexture, PlaneColor, size);
            Rounded(new Rect(p.x - 2 * s, p.y - 2 * s, 4 * s, 4 * s), Texture2D.whiteTexture, Sea, 2 * s);
        }

        // ---- 표시

        // 모닥불(장작을 넣는 불). 본진은 조금 크게.
        void DrawFires(Rect view, Rect world, float s, bool clip)
        {
            foreach (var fire in FireSource.All)
            {
                if (!fire.Feedable) continue;
                var p = ToScreen(view, world, fire.Position);
                if (clip && !Inside(view, p)) continue;
                float size = (fire.KeepsEmber ? HomeSize : FireSize) * s;
                if (Marker("Diamond", p, size * 1.45f, fire.Burning ? FireColor : OutColor)) continue;
                var r = new Rect(p.x - size * .5f, p.y - size * .5f, size, size);
                Rounded(new Rect(r.x - s, r.y - s, r.width + 2 * s, r.height + 2 * s), Texture2D.whiteTexture, Ink, 3 * s);
                Rounded(r, Texture2D.whiteTexture, fire.Burning ? FireColor : OutColor, 2.5f * s);
            }
        }

        // 산꼭대기. 길을 찾는 기준이라 밝히지 않은 곳에도 처음부터 보인다.
        void DrawSummit(Rect view, Rect world, float s, bool clip)
        {
            var summit = island.Summit;
            if (!summit.HasValue) return;
            var p = ToScreen(view, world, summit.Value);
            if (clip && !Inside(view, p)) return;
            float size = SummitSize * s;
            var r = new Rect(p.x - size * .5f, p.y - size * .5f, size, size);
            GUI.DrawTexture(new Rect(r.x - 1.5f * s, r.y - 1.5f * s, r.width + 3 * s, r.height + 3 * s), peak, ScaleMode.StretchToFill, true, 0, Ink, 0, 0);
            GUI.DrawTexture(r, peak, ScaleMode.StretchToFill, true, 0, Paper, 0, 0);
        }

        void DrawArrow(Rect view, Rect world, Vector3 at, float s)
        {
            var p = ToScreen(view, world, at);
            float size = ArrowSize * s;
            var old = GUI.matrix;
            GUIUtility.RotateAroundPivot(status.Heading, p);
            var r = new Rect(p.x - size * .5f, p.y - size * .5f, size, size);
            // 12-21: 시안 묶음의 나 화살표(Map/Player, 위가 앞). 그림이 없으면 코드로 만든 화살표.
            if (!(onChart && Marker("ChartPlayer", p, size * 1.5f, Color.white)) && !Marker("Player", p, size * 1.25f, Color.white))
            {
                GUI.DrawTexture(new Rect(r.x - 1.5f * s, r.y - 1.5f * s, r.width + 3 * s, r.height + 3 * s), arrow, ScaleMode.StretchToFill, true, 0, Ink, 0, 0);
                GUI.DrawTexture(r, arrow, ScaleMode.StretchToFill, true, 0, Paper, 0, 0);
            }
            GUI.matrix = old;
        }

        // 월드 XZ → 화면 점(위가 +Z).
        static Vector2 ToScreen(Rect view, Rect world, Vector3 at) =>
            new Vector2(view.x + (at.x - world.x) / world.width * view.width, view.yMax - (at.z - world.y) / world.height * view.height);

        // 월드 XZ 네모 → 지도 그림의 UV.
        static Rect ToUv(Rect world, Rect area) =>
            new Rect((world.x - area.x) / area.width, (world.y - area.y) / area.height, world.width / area.width, world.height / area.height);

        // 지도 칸 안쪽 그림자(움푹 들어간 느낌)와 테두리.
        static void Inset(Rect view, float s)
        {
            Solid(new Rect(view.x, view.y, view.width, 3 * s), new Color(0, 0, 0, .35f));
            Solid(new Rect(view.x, view.y, 2 * s, view.height), new Color(0, 0, 0, .25f));
            Solid(new Rect(view.x, view.yMax, view.width, Mathf.Max(1, s)), new Color(1, 1, 1, .1f));
        }

        void DrawBox(Rect r, float s)
        {
            float radius = Radius * s;
            Rounded(new Rect(r.x - s, r.y + 3 * s, r.width + 2 * s, r.height + 3 * s), Texture2D.whiteTexture, new Color(0, 0, 0, .35f), radius + s);
            Rounded(r, art.Panel, Color.white, radius);
            Solid(new Rect(r.x + radius, r.y + s * .5f, r.width - radius * 2, Mathf.Max(1, s)), new Color(1, 1, 1, .14f));
            Solid(new Rect(r.x + radius, r.yMax - 2 * s, r.width - radius * 2, 2 * s), new Color(0, 0, 0, .45f));
        }

        void EnsureStyles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { font = GameUi.Font, padding = new RectOffset(), clipping = TextClipping.Clip };
        }

        void Text(Rect r, string text, Color color, float s)
        {
            label.fontSize = Mathf.RoundToInt(10 * s);
            label.normal.textColor = new Color(0, 0, 0, .7f);
            GUI.Label(new Rect(r.x, r.y + s, r.width, r.height), text, label);
            label.normal.textColor = color;
            GUI.Label(r, text, label);
        }

        static void Rounded(Rect r, Texture tex, Color color, float radius)
        {
            if (r.width <= 0 || r.height <= 0) return;
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0, color, 0, radius);
        }

        static void Solid(Rect r, Color color)
        {
            if (r.width <= 0 || r.height <= 0) return;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, 0);
        }

        // 위를 가리키는 화살촉(시안의 내 위치 표시) 흰 마스크. 2x2 슈퍼샘플링으로 가장자리를 부드럽게.
        static Texture2D MakeArrow(int size) =>
            // 24 단위 좌표: 꼭짓점 (12,2), 오른쪽 (20,21), 오목한 곳 (12,17), 왼쪽 (4,21).
            MakeMask(size, new Vector2(12, 2), new Vector2(20, 21), new Vector2(12, 17), new Vector2(12, 2), new Vector2(12, 17), new Vector2(4, 21));

        // 봉우리 둘이 겹친 산 모양 흰 마스크.
        static Texture2D MakePeak(int size) =>
            MakeMask(size, new Vector2(9, 3), new Vector2(17, 21), new Vector2(1, 21), new Vector2(17, 9), new Vector2(23, 21), new Vector2(11, 21));

        // 세 점씩 묶은 삼각형들을 채운 마스크. 24 단위 좌표이고 y는 위에서 아래, 텍스처 y는 아래에서 위.
        static Texture2D MakeMask(int size, params Vector2[] corners)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < 2; sy++)
                        for (int sx = 0; sx < 2; sx++)
                        {
                            var p = new Vector2((x + .25f + sx * .5f) / size * 24, 24 - (y + .25f + sy * .5f) / size * 24);
                            bool inside = false;
                            for (int k = 0; k + 2 < corners.Length; k += 3) inside |= InTriangle(p, corners[k], corners[k + 1], corners[k + 2]);
                            if (inside) hits++;
                        }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(hits * 255 / 4));
                }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
    }
}
