using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사냥 쪽 E 대상들. 저마다 후보로 내고(Show), 골라졌을 때만(Wins) E를 받는다. 고르는 규칙은 Core의 InteractArbiter(12-17 기획 C15).
    public sealed partial class IslandField
    {
        readonly InteractOffer raftOffer = new InteractOffer(InteractKind.Facility);
        readonly InteractOffer bedOffer = new InteractOffer(InteractKind.Facility);
        readonly InteractOffer ladderOffer = new InteractOffer(InteractKind.Facility);
        readonly InteractOffer campOffer = new InteractOffer(InteractKind.Facility, first: true);
        readonly InteractOffer gearOffer = new InteractOffer(InteractKind.Pickup);
        readonly InteractOffer bodyOffer = new InteractOffer(InteractKind.Pickup);
        readonly InteractOffer packOffer = new InteractOffer(InteractKind.Pickup);
        readonly InteractOffer bushOffer = new InteractOffer(InteractKind.Bush);
        readonly InteractOffer waterOffer = new InteractOffer(InteractKind.Water);

        // 손 닿는 모닥불과, 거기서 지금 E로 할 일(꺼내기·넣기)이 있는지.
        Camp campHere;
        bool campUsable;

        // 물가 방향은 둘레를 훑어 찾느라 비싸서 잠깐씩 기억해 쓴다.
        const float ShoreRefreshSeconds = .1f;
        float shoreRefreshAt;
        Vector3? shoreWay;

        // E가 모닥불 몫이면 흰 테두리(12-11). 불꽃은 빼고 화덕만. 불빛에 둘레 모래가 하얗게 타서 검은 테를 덧댄다(12-14).
        readonly OutlineMarker campOutline = new OutlineMarker();

        void OutlineCamp() =>
            campOutline.Set(campUsable && campOffer.Wins && campHere != null && !campHere.Retired ? campHere.Station.OutlineBody : null, onBright: true);

        bool CanUseCamp(Camp fire) =>
            heldItem == null || fire.TakeOutAction() != null || fire.CanCook(HeldType) || HeldType is ResourceType put && fire.CanUseHeld(put, out _);

        // 손이 물에 닿는지(12-22). WaterNear는 처음 땅 높이만 봐서, 물 위로 솟은 바위에 서 있어도 발밑이 물로 잡힌다.
        // 발이 수면보다 HandDown 넘게 높으면 닿지 않고, 둘레 물 자리를 위에서 내려다봐 바위 등에 덮이지 않은 곳이 하나는 있어야 한다.
        const float HandDown = .8f, WaterMinDepth = .05f, HandCheckSeconds = .2f;
        static readonly float[] HandReaches = { .4f, .8f, WaterReach };
        float handCheckAt;
        bool handReaches;

        bool WaterWithinHand(WaterKind kind)
        {
            if (swimming || wadeDepth > 0f) return true;
            if (Time.time < handCheckAt) return handReaches;
            handCheckAt = Time.time + HandCheckSeconds;
            return handReaches = CheckWaterWithinHand(kind);
        }

        bool CheckWaterWithinHand(WaterKind kind)
        {
            var feet = _player.position;
            bool any = false;
            foreach (float reach in HandReaches)
                for (int i = 0; i < 8; i++)
                {
                    var at = feet + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * reach;
                    float surface, depth;
                    bool water = kind == WaterKind.Sea ? waterMap.TryGetWaterColumn(at, out surface, out depth) : waterMap.TryGetPondColumn(at, out surface, out depth);
                    if (!water || depth <= WaterMinDepth) continue;
                    any = true;
                    if (feet.y - surface > HandDown) continue;
                    float top = Mathf.Max(feet.y, surface) + 1f;
                    if (!Physics.Raycast(new Vector3(at.x, top, at.z), Vector3.down, top - surface, world.ObstacleMask, QueryTriggerInteraction.Ignore)) return true;
                }
            // 물 자리를 하나도 못 집었으면(좁은 물가) 예전처럼 WaterNear를 믿는다.
            return !any;
        }

        // 물속에 서 있으면 사방이 물이라 방향이 없다. 그때와 물가를 못 찾았을 때는 맨 뒤로 물러나, 앞에 다른 대상이 있으면 양보한다.
        void OfferWater()
        {
            if (Time.time >= shoreRefreshAt)
            {
                shoreRefreshAt = Time.time + ShoreRefreshSeconds;
                shoreWay = wadeDepth <= 0f && waterMap.TryFindShore(_player.position, ShoreSearch, out _, out var toWater) ? toWater : (Vector3?)null;
            }
            // 물가 끝에 바짝 서면 가장 가까운 물 자리가 발밑이라 방향이 흔들린다. 물 쪽 1m 앞을 본다.
            if (shoreWay.HasValue) waterOffer.Show(_player.position + shoreWay.Value);
            else waterOffer.Show(180f, 0f);
        }

        // 골라진 대상과 상관없이, E를 받을 대상이 하나도 없는지(할 수 없는 까닭 같은 안내는 이때만 띄운다).
        static bool NothingToUse => InteractArbiter.Winner == null;
    }
}
