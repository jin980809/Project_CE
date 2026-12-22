using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 기절했을 때 화면 위쪽 가운데 상자(UI 시안 22): "— 기절 —" 제목, 상태 한 줄, 남은 초 알약.
    /// 내용은 생존자 쪽이 Core <see cref="FaintScreen"/>으로 알려 준다. SurvivalHud가 같은 오브젝트에 붙인다.
    /// </summary>
    public sealed class FaintHud : MonoBehaviour
    {
        const float Width = 200, Top = 70;
        static readonly Color RescueColor = new Color(.55f, .78f, 1f);

        private void OnGUI()
        {
            if (ProjectCE.Shared.UI.GameUi.Covered) return;
            var info = FaintScreen.Current;
            if (!info.Active) return;
            FaintScreen.MarkDrawn();
            GUI.depth = -5;
            float s = GameUi.Scale, w = Width * s, pad = 12 * s;
            bool timer = info.SecondsLeft > 0;
            float h = pad + 26 * s + 18 * s + (timer ? 30 * s : 0) + pad;
            // 시안처럼 화면 위쪽 1/4쯤.
            var box = new Rect((Screen.width - w) * .5f, Mathf.Max(Top * s, Screen.height * .18f), w, h);

            // 기절 중에는 화면 가장자리를 붉게 어둡게.
            if (Event.current.type == EventType.Repaint)
            {
                float pulse = .25f + .08f * Mathf.Sin(Time.unscaledTime * 3f);
                GameUi.Solid(new Rect(0, 0, Screen.width, Screen.height), new Color(.15f, 0, 0, pulse));
            }

            GameUi.Panel(box);
            float y = box.y + pad;
            GameUi.Title(new Rect(box.x, y, w, 26 * s), "기절", 17);
            y += 26 * s;
            GameUi.Text(new Rect(box.x + pad, y, w - pad * 2, 18 * s), info.State, 11, GameUi.Muted);
            y += 18 * s;
            if (timer)
            {
                // 남은 초 알약(시안의 [사람 아이콘 42초]).
                string seconds = Mathf.CeilToInt(info.SecondsLeft) + "초";
                float pw = GameUi.TextWidth(seconds, 13, true) + 34 * s, ph = 22 * s;
                var pill = new Rect(box.center.x - pw * .5f, y + 4 * s, pw, ph);
                var color = info.Rescue ? RescueColor : GameUi.Gold;
                if (Event.current.type == EventType.Repaint)
                {
                    GameUi.Rounded(pill, GameUi.Slot, ph * .5f);
                    GameUi.Rounded(pill, Texture2D.whiteTexture, color, ph * .5f, Mathf.Max(1, s));
                    // 남은 시간이 짧으면 깜빡인다.
                    if (info.SecondsLeft < 10 && Mathf.Repeat(Time.unscaledTime, 1f) < .5f)
                        GameUi.Rounded(pill, new Color(1, .3f, .2f, .25f), ph * .5f);
                }
                GameUi.Text(new Rect(pill.x + 12 * s, pill.y, pw - 18 * s, ph), seconds, 13, color, TextAnchor.MiddleCenter, true);
            }
            if (!string.IsNullOrEmpty(info.Note))
                GameUi.Text(new Rect(box.x - 60 * s, box.yMax + 6 * s, w + 120 * s, 18 * s), info.Note, 10, GameUi.Muted);
        }
    }
}
