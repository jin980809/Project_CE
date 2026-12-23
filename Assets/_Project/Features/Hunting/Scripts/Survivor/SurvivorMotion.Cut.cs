using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 활동을 중간에 끊거나 다시 트는 부분과, 손이 닿는 순간(효과를 주는 때).
    public sealed partial class SurvivorMotion
    {
        // 끊을 때 지금 자세에서 걷기로 섞어 빼는 시간, 같은 동작을 다시 틀 때 겹치는 시간(초).
        const float CutBlend = .2f, ReplayBlend = .15f;
        // 끊은 순간의 클립 시간. 섞여 빠지는 동안 그 자세로 멈춰 둔다. 음수면 끊지 않았다.
        float cutTime = -1;
        // 지금 활동을 튼 뒤 지난 시간(초).
        float actSeconds;

        // 이동 키로 끊어도 자세가 크게 튀지 않는 활동. 앉기·눕기는 엉덩이가 바닥에 있어 끊지 않고 일어나는 클립을 빨리 튼다.
        static bool Cuttable(Activity activity)
        {
            switch (activity)
            {
                case Activity.Butcher:
                case Activity.Build:
                case Activity.Craft:
                case Activity.Dig:
                case Activity.Crack:
                case Activity.FireStick:
                case Activity.RodCast:
                case Activity.RodSit:
                case Activity.Gather:
                case Activity.Drink:
                case Activity.DrinkScoop:
                case Activity.FillBowl:
                case Activity.PickBerry:
                case Activity.AddWood:
                case Activity.CookPut:
                case Activity.CookTake:
                    return true;
                default:
                    return false;
            }
        }

        static bool IsFire(Activity activity) =>
            activity == Activity.AddWood || activity == Activity.CookPut || activity == Activity.CookTake;

        // 튼 뒤 손이 물건·입에 닿는 때(초). 클립 구간·빠르기를 바꾸면 같이 고친다.
        static readonly Dictionary<Activity, float> Moments = new Dictionary<Activity, float>
        {
            { Activity.Drink, 1.9f }, { Activity.DrinkScoop, 1.5f }, { Activity.FillBowl, 1.2f }, { Activity.PickBerry, .6f },
            { Activity.AddWood, 2.0f }, { Activity.CookPut, 1.7f }, { Activity.CookTake, 1.7f },
        };

        /// <summary>지금 보이는 한 번 동작의 손이 물건·입에 닿았는지(효과를 줄 때).</summary>
        public bool MomentReached => !Cutting && (!Moments.TryGetValue(current, out float at) || actSeconds >= at);

        /// <summary>끊겨서 섞여 빠지는 중. 이때 Shown은 아직 끊긴 활동이다.</summary>
        public bool Cutting => stage == Stage.Fade && cutTime >= 0;

        /// <summary>반복 클립을 도는 중(시작·끝 클립이 아님).</summary>
        public bool Looping => current != Activity.None && stage == Stage.Loop;

        /// <summary>
        /// 더 하지 않을 활동(want가 아닌 것)의 남은 클립을 끊고 바로 걸을 수 있게 한다. 끊었으면 true.
        /// 앉아서 하던 낚시는 앉은 자세로 돌아가 일어나는 클립으로 이어진다.
        /// </summary>
        public bool Cut(Activity want)
        {
            if (IsUpper(want)) want = Activity.None;
            if (current == Activity.None || want == current || stage == Stage.Fade || !Cuttable(current)) return false;
            var act = acts[(int)current];
            if (act.via != Activity.None)
            {
                Show(acts[(int)act.via].loop);
                current = act.via;
                stage = Stage.Loop;
                actTime = 0;
                return true;
            }
            // 끝 클립이 없는 반복은 원래 바로 섞여 빠진다.
            if (stage == Stage.Loop && act.exit < 0) return false;
            float pose = ShownTime();
            stage = Stage.Fade;
            cutTime = pose;
            return true;
        }

        /// <summary>모닥불 동작을 하던 중에 또 넣거나 꺼냈다: 손을 뻗는 데부터 다시 튼다. 아직 앉는 중이거나 다른 동작이면 false.</summary>
        public bool Replay(Activity activity)
        {
            if (!IsFire(activity) || !IsFire(current) || stage != Stage.Exit) return false;
            var act = acts[(int)activity];
            if (act == null) return false;
            Keep(ReplayBlend);
            // 지금 보이는 클립과 다른 쪽(복사본)으로 틀어야 두 시간의 자세를 겹칠 수 있다.
            if (shown == act.exit) (act.exit, act.alt) = (act.alt, act.exit);
            shown = act.exit;
            current = activity;
            actTime = 0;
            return true;
        }
    }
}
