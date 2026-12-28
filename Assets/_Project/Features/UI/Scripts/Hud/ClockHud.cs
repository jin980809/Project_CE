using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 왼쪽 위 시간 다이얼과 동료 상태(UI/UX 기획서 4.1 ① "시간·날씨 다이얼, 동료상태").
    /// 해·달 원판, 며칠째, 해 질 때(뜰 때)까지 남은 시간과 그 막대, 그 아래 동료 이름과 기절 여부를 그린다.
    /// 날씨는 미니맵 하늘 띠(MapHud)가 보여 준다.
    /// </summary>
    public sealed class ClockHud : MonoBehaviour
    {
        private static readonly Color DayColor = new Color(1f, .82f, .35f);
        private static readonly Color NightColor = new Color(.62f, .74f, 1f);

        private Texture2D _sun;
        private bool _loaded;

        private void OnEnable() => HudPresence.Clock = true;

        private void OnDisable() => HudPresence.Clock = false;

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered || FaintScreen.Active) return;
            if (Event.current.type != EventType.Repaint || PlayerFocus.BuildMenuOpen || IslandLoadProgress.Building) return;
            if (!_loaded)
            {
                _loaded = true;
                _sun = Resources.Load<Texture2D>("Shared/UI/Marks/Sun");
            }

            float s = GameUi.Scale, m = 12 * s;
            float y = m;
            if (WorldClock.Running)
            {
                var box = new Rect(m, y, 196 * s, 58 * s);
                HudAreas.Mark(HudAreas.Part.Clock, box);
                DrawClock(box, s);
                y = box.yMax + 6 * s;
            }

            DrawParty(new Vector2(m, y), s);
        }

        private void DrawClock(Rect box, float s)
        {
            GameUi.Panel(box);
            bool night = WorldClock.IsNight;
            float d = 40 * s;
            var dial = new Rect(box.x + 9 * s, box.center.y - d * .5f, d, d);
            // 원판: 낮은 하늘색 바탕에 해, 밤은 남색 바탕에 초승달.
            GameUi.Rounded(dial, night ? new Color(.1f, .14f, .26f) : new Color(.3f, .55f, .72f), d * .5f);
            if (night)
            {
                var moon = new Rect(dial.x + d * .22f, dial.y + d * .2f, d * .56f, d * .56f);
                GameUi.Rounded(moon, NightColor, moon.width * .5f);
                GameUi.Rounded(new Rect(moon.x + moon.width * .32f, moon.y - moon.height * .08f, moon.width, moon.height), new Color(.1f, .14f, .26f), moon.width * .5f);
            }
            else if (_sun != null)
            {
                var r = new Rect(dial.x + d * .16f, dial.y + d * .16f, d * .68f, d * .68f);
                GUI.DrawTexture(r, _sun, ScaleMode.ScaleToFit, true, 0, DayColor, 0, 0);
            }
            else
            {
                GameUi.Rounded(new Rect(dial.x + d * .25f, dial.y + d * .25f, d * .5f, d * .5f), DayColor, d * .25f);
            }
            GameUi.Rounded(dial, Texture2D.whiteTexture, GameUi.GoldLine, d * .5f, Mathf.Max(1, s));

            float x = dial.xMax + 9 * s, w = box.xMax - 10 * s - x;
            GameUi.Text(new Rect(x, box.y + 7 * s, w, 18 * s), WorldClock.Day + "일차", 13, GameUi.Gold, TextAnchor.MiddleLeft, true);
            GameUi.Text(new Rect(x, box.y + 7 * s, w, 18 * s), night ? "밤" : "낮", 11, night ? NightColor : DayColor, TextAnchor.MiddleRight, true);

            int left = Mathf.Max(0, Mathf.CeilToInt(WorldClock.Left));
            string until = (night ? "해 뜰 때까지 " : "해 질 때까지 ") + left / 60 + ":" + (left % 60).ToString("00");
            GameUi.Text(new Rect(x, box.y + 25 * s, w, 14 * s), until, 9.5f, GameUi.Muted, TextAnchor.MiddleLeft);

            // 남은 시간 막대: 낮이면 해 질 때까지, 밤이면 해 뜰 때까지 줄어든다. 1분 남으면 붉게.
            float span = night ? WorldClock.NightSeconds : WorldClock.DaySeconds;
            float t = span > 0 ? Mathf.Clamp01(WorldClock.Left / span) : 0;
            var bar = new Rect(x, box.y + 43 * s, w, 5 * s);
            GameUi.Rounded(bar, GameUi.Slot, bar.height * .5f);
            if (t > 0) GameUi.Rounded(new Rect(bar.x, bar.y, Mathf.Max(bar.height, bar.width * t), bar.height), left <= 60 ? GameUi.Danger : night ? NightColor : DayColor, bar.height * .5f);
        }

        private static void DrawParty(Vector2 at, float s)
        {
            var party = PartyMembers.All;
            if (party.Count == 0) return;
            float rowH = 20 * s, w = 196 * s;
            var box = new Rect(at.x, at.y, w, 8 * s + rowH * party.Count);
            GameUi.Panel(box, false);
            HudAreas.Mark(HudAreas.Part.Party, box);
            for (int i = 0; i < party.Count; i++)
            {
                var member = party[i];
                if (member == null) continue;
                var row = new Rect(box.x + 10 * s, box.y + 4 * s + rowH * i, w - 20 * s, rowH);
                float dot = 8 * s;
                GameUi.Rounded(new Rect(row.x, row.center.y - dot * .5f, dot, dot), member.Down ? GameUi.Danger : member.Color, dot * .5f);
                string name = string.IsNullOrEmpty(member.Name) ? "동료" : member.Name;
                GameUi.Text(new Rect(row.x + dot + 6 * s, row.y, row.width - dot - 50 * s, row.height), name, 10.5f, GameUi.Paper, TextAnchor.MiddleLeft);
                if (member.Down)
                {
                    // 쓰러진 동료는 붉은 "기절" 꼬리표가 깜빡인다(구조하러 가라는 신호).
                    float blink = .6f + .4f * Mathf.Sin(Time.unscaledTime * 6f);
                    var tag = new Rect(row.xMax - 40 * s, row.center.y - 7 * s, 40 * s, 14 * s);
                    GameUi.Rounded(tag, new Color(GameUi.Danger.r, GameUi.Danger.g, GameUi.Danger.b, .35f + .4f * blink), 7 * s);
                    GameUi.Text(tag, "기절", 9, Color.white, TextAnchor.MiddleCenter, true);
                }
            }
        }
    }
}
