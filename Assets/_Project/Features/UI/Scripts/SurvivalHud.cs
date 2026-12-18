using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 왼쪽 아래 생존 HUD(시안 "생존 상태 HUD 시안"의 분리안).
    /// [체력·스태미나 막대 + 상태 태그] 상자와 [허기·수분 2겹 링 + 세로 체온계] 상자를 나란히, 같은 높이로 붙인다.
    /// 씬에 ISurvivalStatus(생존 기능)가 있으면 씬을 건드리지 않아도 저절로 하나 만들어진다.
    /// </summary>
    public sealed class SurvivalHud : MonoBehaviour
    {
        [Tooltip("ISurvivalStatus를 구현한 컴포넌트. 비우면 씬에서 찾는다.")]
        [SerializeField] private MonoBehaviour _source;

        // 시안 1600x900 기준 크기를 720 높이 기준으로 0.8배 한 값.
        const float Margin = 16, Height = 112, Gap = 6, Radius = 13;
        const float RingPad = 6, RingThermoGap = 4, RingRightPad = 10;
        const float PanelPadX = 13, PanelMinWidth = 150, PanelMaxWidth = 300;
        // 아래 가운데 퀵슬롯(5칸, 58 간격 6 → 314)의 반폭과 띄울 거리. 좁은 화면에서는 왼쪽 상자를 줄여 겹치지 않게 한다.
        const float QuickbarHalf = 157, QuickbarGap = 12;
        const float HpBar = 13, StaminaBar = 8, BarGap = 7, IconSize = 13, IconGap = 6;
        // 맞았을 때 체력바 깜빡임 횟수와 붉은 테두리 두께.
        const float HitBlinks = 3, HitRing = 2.5f;
        const float TagHeight = 19, TagPad = 7, TagGap = 5, TagFont = 10, TagRows = 2, TagsGap = 8;

        static readonly Color PanelShadow = new Color(0, 0, 0, .35f);
        static readonly Color TagText = new Color(232 / 255f, 226 / 255f, 208 / 255f);

        static bool hooked;

        ISurvivalStatus status;
        SurvivalHudArt art;
        readonly List<StatusTag> tags = new List<StatusTag>();
        GUIStyle tagStyle, drainStyle;
        readonly GUIContent content = new GUIContent();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetHook() => hooked = false;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Hook()
        {
            if (!hooked)
            {
                hooked = true;
                SceneManager.sceneLoaded += (_, _) => Ensure();
                // 멀티 섬 씬은 섬을 여러 프레임에 나눠 만들며 그동안 생존 기능을 꺼 둔다(12-18). 씬이 열릴 때는 못 찾으므로 다 만든 뒤 다시 찾는다.
                ProjectCE.Core.IslandLoadProgress.Finished += Ensure;
            }
            Ensure();
        }

        // 생존 기능이 있는 씬에 HUD가 없으면 하나 붙인다.
        private static void Ensure()
        {
            if (FindAnyObjectByType<SurvivalHud>()) return;
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (behaviour is not ISurvivalStatus) continue;
                var hud = new GameObject("Survival HUD").AddComponent<SurvivalHud>();
                hud._source = behaviour;
                // 오른쪽 아래 미니맵과 N 전체 지도도 같이 붙인다(섬 지도가 없는 씬에서는 그리지 않음).
                hud.gameObject.AddComponent<MapHud>().Init((ISurvivalStatus)behaviour, hud.art);
                return;
            }
        }

        private void Awake()
        {
            art = new SurvivalHudArt();
        }

        private void OnDestroy()
        {
            art?.Dispose();
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || PlayerFocus.BuildMenuOpen) return;
            if (status == null)
            {
                status = _source as ISurvivalStatus;
                if (status == null) return;
            }
            if (!_source) return;

            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            float ringSize = Height - RingPad * 2;
            float thermoWidth = ringSize * SurvivalHudArt.ThermoAspect;
            float ringBoxWidth = RingPad + ringSize + RingThermoGap + thermoWidth + RingRightPad;
            float panelWidth = Mathf.Clamp(Screen.width * .5f / s - QuickbarHalf - QuickbarGap - Margin - Gap - ringBoxWidth, PanelMinWidth, PanelMaxWidth);

            float y = Screen.height - (Margin + Height) * s;
            var panel = new Rect(Margin * s, y, panelWidth * s, Height * s);
            var ringBox = new Rect(panel.xMax + Gap * s, y, ringBoxWidth * s, Height * s);

            DrawBox(panel, s);
            DrawBox(ringBox, s);
            DrawBars(panel, s);
            DrawRings(ringBox, s, ringSize, thermoWidth);
        }

        // 입체 상자: 아래 그림자 + 위 밝고 아래 어두운 판 + 위쪽 하이라이트, 아래쪽 어두운 선.
        void DrawBox(Rect r, float s)
        {
            float radius = Radius * s;
            Rounded(new Rect(r.x - s, r.y + 3 * s, r.width + 2 * s, r.height + 3 * s), Texture2D.whiteTexture, PanelShadow, radius + s);
            Rounded(r, art.Panel, Color.white, radius);
            Solid(new Rect(r.x + radius, r.y + s * .5f, r.width - radius * 2, Mathf.Max(1, s)), new Color(1, 1, 1, .14f));
            Solid(new Rect(r.x + radius, r.yMax - 2 * s, r.width - radius * 2, 2 * s), new Color(0, 0, 0, .45f));
        }

        void DrawBars(Rect panel, float s)
        {
            tags.Clear();
            status.GetStatusTags(tags);
            if (tagStyle == null)
            {
                tagStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Normal, padding = new RectOffset(), clipping = TextClipping.Clip };
                drainStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold, padding = new RectOffset() };
            }
            tagStyle.fontSize = Mathf.RoundToInt(TagFont * s);
            drainStyle.fontSize = Mathf.RoundToInt(8 * s);

            float left = panel.x + PanelPadX * s, width = panel.width - PanelPadX * 2 * s;
            var rows = LayoutTags(width, s);
            float barsHeight = (HpBar + BarGap + StaminaBar) * s;
            float tagsHeight = rows > 0 ? TagsGap * s + rows * TagHeight * s + (rows - 1) * TagGap * s : 0;
            float top = panel.y + (panel.height - barsHeight - tagsHeight) * .5f;

            float barLeft = left + (IconSize + IconGap) * s, barWidth = left + width - barLeft;
            // 체력
            var hpRow = new Rect(barLeft, top, barWidth, HpBar * s);
            Icon(art.Heart, SurvivalHudArt.HeartColor, new Rect(left, hpRow.center.y - IconSize * s * .5f, IconSize * s, IconSize * s));
            // 맞으면 체력바가 세 번 깜빡인다: 바 둘레의 붉은 테두리와 남은 체력 위의 흰빛. 깜빡임마다 바로 밝아졌다가 사그라진다.
            float hit = 0;
            if (status.HitFlash > 0)
            {
                float blink = Mathf.Repeat((1 - status.HitFlash) * HitBlinks, 1);
                hit = (1 - blink) * (1 - blink) * Mathf.Lerp(.5f, 1, status.HitFlash);
                float ring = HitRing * s;
                var outer = new Rect(hpRow.x - ring, hpRow.y - ring, hpRow.width + ring * 2, hpRow.height + ring * 2);
                Rounded(outer, Texture2D.whiteTexture, new Color(1, .22f, .16f, .9f * hit), outer.height * .5f);
            }
            Bar(hpRow, art.HpTrack, art.HpFill, status.Health01, Color.white, s);
            if (hit > 0) Rounded(new Rect(hpRow.x, hpRow.y, hpRow.width * Mathf.Clamp01(status.Health01), hpRow.height), Texture2D.whiteTexture, new Color(1, 1, 1, .75f * hit), hpRow.height * .5f);
            if (status.HealthFalling)
            {
                drainStyle.normal.textColor = new Color(0, 0, 0, .7f);
                GUI.Label(new Rect(hpRow.x, hpRow.y + s, hpRow.width - 6 * s, hpRow.height), "▼ 감소 중", drainStyle);
                drainStyle.normal.textColor = new Color(1, .85f, .83f);
                GUI.Label(new Rect(hpRow.x, hpRow.y, hpRow.width - 6 * s, hpRow.height), "▼ 감소 중", drainStyle);
            }
            // 스태미나: 지쳐서 못 달리는 동안은 주황빛.
            var staminaRow = new Rect(barLeft, hpRow.yMax + BarGap * s, barWidth, StaminaBar * s);
            Icon(art.Bolt, SurvivalHudArt.BoltColor, new Rect(left, staminaRow.center.y - IconSize * s * .5f, IconSize * s, IconSize * s));
            Bar(staminaRow, art.StaminaTrack, art.StaminaFill, status.Stamina01, status.Exhausted ? new Color(1, .7f, .45f) : Color.white, s);

            if (rows > 0) DrawTags(left, staminaRow.yMax + TagsGap * s, width, s);
        }

        // 홈 + 채움 + 윗부분 흰 광택 띠.
        void Bar(Rect track, Texture2D trackTex, Texture2D fillTex, float value, Color tint, float s)
        {
            float radius = track.height * .5f;
            Solid(new Rect(track.x + radius, track.yMax, track.width - radius * 2, Mathf.Max(1, s)), new Color(1, 1, 1, .1f));
            Rounded(track, trackTex, Color.white, radius);
            float w = track.width * Mathf.Clamp01(value);
            if (w <= .5f) return;
            var fill = new Rect(track.x, track.y, w, track.height);
            Rounded(fill, fillTex, tint, Mathf.Min(radius, w * .5f));
            float inset = Mathf.Min(4 * s, w * .3f);
            Rounded(new Rect(fill.x + inset, fill.y + Mathf.Max(1, s), fill.width - inset * 2, fill.height * .28f), Texture2D.whiteTexture, new Color(1, 1, 1, .4f), fill.height * .14f);
        }

        // 태그를 줄에 채워 넣고, 들어간 줄 수를 돌려준다(최대 2줄, 넘치는 태그는 다음에).
        readonly List<(int row, float x, float width)> tagPlaces = new List<(int, float, float)>();

        int LayoutTags(float width, float s)
        {
            tagPlaces.Clear();
            int row = 0;
            float x = 0;
            foreach (var tag in tags)
            {
                content.text = tag.Text;
                float w = Mathf.Min(width, tagStyle.CalcSize(content).x + TagPad * 2 * s);
                if (x > 0 && x + w > width)
                {
                    row++;
                    x = 0;
                }
                if (row >= TagRows) break;
                tagPlaces.Add((row, x, w));
                x += w + TagGap * s;
            }
            return tagPlaces.Count == 0 ? 0 : tagPlaces[tagPlaces.Count - 1].row + 1;
        }

        void DrawTags(float left, float top, float width, float s)
        {
            for (int i = 0; i < tagPlaces.Count; i++)
            {
                var (row, x, w) = tagPlaces[i];
                var tag = tags[i];
                var r = new Rect(left + x, top + row * (TagHeight + TagGap) * s, w, TagHeight * s);
                Color bg, fg;
                switch (tag.Level)
                {
                    case 4: bg = new Color(90 / 255f, 31 / 255f, 26 / 255f, .95f); fg = new Color(1, 217 / 255f, 212 / 255f); break;
                    case 3: bg = new Color(74 / 255f, 42 / 255f, 23 / 255f, .95f); fg = new Color(1, 210 / 255f, 168 / 255f); break;
                    default: bg = new Color(242 / 255f, 238 / 255f, 227 / 255f, .1f); fg = TagText; break;
                }
                Rounded(new Rect(r.x, r.y + s, r.width, r.height), Texture2D.whiteTexture, new Color(0, 0, 0, .5f), r.height * .5f);
                Rounded(r, Texture2D.whiteTexture, bg, r.height * .5f);
                Solid(new Rect(r.x + r.height * .5f, r.y + s * .5f, r.width - r.height, Mathf.Max(1, s * .8f)), new Color(1, 1, 1, .16f));
                tagStyle.normal.textColor = fg;
                GUI.Label(r, tag.Text, tagStyle);
            }
        }

        void DrawRings(Rect box, float s, float ringSize, float thermoWidth)
        {
            float px = ringSize * s;
            var ringRect = new Rect(box.x + RingPad * s, box.y + RingPad * s, px, px);
            var ringTex = art.Rings(Mathf.RoundToInt(px), status.Hunger01, status.Thirst01);
            GUI.DrawTexture(ringRect, ringTex, ScaleMode.StretchToFill, true);
            // 위쪽 틈의 아이콘: 바깥 허기(고기), 안쪽 수분(물방울).
            Icon(art.Meat, SurvivalHudArt.HungerIcon, IconRect(ringRect, SurvivalHudArt.HungerIconAt, SurvivalHudArt.HungerIconSize));
            Icon(art.Drop, SurvivalHudArt.ThirstIcon, IconRect(ringRect, SurvivalHudArt.ThirstIconAt, SurvivalHudArt.ThirstIconSize));

            var thermoRect = new Rect(ringRect.xMax + RingThermoGap * s, ringRect.y, thermoWidth * s, px);
            GUI.DrawTexture(thermoRect, art.Thermometer(Mathf.RoundToInt(px), status.BodyTemperature), ScaleMode.StretchToFill, true);
        }

        static Rect IconRect(Rect ring, Vector2 at, float size)
        {
            float w = ring.width * size;
            return new Rect(ring.x + ring.width * at.x - w * .5f, ring.y + ring.height * at.y - w * .5f, w, w);
        }

        static void Icon(Texture tex, Color color, Rect r)
        {
            GUI.DrawTexture(new Rect(r.x, r.y + Mathf.Max(1, r.height * .08f), r.width, r.height), tex, ScaleMode.StretchToFill, true, 0, new Color(0, 0, 0, .6f), 0, 0);
            GUI.DrawTexture(r, tex, ScaleMode.StretchToFill, true, 0, color, 0, 0);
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
    }
}
