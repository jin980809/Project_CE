using System;
using ProjectCE.Core;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 배낭에 거는 도구를 넣고 꺼내는 순서(12-23 요청서 G6). 손이 등에 닿는 순간에 손에 보이는 것(Shown)을 바꾼다.
    /// 보이는 모습만 늦출 뿐 실제로 든 것은 바로 바뀐다. 휘두르기·조준·작업을 시작하면 동작을 건너뛰고 곧바로 맞춘다.
    /// 활은 Archer가 왼손으로 따로 넣고 꺼내고, 돌칼은 허리에 있어 손이 등으로 갈 일이 없으므로 여기서 다루지 않는다.
    /// </summary>
    public sealed class ToolSwap
    {
        /// <summary>손이 등에 닿을 때까지와 동작이 끝날 때까지 걸리는 시간(초).</summary>
        public const float TouchAt = .24f, Seconds = .52f;

        float time = -1;
        bool touched;

        /// <summary>지금 손에 보이는 것. 맨손이면 null.</summary>
        public ResourceType? Shown { get; private set; }
        /// <summary>팔이 등으로 가거나 돌아오는 중.</summary>
        public bool Playing => time >= 0;
        /// <summary>동작 진행 시간(초).</summary>
        public float Time => time;
        /// <summary>꺼내는 클립을 쓸 때 true, 넣는 클립이면 false.</summary>
        public bool Taking { get; private set; }

        /// <summary>배낭에 걸어 두고 오른손으로 넣고 꺼내는 도구인지.</summary>
        public static bool FromPack(ResourceType? type) => type is ResourceType tool && (ResourceTypeNames.IsAxe(tool)
            || tool == ResourceType.StonePickaxe || tool == ResourceType.Spear || tool == ResourceType.Shovel || tool == ResourceType.Hoe || tool == ResourceType.FishingRod);

        /// <summary>내 생존자. held: 실제로 든 것, free: 팔을 써도 되는 때, kept: 그 도구를 아직 퀵슬롯에 가지고 있는지.</summary>
        public void Tick(float dt, ResourceType? held, bool free, Func<ResourceType, bool> kept)
        {
            if (!free)
            {
                Shown = held;
                time = -1;
                return;
            }
            if (Shown != held)
            {
                // 버리거나 부서진 도구, 배낭에 걸지 않는 물건은 넣는 동작 없이 손에서 사라진다.
                if (Shown is ResourceType old && !(FromPack(old) && kept(old))) Shown = null;
                if (!FromPack(Shown) && !FromPack(held))
                {
                    Shown = held;
                    if (!touched) time = -1;
                }
                else if (time < 0 || touched) Begin();
            }
            // 등에 닿기 전에 원래 것을 다시 골랐으면 그만둔다.
            else if (!touched) time = -1;
            if (time < 0) return;
            time += dt;
            if (!touched && time >= TouchAt) Touch(held);
            if (time >= Seconds) time = -1;
        }

        /// <summary>다른 사람 아바타. 손에 보이는 것은 그 사람 PC가 정해 보내고, 여기서는 팔 동작만 맞춘다.</summary>
        public void Follow(float dt, ResourceType? held, ResourceType? shown, bool free)
        {
            Shown = shown;
            if (!free)
            {
                time = -1;
                return;
            }
            if (shown != held)
            {
                if (!FromPack(shown) && !FromPack(held)) return;
                if (time < 0 || touched) Begin();
                // 소식이 늦으면 손을 등에 댄 채 기다린다.
                time = Math.Min(time + dt, TouchAt);
                return;
            }
            if (time < 0) return;
            if (!touched) Touch(held);
            time += dt;
            if (time >= Seconds) time = -1;
        }

        void Begin()
        {
            // 등에서 손을 거두는 중이었으면 그 자리에서 되돌아간다(팔이 처음 자세로 튀지 않게).
            time = time < 0 ? 0 : TouchAt * (1 - Math.Max(0, time - TouchAt) / (Seconds - TouchAt));
            touched = false;
            Taking = !FromPack(Shown);
        }

        void Touch(ResourceType? held)
        {
            Shown = held;
            touched = true;
            // 넣고 바로 다른 도구를 꺼내면 손을 한 번만 등에 댄다.
            Taking = FromPack(held);
        }
    }
}
