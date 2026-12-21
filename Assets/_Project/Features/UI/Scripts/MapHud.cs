using ProjectCE.Core;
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
        Texture2D arrow, peak;
        GUIStyle label, title;
        bool open;

        // 밝힌 곳만 컬러 지도, 나머지는 빈 양피지로 섞은 그림(기획서 9-3, MapReveal).
        Texture2D shown, shownColor, shownBlank;
        Color32[] colorPixels, blankPixels, shownPixels;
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
            MapReveal.Shared += OnShared;
        }

        // 모닥불에서 동료 지도를 받았다: 큰 지도를 열어 새로 밝혀진 곳이 서서히 드러나는 것을 보여 준다.
        void OnShared() => open = true;

        private void OnDestroy()
        {
            MapReveal.Shared -= OnShared;
            if (arrow) Destroy(arrow);
            if (peak) Destroy(peak);
            if (shown) Destroy(shown);
        }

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
            if (keys.nKey.wasPressedThisFrame && (open || !PlayerFocus.CursorWanted)) open = !open;
            else if (open && keys.escapeKey.wasPressedThisFrame) open = false;
        }

        private void OnGUI()
        {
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
                shownColor = color;
                shownBlank = blank;
                shownSize = color.width;
                colorPixels = color.GetPixels32();
                blankPixels = blank.GetPixels32();
                shownPixels = new Color32[colorPixels.Length];
                shown = new Texture2D(shownSize, shownSize, TextureFormat.RGBA32, false)
                {
                    name = "IslandMapRevealed",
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
                }
            }
            shown.SetPixels32(shownPixels);
            shown.Apply(false, false);
        }

        // ---- 미니맵

        void DrawMini(Texture2D texture, float s)
        {
            float size = MapSize * s, pad = Pad * s;
            var box = new Rect(Screen.width - (Margin + Pad * 2 + MapSize) * s, Screen.height - (Margin + Pad * 2 + MapSize + LegendHeight) * s,
                (MapSize + Pad * 2) * s, (MapSize + Pad * 2 + LegendHeight) * s);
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

        void DrawFull(Texture2D texture, float s)
        {
            Solid(new Rect(0, 0, Screen.width, Screen.height), new Color(0, 0, 0, .55f));
            var area = island.MapArea;
            float head = 30 * s, foot = 24 * s, pad = 12 * s;
            float maxW = Screen.width * .8f, maxH = Screen.height * .82f - head - foot;
            float scale = Mathf.Min(maxW / area.width, maxH / area.height);
            var view = new Rect(0, 0, area.width * scale, area.height * scale);
            var box = new Rect((Screen.width - view.width) * .5f - pad, (Screen.height - view.height - head - foot) * .5f - pad,
                view.width + pad * 2, view.height + head + foot + pad * 2);
            view.position = new Vector2(box.x + pad, box.y + pad + head);
            DrawBox(box, s);
            title.fontSize = Mathf.RoundToInt(15 * s);
            title.normal.textColor = Paper;
            GUI.Label(new Rect(box.x + pad, box.y + pad, view.width, head - 6 * s), "섬 지도", title);
            label.alignment = TextAnchor.MiddleRight;
            Text(new Rect(box.x + pad, box.y + pad, view.width, head - 6 * s), "위가 북쪽 · N 또는 Esc로 닫기", Muted, s);
            Solid(view, Sea);
            GUI.DrawTexture(view, texture, ScaleMode.StretchToFill, false);
            Inset(view, s);
            DrawSummit(view, area, s, false);
            DrawFires(view, area, s, false);
            DrawArrow(view, area, status.Position, s);
            var legend = new Rect(view.x, view.yMax + 4 * s, view.width, foot - 4 * s);
            Rounded(new Rect(legend.x, legend.center.y - 5 * s, 10 * s, 10 * s), Texture2D.whiteTexture, FireColor, 2 * s);
            label.alignment = TextAnchor.MiddleLeft;
            Text(new Rect(legend.x + 15 * s, legend.y, 140 * s, legend.height), "켜진 모닥불", Muted, s);
            Rounded(new Rect(legend.x + 110 * s, legend.center.y - 5 * s, 10 * s, 10 * s), Texture2D.whiteTexture, OutColor, 2 * s);
            Text(new Rect(legend.x + 125 * s, legend.y, 140 * s, legend.height), "꺼진 모닥불", Muted, s);
            GUI.DrawTexture(new Rect(legend.x + 220 * s, legend.center.y - 6 * s, 12 * s, 12 * s), arrow, ScaleMode.StretchToFill, true, 0, Paper, 0, 0);
            Text(new Rect(legend.x + 237 * s, legend.y, 140 * s, legend.height), "나", Muted, s);
            if (!island.Summit.HasValue) return;
            GUI.DrawTexture(new Rect(legend.x + 270 * s, legend.center.y - 6 * s, 12 * s, 12 * s), peak, ScaleMode.StretchToFill, true, 0, Paper, 0, 0);
            Text(new Rect(legend.x + 287 * s, legend.y, 140 * s, legend.height), "산꼭대기", Muted, s);
        }

        // ---- 표시

        // 모닥불(장작을 넣는 불). 본진은 조금 크게.
        void DrawFires(Rect view, Rect world, float s, bool clip)
        {
            foreach (var fire in FireSource.All)
            {
                if (!fire.Feedable) continue;
                var p = ToScreen(view, world, fire.Position);
                if (clip && !view.Contains(p)) continue;
                float size = (fire.KeepsEmber ? HomeSize : FireSize) * s;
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
            if (clip && !view.Contains(p)) return;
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
            GUI.DrawTexture(new Rect(r.x - 1.5f * s, r.y - 1.5f * s, r.width + 3 * s, r.height + 3 * s), arrow, ScaleMode.StretchToFill, true, 0, Ink, 0, 0);
            GUI.DrawTexture(r, arrow, ScaleMode.StretchToFill, true, 0, Paper, 0, 0);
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
            label = new GUIStyle(GUI.skin.label) { padding = new RectOffset(), clipping = TextClipping.Clip };
            title = new GUIStyle(label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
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
