using ProjectCE.Core;
using ProjectCE.Features.Survival;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 안내 줄 밑에 나란히 놓는 작은 막대: 땅에 세운 횃불(12-28 사용자: 남은 시간을 초 대신 막대로). 모닥불 연료 막대는 12-31 사용자가 뺐다.
    public sealed partial class IslandField
    {
        const float MeterWidth = 84, MeterHeight = 12, MeterGap = 16;
        const string TorchLabel = "횃불";

        // 다리 골절은 가방 창의 글자 목록이라 막대를 넣을 자리가 없어 말로 알린다.
        string FractureText => Effects.Left(SurvivorStatusEffects.Effect.Fracture) < Effects.Duration(SurvivorStatusEffects.Effect.Fracture) * .25f
            ? "부러진 다리가 거의 나았어요" : "다리가 부러졌어요";

        // center는 안내 알약의 가운데.
        void DrawMeters(Vector2 center, bool torch)
        {
            if (!torch || Event.current.type != EventType.Repaint) return;
            float s = GameUi.Scale;
            Meter(center.x - (MeterSize(TorchLabel) - MeterGap * s) * .5f, center.y + 20 * s, TorchLabel, nearTorch.Left / SurvivorTorch.BurnSeconds, nearTorch.Left < Camp.WarnSeconds);
        }

        static float MeterSize(string label) => GameUi.TextWidth(label, 11, true) + (6 + MeterWidth + MeterGap) * GameUi.Scale;

        static void Meter(float x, float y, string label, float value, bool low)
        {
            float s = GameUi.Scale, text = GameUi.TextWidth(label, 11, true);
            GameUi.Text(new Rect(x, y, text + 2 * s, MeterHeight * s), label, 11, GameUi.Paper, TextAnchor.MiddleLeft, true);
            GameUi.Gauge(new Rect(x + text + 6 * s, y, MeterWidth * s, MeterHeight * s), low ? GameSkin.Gauge.Health : GameSkin.Gauge.Progress, Mathf.Clamp01(value));
        }
    }
}
