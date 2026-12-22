using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사냥 쪽 E 대상들. 저마다 후보로 내고(Show), 골라졌을 때만(Wins) E를 받는다. 고르는 규칙은 Core의 InteractArbiter(12-17 기획 C15).
    public sealed partial class IslandField
    {
        readonly InteractOffer raftOffer = new InteractOffer(InteractKind.Facility);
        readonly InteractOffer tentOffer = new InteractOffer(InteractKind.Facility);
        readonly InteractOffer ladderOffer = new InteractOffer(InteractKind.Facility);
        // 같은 모닥불에 창 열기(ProcessStationWindow)도 후보로 나온다. 꺼내거나 넣을 것이 있을 때는 그것이 먼저다.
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

        bool CanUseCamp(Camp fire) =>
            heldItem == null || fire.TakeOutAction() != null || HeldType is ResourceType put && fire.CanUseHeld(put, out _);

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
