using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.UI
{
    /// <summary>
    /// 침대에서 잘 때 화면을 서서히 어둡게 하고, 아침이 되면 다시 밝힌다(12-23, 어두운 정도는 <see cref="NightSleep.Dark"/>).
    /// 멀티에서 아직 안 자는 사람이 있으면 몇 명이 자는지 보인다. SurvivalHud가 같은 오브젝트에 붙인다.
    /// </summary>
    public sealed class SleepHud : MonoBehaviour
    {
        private void OnGUI()
        {
            float dark = NightSleep.Dark;
            if (dark <= 0f || GameUi.Covered || Event.current.type != EventType.Repaint) return;
            // 채팅·이름표보다 뒤(기절 화면과 같은 까닭): 남을 기다리는 동안 말할 수 있어야 한다.
            GUI.depth = 5;
            var old = GUI.color;
            GUI.color = new Color(.01f, .015f, .04f, Mathf.SmoothStep(0f, 1f, dark));
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = old;
            if (!NightSleep.Mine || NightSleep.Needed <= 1 || NightSleep.Everyone) return;
            float s = GameUi.Scale, w = 520 * s, x = (Screen.width - w) * .5f, y = Screen.height * .36f;
            GUI.color = new Color(1, 1, 1, Mathf.InverseLerp(.2f, .5f, dark));
            GameUi.Text(new Rect(x, y, w, 40 * s), $"{NightSleep.Needed}명 중 {NightSleep.Asleep}명이 자고 있어요", 24, GameUi.Paper, TextAnchor.MiddleCenter, true);
            GameUi.Text(new Rect(x, y + 42 * s, w, 24 * s), "모두 누우면 아침이 와요", 15, GameUi.Muted);
            GUI.color = old;
        }
    }
}
