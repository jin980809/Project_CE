using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사람끼리 몸이 겹치면 부드럽게 밀려난다(12-21 사용자).
    // 단단한 충돌체로 막지 않는 까닭: 좁은 굴이나 문에서 동료가 길을 막아 갇히고, 머리 위에 올라설 수 있고, 화살·건설 판정에도 걸린다.
    // 사람 몸은 PC마다 자기 것 하나뿐이라 각 PC가 자기 사람만 민다. 둘 다 서로에게서 밀려나므로 결국 양쪽으로 갈라진다.
    public sealed partial class IslandField
    {
        // 두 사람 가운데 사이가 이만큼(m)보다 가까우면 민다. 몸 반지름(BodyRadius) 둘에 조금 더한 값.
        const float CrowdGap = BodyRadius * 2 + .1f;
        // 가장 빨리 밀리는 속도(m/s). 걷기보다 조금 빨라야 서 있는 사람에게 걸어 들어가도 겹친 채 멈추지 않는다.
        const float CrowdSpeed = 3.2f;
        // 걷는 중에는 가던 쪽을 거스르는 힘을 걷는 속도의 이만큼으로 묶는다. 작업 중이라 비키지 않는 동료가 길을 막아도 지나갈 수 있게.
        const float CrowdResist = .5f;
        // 밀려날 자리의 바닥이 이보다(m) 낮으면 밀리지 않는다(동료에게 밀려 절벽에서 떨어지지 않게).
        const float CrowdDrop = 1f;

        void PushApart(Vector3 walk, float dt)
        {
            if (allies.Count == 0 || dt <= 0 || !Pushable) return;
            var push = Vector3.zero;
            var me = _player.position;
            foreach (var ally in allies)
            {
                if (!ally.Pushes || ally.Root == null || Mathf.Abs(ally.Position.y - me.y) > BodyHeight) continue;
                var away = me - ally.Position;
                away.y = 0;
                float distance = away.magnitude;
                if (distance >= CrowdGap) continue;
                // 똑같은 자리(처음 태어난 자리 등)면 방향이 없으므로 번호로 서로 반대쪽을 고른다.
                away = distance > .01f ? away / distance : myRescueId > ally.Id ? Vector3.right : Vector3.left;
                // 살짝 닿으면 약하게, 절반 넘게 겹치면 가장 세게.
                push += away * (CrowdSpeed * Mathf.Clamp01((CrowdGap - distance) / (CrowdGap * .5f)));
            }
            push = Vector3.ClampMagnitude(push, CrowdSpeed);
            walk.y = 0;
            float pace = walk.magnitude;
            if (pace > .01f)
            {
                var ahead = walk / pace;
                float against = -Vector3.Dot(push, ahead);
                if (against > pace * CrowdResist) push += ahead * (against - pace * CrowdResist);
            }
            if (push.sqrMagnitude < 1e-4f || !Airborne && !swimming && !FloorBeyond(me, push.normalized)) return;
            MovePlayer(push * dt);
        }

        // 자리를 지켜야 하는 동작 중이면 밀리지 않는다(기절·업힘·사다리·뗏목·앉기·눕기·작업·줍기 등).
        bool Pushable => !Health.Fainted && !Carried && !Climbing && !Resting && !Stunned && !MovementLocked && !motionHold
            && !Picking && !butchering && !butcherWalked && !treating && ridingRaft == null && PlayerDeck == null && knock.sqrMagnitude < 1e-4f;

        bool FloorBeyond(Vector3 feet, Vector3 direction) =>
            Physics.Raycast(feet + direction * (BodyRadius + .1f) + Vector3.up * .6f, Vector3.down, .6f + CrowdDrop, standMask, QueryTriggerInteraction.Ignore);
    }
}
