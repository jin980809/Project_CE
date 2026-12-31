#if UNITY_EDITOR
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 테스트용 상태 이상·포만감·수분 바꾸기(에디터 메뉴 ProjectCE > Test > 상태 이상·허기·수분). 빌드에는 들어가지 않는다.
    public sealed partial class IslandField
    {
        // 저체온·고체온 경계를 이만큼(°C) 넘겨 둔다. 너무 가까우면 걸리자마자 풀린다.
        const float DebugTemperaturePast = .7f;

        /// <summary>지금 바꿀 수 있는지. 생존자가 없거나 기절했으면 false.</summary>
        public bool DebugVitalsReady => _player != null && !Health.Fainted;

        public SurvivalCondition DebugConditions => Vitals.Conditions;
        public float DebugHunger => Hunger.Current;
        public float DebugThirst => Thirst.Current;
        public float DebugTemperature => Vitals.Warmth.Current;

        /// <summary>출혈·중독·골절의 남은 시간(초). 시간이 정해지지 않은 상태는 0.</summary>
        public float DebugSecondsLeft(SurvivalCondition condition) => TimedEffect(condition) is { } effect ? Effects.Left(effect) : 0;

        /// <summary>상태 이상 하나를 건다(on) 또는 없앤다. 허기·탈수는 수치로 정해지므로 DebugSetNeeds를 쓴다.</summary>
        public void DebugCondition(SurvivalCondition condition, bool on)
        {
            if (!DebugVitalsReady) return;
            if (TimedEffect(condition) is { } effect)
            {
                if (on) Effects.Apply(effect);
                else Effects.Clear(effect);
            }
            else if (condition == SurvivalCondition.Cold || condition == SurvivalCondition.Heat)
            {
                var rules = Vitals.Tuning;
                if (!on) Vitals.Warmth.Restore(rules.StartTemperature);
                else Vitals.Warmth.Restore(condition == SurvivalCondition.Cold ? rules.HypothermiaAt - DebugTemperaturePast : rules.HyperthermiaAt + DebugTemperaturePast);
            }
            else if (condition == SurvivalCondition.Fatigue) Vitals.DebugFatigue(on ? Vitals.Tuning.FatigueWarn : 0);
            else return;
            DebugVitalsCount++;
        }

        /// <summary>포만감·수분을 이 값(0~120)으로 맞춘다.</summary>
        public void DebugSetNeeds(float hunger, float thirst)
        {
            if (!DebugVitalsReady) return;
            Hunger.Reset(hunger);
            Thirst.Reset(thirst);
            DebugVitalsCount++;
        }

        public float DebugFatigue => Vitals.Fatigue;

        /// <summary>피로를 이 값(0~100)으로 맞춘다. 100이면 바로 그 자리에서 잠든다.</summary>
        public void DebugSetFatigue(float value)
        {
            if (!DebugVitalsReady) return;
            Vitals.DebugFatigue(value);
            DebugVitalsCount++;
        }

        /// <summary>테스트 창으로 수치를 바꾼 횟수. 로컬 멀티(NetworkSurvivor)가 바뀐 것을 보고 방장에게 알린다.</summary>
        public int DebugVitalsCount { get; private set; }

        static SurvivorStatusEffects.Effect? TimedEffect(SurvivalCondition condition)
        {
            switch (condition)
            {
                case SurvivalCondition.Bleed: return SurvivorStatusEffects.Effect.Bleeding;
                case SurvivalCondition.Poison: return SurvivorStatusEffects.Effect.Venom;
                case SurvivalCondition.Fracture: return SurvivorStatusEffects.Effect.Fracture;
                default: return null;
            }
        }
    }
}
#endif
