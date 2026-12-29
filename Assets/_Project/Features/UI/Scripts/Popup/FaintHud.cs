using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 기절 화면(12-22 다시 만듦). 상자 없이 화면이 가장자리부터 어두워지고, 위쪽에 제목·상태 한 줄·밧줄 고리 안의 남은 초를 보인다.
    /// 고리는 남은 시간만큼 줄고 10초 아래면 빨갛게 바뀐다. 기절 중에 쓸 일이 없는 HUD(체력·퀵슬롯·지도)는 각자 숨는다(FaintScreen.Active).
    /// 구조를 기다릴 수 없으면 밧줄에 매단 "사망했습니다" 판자가 떨어지고, 부활 버튼을 눌러야 되살아난다(12-22 사용자 요청).
    /// 내용은 생존자 쪽이 Core <see cref="FaintScreen"/>으로 알려 준다. SurvivalHud가 같은 오브젝트에 붙인다.
    /// </summary>
    public sealed class FaintHud : MonoBehaviour
    {
        const float FadeSeconds = .8f, HurrySeconds = 10f;
        const float RingRadius = 46f;
        const int RingSize = 192;
        static readonly Color Orange = new Color(1f, .56f, .16f);
        static readonly Color Red = new Color(1f, .3f, .2f);

        Texture2D shade, ring;
        Color32[] ringPixels;
        int ringStep = -1;
        // 기절한 동안 본 가장 긴 남은 시간 = 고리가 가득 찬 때. 전체 시간은 상황(혼자·구조 대기)마다 달라 따로 받지 않는다.
        float longest, since = -1, deadSince = -1;

        // 사망 판자가 떨어지는 시간, 버튼이 나오는 때. 버튼은 늦게 떠서 연타하던 클릭에 눌리지 않는다.
        const float DropSeconds = .4f, ButtonAt = 1.1f;

        private void Update()
        {
            // Esc 메뉴와 채팅은 버튼이 떠 있어도 열리므로 커서만 풀어 둔다.
            PlayerFocus.ReviveShown = deadSince >= 0 && Time.unscaledTime - deadSince >= ButtonAt && FaintScreen.Current.Dead && !GameUi.Covered;
        }

        private void OnDisable() => PlayerFocus.ReviveShown = false;

        private void OnGUI()
        {
            if (GameUi.Covered) return;
            var info = FaintScreen.Current;
            if (!info.Active)
            {
                since = deadSince = -1;
                longest = 0;
                return;
            }
            FaintScreen.MarkDrawn();
            // 채팅(0~1)과 이름표(2)보다 뒤: 쓰러져 있을 때 도와 달라고 말할 수 있어야 한다.
            GUI.depth = 5;
            if (info.Dead)
            {
                DrawDead(info);
                return;
            }
            deadSince = -1;
            if (Event.current.type != EventType.Repaint) return;
            float now = Time.unscaledTime, s = GameUi.Scale;
            if (since < 0) since = now;
            float show = Mathf.SmoothStep(0, 1, (now - since) / FadeSeconds);
            var old = GUI.color;

            GUI.color = new Color(1, 1, 1, show * (.94f + .06f * Mathf.Sin(now * 2.2f)));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Shade());

            GUI.color = new Color(1, 1, 1, show);
            float cx = Screen.width * .5f, y = Screen.height * .13f, w = 520 * s;
            GameUi.Text(new Rect(cx - w * .5f, y, w, 44 * s), "정신을 잃었어요", 30, GameUi.Paper, TextAnchor.MiddleCenter, true);
            y += 46 * s;
            GameUi.Text(new Rect(cx - w * .5f, y, w, 24 * s), info.State, 15, GameUi.Muted);
            y += 38 * s;

            bool timer = info.SecondsLeft > 0;
            longest = Mathf.Max(longest, info.SecondsLeft);
            bool hurry = timer && info.SecondsLeft < HurrySeconds;
            var color = hurry ? Red : Orange;
            float r = RingRadius * s;
            var center = new Vector2(cx, y + r);
            Circle(center, r * .98f, new Color(.09f, .05f, .03f, .8f));
            if (timer)
            {
                GUI.color = new Color(color.r, color.g, color.b, show);
                GUI.DrawTexture(Around(center, r * .84f), Ring(info.SecondsLeft / longest));
                GUI.color = new Color(1, 1, 1, show);
                // 마지막 10초는 1초마다 숫자가 살짝 커졌다 돌아온다.
                float beat = hurry ? 1f - Mathf.Repeat(-info.SecondsLeft, 1f) : 0f;
                GameUi.Text(Around(center, r), Mathf.CeilToInt(info.SecondsLeft).ToString(), 30 + 4 * beat * beat, hurry ? color : GameUi.Paper, TextAnchor.MiddleCenter, true);
            }
            else
            {
                // 동료가 깨우는 중: 숫자 대신 뛰는 심장. 구조받을 수 없으면 점점 느리고 약해지다 멎는다.
                var heart = Heart();
                float gone = info.Rescue ? 0 : Mathf.Clamp01((now - since) / 4f);
                float beat = Mathf.Pow(Mathf.Abs(Mathf.Sin((now - since) * (3.4f - 1.1f * gone))), 6) * (1 - gone);
                GUI.color = new Color(1, 1, 1, show * (1 - .6f * gone));
                if (heart != null) GUI.DrawTexture(Around(center, r * (.42f + .06f * beat)), heart, ScaleMode.ScaleToFit, true);
                GUI.color = new Color(1, 1, 1, show);
            }
            if (GameSkin.Bezel != null) GUI.DrawTexture(Around(center, r * 1.18f), GameSkin.Bezel, ScaleMode.StretchToFill, true);
            y += r * 2 + 22 * s;

            if (!string.IsNullOrEmpty(info.Note))
                GameUi.Text(new Rect(cx - w * .5f, y, w, 22 * s), info.Note, 12, GameUi.Muted);
            GUI.color = old;
        }

        // 12-22 피드백: 핏빛 띠·붓글씨 대신 다른 창과 같은 나무 판자와 글꼴. 판자가 밧줄에 매달려 위에서 떨어지고, 멎은 심장이 그때 깨진다.
        private void DrawDead(FaintScreen.Info info)
        {
            float now = Time.unscaledTime, s = GameUi.Scale;
            if (deadSince < 0) deadSince = now;
            float t = now - deadSince;
            var old = GUI.color;
            float cx = Screen.width * .5f, w = PanelWidth * s, h = DeadHeight(info) * s, ring = 42 * s;
            float rest = Screen.height * .46f - h * .5f;
            // 떨어지다가 밧줄 끝에서 한두 번 튀고 멈춘다.
            float fall = Mathf.Clamp01(t / DropSeconds), after = Mathf.Max(0, t - DropSeconds);
            float hit = fall < 1 ? 0 : Mathf.Exp(-after * 5f);
            float y = rest - (rest + h) * (1 - fall * fall) - 20 * s * Mathf.Abs(Mathf.Sin(after * 10f)) * hit;
            var box = new Rect(cx - w * .5f, y, w, h);
            if (Event.current.type == EventType.Repaint)
            {
                var screen = new Rect(0, 0, Screen.width, Screen.height);
                GUI.DrawTexture(screen, Shade());
                GameUi.Solid(screen, new Color(1f, .9f, .72f, .1f * hit));
                HangRope(cx - w * .36f, box.y);
                HangRope(cx + w * .36f, box.y);
                GameUi.Panel(box);

                // 기절 화면에서 뛰던 심장이 있던 밧줄 고리를 판자 위에 얹는다.
                var center = new Vector2(cx, box.y);
                Circle(center, ring * .98f, new Color(.09f, .05f, .03f, 1f));
                var heart = fall < 1 ? Heart() : BrokenHeart();
                if (heart != null) GUI.DrawTexture(Around(center, ring * (.62f + .14f * hit)), heart, ScaleMode.ScaleToFit, true);
                if (GameSkin.Bezel != null) GUI.DrawTexture(Around(center, ring * 1.18f), GameSkin.Bezel, ScaleMode.StretchToFill, true);

                GameUi.Text(new Rect(box.x, box.y + 48 * s, w, 40 * s), info.Everyone ? "모두 사망했습니다" : "사망했습니다", 28, GameUi.Paper, TextAnchor.MiddleCenter, true);
                GameUi.Text(new Rect(box.x, box.y + 86 * s, w, 18 * s), info.When, 13, GameUi.Muted);
                DrawDetails(info, box, s);
            }

            float show = Mathf.Clamp01((t - ButtonAt) / .3f);
            if (show > 0)
            {
                GUI.color = new Color(1, 1, 1, show);
                var button = new Rect(cx - 105 * s, box.yMax - 56 * s, 210 * s, 38 * s);
                if (info.Asked)
                    GameUi.Text(button, info.Everyone ? "동료를 기다리는 중  " + info.Ready + "/" + info.Total : "되살아나는 중", 13, GameUi.Muted);
                // Esc 메뉴·팝업이 위에 떠 있으면 그 클릭이 여기까지 오지 않게 한다.
                else if (GameUi.Button(button, info.State, GameUi.ButtonKind.Primary, !PlayerFocus.MenuOpen && !GamePopup.IsOpen, false, 14)) FaintScreen.Revive?.Invoke();
            }
            GUI.color = old;
        }

        // ---- 판자 안의 정보: 그때 상태, 잃는 물건, 한 줄 설명. 없는 줄은 빼고 판자를 그만큼 줄인다.

        const float PanelWidth = 330, Side = 26, TopHeight = 114, LabelHeight = 22, ChipHeight = 34, SlotSize = 42, SlotGap = 5, NoteHeight = 24;
        const int ChipsPerRow = 3, SlotsPerRow = 6;
        static readonly Color Label = new Color(.8f, .67f, .48f);

        // 급한 것부터. 피로는 하루를 보내면 늘 조금씩 걸려 있어 쓰러진 까닭을 흐리므로 뺀다. 파일 이름은 SurvivalHud의 상태 아이콘과 같다.
        static readonly (SurvivalCondition Flag, string Name, string Icon)[] Causes =
        {
            (SurvivalCondition.Bleed, "출혈", "bleed"), (SurvivalCondition.Poison, "중독", "poison"), (SurvivalCondition.Hunger, "굶주림", "hunger"),
            (SurvivalCondition.Thirst, "탈수", "thirst"), (SurvivalCondition.Cold, "추위", "cold"), (SurvivalCondition.Heat, "더위", "heat"),
            (SurvivalCondition.Fracture, "골절", "fracture"),
        };

        static int ChipCount(FaintScreen.Info info)
        {
            int n = info.Drowned ? 1 : 0;
            foreach (var cause in Causes)
                if ((info.Conditions & cause.Flag) != 0) n++;
            return n;
        }

        static float DeadHeight(FaintScreen.Info info)
        {
            int chips = ChipCount(info), lost = info.Lost?.Count ?? 0;
            float h = TopHeight;
            if (chips > 0 || lost > 0 || !string.IsNullOrEmpty(info.Note)) h += 12;
            if (chips > 0) h += LabelHeight + Mathf.CeilToInt(chips / (float)ChipsPerRow) * ChipHeight + 6;
            if (lost > 0) h += LabelHeight + SlotSize + 8;
            if (!string.IsNullOrEmpty(info.Note)) h += NoteHeight;
            return h + 66;
        }

        static void DrawDetails(FaintScreen.Info info, Rect box, float s)
        {
            int chips = ChipCount(info), lost = info.Lost?.Count ?? 0;
            if (chips == 0 && lost == 0 && string.IsNullOrEmpty(info.Note)) return;
            float x = box.x + Side * s, w = box.width - Side * 2 * s, y = box.y + TopHeight * s;
            GameUi.RopeLine(x, y, w);
            y += 12 * s;
            if (chips > 0)
            {
                GameUi.Text(new Rect(x, y, w, LabelHeight * s), "그때 상태", 12, Label, TextAnchor.MiddleLeft);
                y += LabelHeight * s;
                int i = 0;
                if (info.Drowned) Chip(i++, "Shared/UI/Marks/Drop", "물에 빠짐");
                foreach (var cause in Causes)
                    if ((info.Conditions & cause.Flag) != 0) Chip(i++, "Shared/UI/Status/sh_ico_" + cause.Icon, cause.Name);
                y += Mathf.CeilToInt(chips / (float)ChipsPerRow) * ChipHeight * s + 6 * s;
            }
            if (lost > 0)
            {
                GameUi.Text(new Rect(x, y, w, LabelHeight * s), "떨어뜨린 물건", 12, Label, TextAnchor.MiddleLeft);
                y += LabelHeight * s;
                // 한 줄에 다 안 들어가면 마지막 칸 자리에 남은 종류 수를 적는다.
                int shown = lost > SlotsPerRow ? SlotsPerRow - 1 : lost;
                for (int i = 0; i < shown; i++)
                {
                    var slot = new Rect(x + i * (SlotSize + SlotGap) * s, y, SlotSize * s, SlotSize * s);
                    GameUi.Well(slot);
                    var icon = Icon("InventoryIcons/" + info.Lost[i].Key) ?? Icon("InventoryIcons/" + RawMeats.Original(info.Lost[i].Key));
                    if (icon != null) GUI.DrawTexture(new Rect(slot.x + 6 * s, slot.y + 5 * s, slot.width - 12 * s, slot.height - 12 * s), icon, ScaleMode.ScaleToFit, true);
                    GameUi.Text(new Rect(slot.x, slot.yMax - 16 * s, slot.width - 5 * s, 14 * s), info.Lost[i].Value.ToString(), 11, GameUi.Paper, TextAnchor.MiddleRight, true);
                }
                if (lost > shown)
                    GameUi.Text(new Rect(x + shown * (SlotSize + SlotGap) * s, y, SlotSize * s, SlotSize * s), "+" + (lost - shown), 14, GameUi.Paper, TextAnchor.MiddleCenter, true);
                y += (SlotSize + 8) * s;
            }
            if (!string.IsNullOrEmpty(info.Note)) GameUi.Text(new Rect(x, y, w, NoteHeight * s), info.Note, 12, Label);

            void Chip(int i, string path, string name)
            {
                float cell = w / ChipsPerRow, d = 26 * s;
                var at = new Rect(x + i % ChipsPerRow * cell, y + i / ChipsPerRow * ChipHeight * s, d, d);
                GameUi.Rounded(at, new Color(.08f, .043f, .024f, .9f), d * .5f);
                var icon = Icon(path);
                if (icon != null) GUI.DrawTexture(new Rect(at.x + 4 * s, at.y + 4 * s, d - 8 * s, d - 8 * s), icon, ScaleMode.ScaleToFit, true);
                GameUi.Text(new Rect(at.xMax + 6 * s, at.y, cell - d - 6 * s, d), name, 13, GameUi.Paper, TextAnchor.MiddleLeft);
            }
        }

        // 없는 그림도 null로 기억해 매 프레임 다시 찾지 않는다.
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

        static Texture2D Icon(string path)
        {
            if (!icons.TryGetValue(path, out var icon)) icons[path] = icon = Resources.Load<Texture2D>(path);
            return icon;
        }

        // 화면 위 끝에서 판자까지 내려온 밧줄.
        static void HangRope(float x, float bottom)
        {
            if (bottom <= 0) return;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(90, new Vector2(x, 0));
            GameUi.RopeLine(x, 0, bottom);
            GUI.matrix = matrix;
        }

        private void OnDestroy()
        {
            if (shade != null) Destroy(shade);
            if (ring != null) Destroy(ring);
        }

        static Texture2D heartIcon, brokenIcon;

        static Texture2D BrokenHeart() => brokenIcon != null ? brokenIcon : brokenIcon = Resources.Load<Texture2D>("Shared/UI/Marks/HeartBroken");

        static Texture2D Heart() => heartIcon != null ? heartIcon : heartIcon = Resources.Load<Texture2D>("Shared/UI/Marks/Heart");

        static Rect Around(Vector2 center, float half) => new Rect(center.x - half, center.y - half, half * 2, half * 2);

        static void Circle(Vector2 center, float radius, Color color) => GameUi.Rounded(Around(center, radius), color, radius);

        // 밤바다 같은 짙은 남색. 붉게 하면 공포 게임처럼 보인다(12-22 피드백).
        // 쓰러진 캐릭터가 보이게 가운데는 덜 어둡고 가장자리로 갈수록 어둡다.
        Texture2D Shade()
        {
            if (shade != null) return shade;
            const int size = 128;
            shade = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[size * size];
            for (int i = 0; i < pixels.Length; i++)
            {
                float x = (i % size + .5f) / size * 2 - 1, y = (i / size + .5f) / size * 2 - 1;
                float k = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.1f, 1.15f, Mathf.Sqrt(x * x + y * y)));
                pixels[i] = Color.Lerp(new Color(.03f, .05f, .075f, .45f), new Color(.012f, .02f, .035f, .95f), k);
            }
            shade.SetPixels(pixels);
            shade.Apply(false, true);
            return shade;
        }

        // 12시부터 시계 방향으로 남은 만큼 찬 고리(흰색, 그릴 때 색을 입힌다). 1/256 넘게 바뀔 때만 다시 칠한다.
        Texture2D Ring(float left01)
        {
            int step = Mathf.RoundToInt(Mathf.Clamp01(left01) * 256);
            if (ring != null && step == ringStep) return ring;
            if (ring == null)
            {
                ring = new Texture2D(RingSize, RingSize, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                ringPixels = new Color32[RingSize * RingSize];
            }
            ringStep = step;
            const float mid = .92f, half = .06f, px = 2f / RingSize;
            float left = step / 256f;
            for (int i = 0; i < ringPixels.Length; i++)
            {
                float x = (i % RingSize + .5f) / RingSize * 2 - 1, y = (i / RingSize + .5f) / RingSize * 2 - 1;
                float cover = Mathf.Clamp01((half - Mathf.Abs(Mathf.Sqrt(x * x + y * y) - mid)) / px + .5f);
                float turn = Mathf.Repeat(Mathf.Atan2(x, y) / (Mathf.PI * 2), 1f);
                float filled = left <= 0 ? 0 : Mathf.Clamp01((left - turn) * Mathf.PI * 2 * mid / px + .5f);
                ringPixels[i] = new Color32(255, 255, 255, (byte)(255 * cover * Mathf.Lerp(.16f, 1f, filled)));
            }
            ring.SetPixels32(ringPixels);
            ring.Apply(false);
            return ring;
        }
    }
}
