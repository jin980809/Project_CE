using ProjectCE.Core;
using ProjectCE.Features.Survival;
using ProjectCE.Shared.UI;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 안내 줄 밑에 나란히 놓는 작은 막대: 모닥불 연료, 끓는 냄비, 땅에 세운 횃불(12-28 사용자: 남은 시간을 초 대신 막대로).
    public sealed partial class IslandField
    {
        const float MeterWidth = 84, MeterHeight = 12, MeterGap = 16;
        const string FuelLabel = "남은 장작";

        // 다리 골절은 가방 창의 글자 목록이라 막대를 넣을 자리가 없어 말로 알린다.
        string FractureText => Effects.Left(SurvivorStatusEffects.Effect.Fracture) < Effects.Duration(SurvivorStatusEffects.Effect.Fracture) * .25f
            ? "부러진 다리가 거의 나았어요" : "다리가 부러졌어요";

        // center는 안내 알약의 가운데.
        void DrawMeters(Vector2 center, bool fire, bool torchToo)
        {
            if (Event.current.type != EventType.Repaint) return;
            // 남은 장작은 장작을 들었거나 곧 꺼질 때만 보인다. 늘 떠 있으면 무엇인지 모를 빈 막대가 된다(12-28 피드백).
            var source = fire && campHere != null && campHere.Source.Burning && (HeldType is ResourceType held && FireSource.IsFuel(held) || campHere.Source.Fuel < Camp.WarnSeconds) ? campHere.Source : null;
            var pot = fire && campHere != null && campHere.Station.Pot.Now == CookingPot.Phase.Cooking ? campHere.Station.Pot : null;
            float width = 0;
            if (source != null) width += MeterSize(FuelLabel);
            if (pot != null) width += MeterSize(pot.Name);
            if (torchToo) width += MeterSize("횃불");
            if (width <= 0) return;
            float s = GameUi.Scale, y = center.y + 20 * s;
            float x = center.x - (width - MeterGap * s) * .5f;
            if (source != null) x = Meter(x, y, FuelLabel, source.Fuel / source.MaxFuel, source.Fuel < Camp.WarnSeconds);
            if (pot != null) x = Meter(x, y, pot.Name, pot.Progress, false);
            if (torchToo) Meter(x, y, "횃불", nearTorch.Left / SurvivorTorch.BurnSeconds, nearTorch.Left < Camp.WarnSeconds);
        }

        static float MeterSize(string label) => GameUi.TextWidth(label, 11, true) + (6 + MeterWidth + MeterGap) * GameUi.Scale;

        // 막대 하나를 그리고 다음 막대의 x를 돌려준다.
        static float Meter(float x, float y, string label, float value, bool low)
        {
            float s = GameUi.Scale, text = GameUi.TextWidth(label, 11, true);
            GameUi.Text(new Rect(x, y, text + 2 * s, MeterHeight * s), label, 11, GameUi.Paper, TextAnchor.MiddleLeft, true);
            GameUi.Gauge(new Rect(x + text + 6 * s, y, MeterWidth * s, MeterHeight * s), low ? GameSkin.Gauge.Health : GameSkin.Gauge.Progress, Mathf.Clamp01(value));
            return x + MeterSize(label);
        }
    }
}
