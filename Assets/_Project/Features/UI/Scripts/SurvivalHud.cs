using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 왼쪽 아래 생존 HUD(인게임 시안 13): 체력·스태미나 막대 두 줄을 리소스 창 프레임(Shared GameSkin) 안에 그린다.
    /// 12-21 결정(상태이상·HUD 변경 전달)의 상태이상 8종을 이 상자 그대로 색만 바꿔 보여 준다(사용자 요청: 예전 HUD에 색만 다르게).
    /// - HP 막대: 평소 초록, 출혈이면 버건디. 중독은 지금 HP 끝에 보라 빗금 칸.
    /// - 스태미나 막대: 평소 노랑, 골절 흰색 + 금 무늬, 저체온 하늘색 + 테두리 떨림, 고체온 주황 + 테두리.
    ///   오른쪽 끝부터 피로(회청)·허기(황토)·탈수(모래색) 빗금 칸이 최대치를 막는다.
    /// - 걸린 상태는 글자 대신 상자 위에 색 동그라미 아이콘으로 띄우고, 걸리는 순간 튀어나온다(그림은 CastEmberStatusHud 패키지).
    /// 씬에 ISurvivalStatus(생존 기능)가 있으면 씬을 건드리지 않아도 저절로 하나 만들어진다.
    /// </summary>
    public sealed class SurvivalHud : MonoBehaviour
    {
        [Tooltip("ISurvivalStatus를 구현한 컴포넌트. 비우면 씬에서 찾는다.")]
        [SerializeField] private MonoBehaviour _source;

        // 720 높이 기준 크기. 12-21 피드백: 줄 이름 글자를 빼고 아이콘만 두면서 상자 폭도 줄였다.
        // 12-22: 아래 HUD(이 상자·퀵슬롯·가방 그림)는 아래 여백 20, 높이 68, 사이 24로 줄을 맞춘다. 퀵슬롯은 Inventory의 Quickbar와 값만 맞춘다.
        const float Margin = 20, Height = 68;
        const float PanelPadX = 16, PanelMinWidth = 200, PanelMaxWidth = 340;
        // 아래 가운데 퀵슬롯의 반폭과 띄울 거리. 좁은 화면에서는 상자를 줄여 겹치지 않게 한다.
        const float QuickbarHalf = 290.5f, QuickbarGap = 24; // 퀵슬롯 10칸(52칸·5틈 + 테두리) 반폭
        const float BarHeight = 18, BarGap = 10, IconSize = 16, IconGap = 8;
        // 맞았을 때 체력바 깜빡임 횟수와 붉은 테두리 두께.
        const float HitBlinks = 3, HitRing = 2.5f;
        // 상태 아이콘(1080 기준 34px ≈ 720 기준 23)과 줄 간격, 상자와의 거리, HP 묶음과 스태미나 묶음 사이.
        const float BadgeSize = 23, BadgeGap = 4, BadgesGap = 6, GroupGap = 10;
        // 막는 칸이 걸려 있는 동안 보이는 가장 좁은 너비, 그림이 보이기 시작하는 너비.
        // 12-31: 막는 양이 수치를 따라 끝까지 늘어나므로 다 합친 한도(90%)를 없애고, 막 걸렸을 때 실제보다 넓어 보이지 않게 줄였다.
        const float MinBlock = .015f, BlockIconMin = .05f;
        const float HatchTile = 21, CrackTile = 32, OutlineWidth = 2, ShakeStep = .09f, ShakeAmount = 1;
        const float Follow = 20, ColorFollow = 10, PopTime = .6f;

        // 12-21 전달 3장의 색.
        static readonly Color HpColor = Hex(0x2ecc71), BleedColor = Hex(0x7a1c2e);
        static readonly Color StaminaColor = Hex(0xf1c40f), FractureColor = Hex(0xf5f7fa), ColdColor = Hex(0x4fc3f7), HeatColor = Hex(0xff6b35);
        static readonly Color ColdOutline = Hex(0x38bdf8), HeatOutline = Hex(0xff6b35);
        static readonly Color CrackTint = new Color32(15, 23, 42, 122);
        static readonly Color PoisonDark = Hex(0x5b2a70), PoisonLight = Hex(0x8e44ad);
        static readonly Color FatigueDark = Hex(0x37474f), FatigueLight = Hex(0x546e7a);
        static readonly Color HungerDark = Hex(0x7a5a07), HungerLight = Hex(0xb8860b);
        static readonly Color ThirstDark = Hex(0x8f845e), ThirstLight = Hex(0xc2b280);

        // 상태 8종과 포만감 상태(SurvivalCondition 순서, 포만감 상태는 허기 그림에 초록 바탕): 그림 이름, 아이콘 동그라미 색, 그림을 어둡게 칠할지.
        static readonly SurvivalCondition[] Kinds =
        {
            SurvivalCondition.Bleed, SurvivalCondition.Poison, SurvivalCondition.Fracture, SurvivalCondition.Cold,
            SurvivalCondition.Heat, SurvivalCondition.Fatigue, SurvivalCondition.Hunger, SurvivalCondition.Thirst,
            SurvivalCondition.Sated,
        };
        static readonly string[] Keys = { "bleed", "poison", "fracture", "cold", "heat", "fatigue", "hunger", "thirst", "hunger" };
        static readonly int[] BadgeHex = { 0xb8324a, 0x9b59b6, 0xf5f7fa, 0x4fc3f7, 0xff6b35, 0x78909c, 0xd4a017, 0xc2b280, 0x4caf50 };
        static readonly bool[] DarkGlyph = { false, false, true, false, false, false, false, true, false };
        static readonly int[] HpRow = { 0, 1 }, StRow = { 2, 3, 4, 5, 6, 7, 8 };
        const int Poison = 1, Fatigue = 5, Hunger = 6, Thirst = 7;

        static bool hooked;

        ISurvivalStatus status;
        SurvivalHudArt art;
        readonly Texture2D[] icons = new Texture2D[9];
        Texture2D circle, ring, hatch, crack, gloss;

        // 화면에 지금 그려진 값(목표를 부드럽게 따라간다).
        float hp, poison, mending, st, fatigue, hunger, thirst, lastTime = -1;
        Color hpColor = HpColor, stColor = StaminaColor;
        readonly bool[] shown = new bool[9];
        readonly float[] pop = new float[9];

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
                // 오른쪽 아래 둥근 미니맵(낮밤 표시 포함)과 N 전체 지도도 같이 붙인다(섬 지도가 없는 씬에서는 그리지 않음).
                hud.gameObject.AddComponent<MapHud>().Init((ISurvivalStatus)behaviour, hud.art);
                // Esc 메뉴, 팝업(숏·클로즈), 기절 상자도 같이 붙인다(모양은 Shared GameUi).
                hud.gameObject.AddComponent<PauseMenu>();
                hud.gameObject.AddComponent<PopupHud>();
                hud.gameObject.AddComponent<FaintHud>();
                // 침대에서 잘 때 어두워지는 화면(12-23).
                hud.gameObject.AddComponent<SleepHud>();
                // 시안 13에는 왼쪽 위 시간 다이얼이 없어서 ClockHud는 붙이지 않는다. 낮밤은 미니맵 테두리에 해·달로 보여 준다.
                return;
            }
        }

        private void Awake()
        {
            art = new SurvivalHudArt();
            for (int i = 0; i < Keys.Length; i++) icons[i] = Load("sh_ico_" + Keys[i]);
            circle = Load("sh_badge_circle");
            ring = Load("sh_badge_ring");
            hatch = Load("sh_tile_hatch");
            crack = Load("sh_tile_crack");
            // 빗금·금 무늬는 칸 너비만큼 되풀이해 깐다.
            if (hatch) hatch.wrapMode = TextureWrapMode.Repeat;
            if (crack) crack.wrapMode = TextureWrapMode.Repeat;
            // 시안 채움(GameSkin.Gauge)은 색이 칠해진 그림이라 다른 색으로 못 바꾼다. 같은 윗면 광택을 흰 그라데이션으로 만들어 색을 입힌다.
            gloss = GameUi.Vertical(Color.white, new Color(.88f, .88f, .88f), new Color(.7f, .7f, .7f));
        }

        static Texture2D Load(string name) => Resources.Load<Texture2D>("Shared/UI/Status/" + name);

        private void OnDestroy()
        {
            art?.Dispose();
            if (gloss) Destroy(gloss);
        }

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered || ProjectCE.Core.FaintScreen.Active) return;
            if (Event.current.type != EventType.Repaint || PlayerFocus.BuildMenuOpen) return;
            if (status == null)
            {
                status = _source as ISurvivalStatus;
                if (status == null) return;
            }
            if (!_source) return;

            float now = Time.unscaledTime;
            bool instant = lastTime < 0;
            float dt = instant ? 0 : Mathf.Min(.1f, now - lastTime);
            lastTime = now;
            var conditions = status.Conditions;
            Follow01(conditions, dt, instant);

            float s = GameUi.Scale;
            // 아래 가운데 퀵슬롯과 겹치지 않을 만큼만 넓힌다(시안 13: 막대 두 줄 상자).
            float panelWidth = Mathf.Clamp(Screen.width * .5f / s - QuickbarHalf - QuickbarGap - Margin, PanelMinWidth, PanelMaxWidth);
            var panel = new Rect(Margin * s, Screen.height - (Margin + Height) * s, panelWidth * s, Height * s);

            // 말풍선이 비켜 갈 자리. 상자 위 상태이상 그림이 있으면 그것까지.
            float badges = conditions != 0 ? (BadgesGap + BadgeSize) * s : 0;
            HudAreas.Mark(HudAreas.Part.Vitals, new Rect(panel.x, panel.y - badges, panel.width, panel.height + badges));
            GameUi.Panel(panel);
            DrawBars(panel, conditions, s);
            DrawBadges(panel, conditions, s);
        }

        // 막대 값과 색이 목표를 부드럽게 따라가게 한다.
        void Follow01(SurvivalCondition c, float dt, bool instant)
        {
            float hpN = Mathf.Clamp01(status.Health01);
            float poisonN = Mathf.Clamp(status.PoisonCover01, 0, hpN);
            float f = Block(c, SurvivalCondition.Fatigue, status.FatigueBlock01);
            float h = Block(c, SurvivalCondition.Hunger, status.HungerBlock01);
            float t = Block(c, SurvivalCondition.Thirst, status.ThirstBlock01);
            float total = f + h + t;
            if (total > 1)
            {
                f /= total; h /= total; t /= total;
            }
            bool cold = Has(c, SurvivalCondition.Cold), heat = Has(c, SurvivalCondition.Heat) && !cold;
            Color hpTarget = Has(c, SurvivalCondition.Bleed) ? BleedColor : HpColor;
            Color stTarget = Has(c, SurvivalCondition.Fracture) ? FractureColor : cold ? ColdColor : heat ? HeatColor : StaminaColor;

            float mendN = Mathf.Clamp(status.Mending01, 0, 1 - hpN);
            float a = instant ? 1 : 1 - Mathf.Exp(-Follow * dt);
            float b = instant ? 1 : 1 - Mathf.Exp(-ColorFollow * dt);
            hp = Mathf.Lerp(hp, hpN, a);
            poison = Mathf.Lerp(poison, poisonN, a);
            mending = Mathf.Lerp(mending, mendN, a);
            st = Mathf.Lerp(st, Mathf.Clamp01(status.Stamina01), a);
            fatigue = Mathf.Lerp(fatigue, f, a);
            hunger = Mathf.Lerp(hunger, h, a);
            thirst = Mathf.Lerp(thirst, t, a);
            hpColor = Color.Lerp(hpColor, hpTarget, b);
            stColor = Color.Lerp(stColor, stTarget, b);

            for (int i = 0; i < Kinds.Length; i++)
            {
                bool on = Has(c, Kinds[i]);
                if (on != shown[i])
                {
                    shown[i] = on;
                    pop[i] = instant ? PopTime : 0;
                }
                if (on) pop[i] = Mathf.Min(PopTime, pop[i] + dt);
            }
        }

        static bool Has(SurvivalCondition c, SurvivalCondition kind) => (c & kind) != 0;

        static float Block(SurvivalCondition c, SurvivalCondition kind, float amount01) => Has(c, kind) ? Mathf.Max(MinBlock, Mathf.Clamp01(amount01)) : 0;

        void DrawBars(Rect panel, SurvivalCondition c, float s)
        {
            float left = panel.x + PanelPadX * s, right = panel.xMax - PanelPadX * s;
            float gaugeLeft = left + (IconSize + IconGap) * s, gaugeWidth = right - gaugeLeft;
            float rowsHeight = (BarHeight * 2 + BarGap) * s;
            float top = panel.center.y - rowsHeight * .5f;

            var hpRow = new Rect(gaugeLeft, top, gaugeWidth, BarHeight * s);
            var stRow = new Rect(gaugeLeft, hpRow.yMax + BarGap * s, gaugeWidth, BarHeight * s);
            Row(left, hpRow, art.Heart, SurvivalHudArt.HeartColor, s);
            Row(left, stRow, art.Bolt, SurvivalHudArt.BoltColor, s);

            // 체력: 맞으면 막대 둘레의 붉은 테두리와 남은 체력 위의 흰빛이 세 번 깜빡인다.
            float hit = 0;
            if (status.HitFlash > 0)
            {
                float blink = Mathf.Repeat((1 - status.HitFlash) * HitBlinks, 1);
                hit = (1 - blink) * (1 - blink) * Mathf.Lerp(.5f, 1, status.HitFlash);
                float ring = HitRing * s;
                var outer = new Rect(hpRow.x - ring, hpRow.y - ring, hpRow.width + ring * 2, hpRow.height + ring * 2);
                GameUi.Rounded(outer, new Color(1, .22f, .16f, .9f * hit), outer.height * .5f);
            }
            GameUi.GaugeTrack(hpRow);
            var hpInner = GameUi.GaugeInner(hpRow);
            float shownPoison = Mathf.Min(poison, hp), green = Mathf.Max(0, hp - shownPoison);
            Fill(hpInner, 0, green, hpColor);
            if (hit > 0) Fill(hpInner, 0, green, new Color(1, 1, 1, .45f * hit));
            // 먹은 음식으로 앞으로 찰 만큼은 지금 체력 뒤에 연하게 미리 보인다(12-31).
            Fill(hpInner, hp, hp + mending, new Color(HpColor.r, HpColor.g, HpColor.b, .38f));
            Hatched(hpInner, green, green + shownPoison, PoisonDark, PoisonLight, Poison, s);

            // 스태미나: 오른쪽 끝부터 피로·허기·탈수 칸, 그 왼쪽까지만 찬다. 저체온이면 막대째 떨고, 체온 이상이면 색 테두리.
            bool fracture = Has(c, SurvivalCondition.Fracture), cold = Has(c, SurvivalCondition.Cold), heat = Has(c, SurvivalCondition.Heat) && !cold;
            if (cold) stRow.x += (Mathf.FloorToInt(Time.unscaledTime / ShakeStep) % 2) * ShakeAmount * s;
            if (cold || heat)
            {
                float w = OutlineWidth * s;
                var outer = new Rect(stRow.x - w, stRow.y - w, stRow.width + w * 2, stRow.height + w * 2);
                GameUi.Rounded(outer, Texture2D.whiteTexture, cold ? ColdOutline : HeatOutline, outer.height * .5f, w);
            }
            GameUi.GaugeTrack(stRow);
            var stInner = GameUi.GaugeInner(stRow);
            float end = 1;
            Hatched(stInner, end - fatigue, end, FatigueDark, FatigueLight, Fatigue, s); end -= fatigue;
            Hatched(stInner, end - hunger, end, HungerDark, HungerLight, Hunger, s); end -= hunger;
            Hatched(stInner, end - thirst, end, ThirstDark, ThirstLight, Thirst, s); end -= thirst;
            float filled = Mathf.Min(st, Mathf.Max(0, end));
            Fill(stInner, 0, filled, stColor);
            if (fracture && crack) Tiled(stInner, 0, filled, crack, CrackTint, CrackTile * s);
        }

        // 줄 이름은 글자 없이 아이콘(하트·번개)만 둔다(12-21 피드백).
        static void Row(float left, Rect gauge, Texture2D icon, Color color, float s)
        {
            float d = IconSize * s;
            Icon(icon, color, new Rect(left, gauge.center.y - d * .5f, d, d));
        }

        // 홈 안쪽의 from~to 구간을 광택 있는 색으로 채운다. 막대 전체 길이로 그린 것에서 잘라 내서 막대 양끝만 둥글다.
        void Fill(Rect inner, float from01, float to01, Color color)
        {
            if (!Clip(inner, from01, to01, out var local)) return;
            GUI.DrawTexture(local, gloss ? gloss : Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, local.height * .5f);
            GUI.EndClip();
        }

        // 빗금 칸: 어두운 바탕 + 밝은 빗금 + 왼쪽 경계선 + 넓으면 가운데 그림.
        void Hatched(Rect inner, float from01, float to01, Color dark, Color light, int icon, float s)
        {
            if (to01 - from01 < .003f) return;
            Fill(inner, from01, to01, dark);
            if (hatch) Tiled(inner, from01, to01, hatch, light, HatchTile * s);
            float x = inner.x + inner.width * from01;
            GameUi.Solid(new Rect(x, inner.y, Mathf.Max(1, s), inner.height), new Color(0, 0, 0, .45f));
            float d = inner.height + 2 * s;
            if (to01 - from01 < BlockIconMin || icons[icon] == null || inner.width * (to01 - from01) < d + 4 * s) return;
            float cx = inner.x + inner.width * (from01 + to01) * .5f;
            Icon(icons[icon], Color.white, new Rect(cx - d * .5f, inner.center.y - d * .5f, d, d));
        }

        static void Tiled(Rect inner, float from01, float to01, Texture tex, Color tint, float tile)
        {
            if (tile <= 0 || !Clip(inner, from01, to01, out var local)) return;
            var before = GUI.color;
            GUI.color = tint;
            // 홈 왼쪽 끝을 기준으로 깔아서 칸이 움직여도 무늬가 따라 미끄러지지 않는다.
            GUI.DrawTextureWithTexCoords(local, tex, new Rect(0, 0, local.width / tile, local.height / tile), true);
            GUI.color = before;
            GUI.EndClip();
        }

        // from~to 구간만 보이게 자르고, 잘린 영역 안에서의 홈 안쪽 위치를 돌려준다. true면 부르는 쪽이 EndClip.
        static bool Clip(Rect inner, float from01, float to01, out Rect local)
        {
            from01 = Mathf.Clamp01(from01);
            to01 = Mathf.Clamp(to01, from01, 1);
            local = default;
            if (inner.width * (to01 - from01) <= .5f) return false;
            var clip = new Rect(inner.x + inner.width * from01, inner.y, inner.width * (to01 - from01), inner.height);
            GUI.BeginClip(clip);
            local = new Rect(inner.x - clip.x, 0, inner.width, inner.height);
            return true;
        }

        // 상자 위 왼쪽부터 HP 상태(출혈·중독), 조금 띄우고 스태미나 상태. 그림자 + 색 원 + 흰 테두리 + 그림.
        void DrawBadges(Rect panel, SurvivalCondition c, float s)
        {
            float size = BadgeSize * s, centerY = panel.y - BadgesGap * s - size * .5f;
            float x = panel.x;
            bool any = false;
            foreach (int i in HpRow) Badge(i, c, ref x, ref any, centerY, size, s);
            if (any) x += (GroupGap - BadgeGap) * s;
            foreach (int i in StRow) Badge(i, c, ref x, ref any, centerY, size, s);
        }

        void Badge(int i, SurvivalCondition c, ref float x, ref bool any, float centerY, float size, float s)
        {
            if (!Has(c, Kinds[i])) return;
            any = true;
            float d = size * PopScale(pop[i] / PopTime);
            var center = new Vector2(x + size * .5f, centerY);
            x += size + BadgeGap * s;
            if (d <= .5f) return;
            var r = new Rect(center.x - d * .5f, center.y - d * .5f, d, d);
            float sh = 3 * s * d / size;
            if (circle)
            {
                GUI.DrawTexture(new Rect(r.x - sh * .5f, r.y - sh * .5f + s, d + sh, d + sh), circle, ScaleMode.StretchToFill, true, 0, new Color(0, 0, 0, .5f), 0, 0);
                GUI.DrawTexture(r, circle, ScaleMode.StretchToFill, true, 0, Hex(BadgeHex[i]), 0, 0);
            }
            else GameUi.Rounded(r, Hex(BadgeHex[i]), d * .5f);
            if (ring) GUI.DrawTexture(r, ring, ScaleMode.StretchToFill, true, 0, new Color(1, 1, 1, .92f), 0, 0);
            if (icons[i] == null) return;
            float g = d * .58f;
            GUI.DrawTexture(new Rect(center.x - g * .5f, center.y - g * .5f, g, g), icons[i], ScaleMode.ScaleToFit, true, 0, DarkGlyph[i] ? Hex(0x222222) : Color.white, 0, 0);
        }

        // 0 → 1.4(60%) → 1로 튀어나오는 크기.
        static float PopScale(float t)
        {
            t = Mathf.Clamp01(t);
            if (t < .6f) return Mathf.SmoothStep(0, 1.4f, t / .6f);
            return Mathf.Lerp(1.4f, 1, Mathf.SmoothStep(0, 1, (t - .6f) / .4f));
        }

        static void Icon(Texture tex, Color color, Rect r)
        {
            if (tex == null) return;
            GUI.DrawTexture(new Rect(r.x, r.y + Mathf.Max(1, r.height * .08f), r.width, r.height), tex, ScaleMode.ScaleToFit, true, 0, new Color(0, 0, 0, .6f), 0, 0);
            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit, true, 0, color, 0, 0);
        }

        static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
    }
}
