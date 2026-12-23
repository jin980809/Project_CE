using System.Collections.Generic;
using System.Text;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 쓰러진 원인을 Console(빌드는 Player.log)에 남긴다(12-22 사용자). 깨어나면 수치가 처음으로 돌아가고 저장도 1분마다 덮여서,
    // 기록이 없으면 왜 쓰러졌는지 나중에 알 수 없었다.
    public sealed partial class IslandField
    {
        // 로그에 같이 적을 최근 피해 개수.
        const int HurtMemory = 5;
        readonly List<(float time, string what, float amount, float left)> recentHurts = new List<(float, string, float, float)>();
        float drownedAt = float.NegativeInfinity;

        // 피해가 실제로 들어간 뒤에 부른다.
        void RememberHurt(string what, float amount)
        {
            if (recentHurts.Count >= HurtMemory) recentHurts.RemoveAt(0);
            recentHurts.Add((Time.time, what, amount, Health.Current));
        }

        // 때린 자리에서 가장 가까운 짐승 이름. 참가자 PC는 방장에게서 자리만 받으므로 이름 대신 자리로 찾는다.
        string AttackerAt(Vector3 from)
        {
            string name = null;
            float best = 3f * 3f;
            void Take(Transform body, bool dead, string label)
            {
                if (dead || body == null) return;
                float gap = (body.position - from).sqrMagnitude;
                if (gap >= best) return;
                best = gap;
                name = label;
            }
            foreach (var w in wolves) Take(w.Body, w.Dead, "늑대");
            foreach (var b in boars) Take(b.Body, b.Dead, "멧돼지");
            foreach (var s in netSharks) Take(s.Body, s.Dead, "상어");
            return name ?? (packCritters != null && AtSea(_player.position, swimming, ridingRaft != null || FieldRaft.DeckAround(_player.position) != null) ? "상어(추정)" : "알 수 없는 공격");
        }

        void LogFaint()
        {
            string cause;
            switch (Health.FaintedBy)
            {
                case SurvivorHealth.FaintReason.Hit:
                    cause = recentHurts.Count > 0 ? recentHurts[recentHurts.Count - 1].what : "피해";
                    break;
                case SurvivorHealth.FaintReason.Poison:
                    cause = "중독이 남은 체력을 모두 덮음";
                    break;
                case SurvivorHealth.FaintReason.Drain:
                    cause = Time.time - drownedAt < .1f ? "익사(숨 막힘)" : DrainCauses();
                    break;
                default:
                    cause = "이미 쓰러진 상태로 불러옴";
                    break;
            }
            var text = new StringBuilder("[기절] 원인: ").Append(cause)
                .Append($"\n포만감 {Vitals.Hunger.Current:0} · 수분 {Vitals.Thirst.Current:0} · 체온 {Vitals.Warmth.Current:0.0} · 스태미나 {Stamina.Current:0}")
                .Append($" · 출혈 {(Vitals.Bleeding ? "O" : "X")} · 중독 {(Effects.Venom ? "O" : "X")} · 골절 {(Effects.Fracture ? "O" : "X")}")
                .Append($"\n자리 {_player.position} · {(WorldClock.Running && WorldClock.IsNight ? "밤" : "낮")}");
            for (int i = recentHurts.Count - 1; i >= 0; i--)
            {
                var hurt = recentHurts[i];
                text.Append($"\n{Time.time - hurt.time:0.0}초 전 {hurt.what} -{hurt.amount:0.#} (남은 체력 {hurt.left:0.#})");
            }
            Debug.Log(text.ToString());
            recentHurts.Clear();
        }

        // 서서히 줄어 쓰러졌을 때: 그때 체력을 깎던 것을 모두 적는다.
        string DrainCauses()
        {
            var causes = new List<string>();
            void Add(float perSecond, string what)
            {
                if (perSecond > 0) causes.Add($"{what}(초당 -{perSecond:0.##})");
            }
            Add(Vitals.Thirst.HealthDrain, "목마름");
            Add(Vitals.Hunger.HealthDrain, "배고픔");
            Add(Vitals.Warmth.HealthDrain, Vitals.Cold ? "저체온" : "고체온");
            Add(Effects.HealthDrain, "출혈");
            return causes.Count > 0 ? string.Join(" + ", causes) : "서서히 줄어듦(원인 확인 안 됨)";
        }
    }
}
