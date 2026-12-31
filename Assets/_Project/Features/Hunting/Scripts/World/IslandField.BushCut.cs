using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 돌칼·맥가이버 칼로 덤불 베기(12-31 사용자).
    // - E와 똑같이 나온다: 열매가 열려 있으면 열매 먼저, 그다음부터 가지·풀잎. 개수·작아지는 횟수·멀티 처리도 E와 같은 코드를 쓴다.
    // - 한 번 휘두르면 칼에 먼저 닿은 덤불 하나만 베인다. 짐승과 겹치면 둘 다 맞는다(내구도는 한 번 휘두를 때 1).
    // - 맞은 덤불은 출렁이고 잎 조각이 튄다. 지나가는 사람이 식물을 미는 것도 여기서 알린다(Core PlantSway).
    public sealed partial class IslandField
    {
        // 칼이 닿을 수 있는 가장 먼 덤불 가장자리(m). 자세한 판정은 칼이 지나간 자리로 한다.
        const float CutReach = 2f;
        // 작은 덤불도 벨 수 있게 판정 반지름의 아래 한계(m).
        const float CutMinRadius = .3f;
        // 판정 반지름(잎이 빽빽한 몸통)의 이만큼까지 출렁인다. 잎 끝까지 들어가는 크기.
        const float ShakeSpread = 2f;

        readonly List<int> cutBushes = new List<int>();
        // 이번 휘두르기에 이미 덤불을 벴다.
        bool swingCut;
        LeafBurst leafBurst;

        // SweepWeapon이 짐승을 본 뒤에 부른다.
        void CutBush()
        {
            if (swingCut || swingWeapon != MeleeWeapon.Knife) return;
            bushes ??= NewBushes();
            var feet = _player.position;
            bushes.CollectAround(feet, CutReach, cutBushes);
            int best = -1;
            float bestGap = float.MaxValue;
            foreach (int i in cutBushes)
            {
                // 참가자가 열매를 달라고 방장에게 물어 둔 덤불은 답이 올 때까지 다시 베지 않는다.
                if (!bushes.Ready(i) && !bushes.CanStrip(i) || bushes.KeyOf(i) == pendingBush) continue;
                var center = bushes.Center(i);
                if (feet.y < center.y - MeleeHeight || feet.y > center.y + bushes.Height(i) + .5f) continue;
                float radius = Mathf.Max(CutMinRadius, bushes.Radius(i));
                var way = new Vector3(center.x - feet.x, 0, center.z - feet.z);
                float gap = way.magnitude - radius;
                if (gap >= bestGap || !BladeOver(Above(center), Above(center), radius + swingStats.width, out _)) continue;
                // 바위·벽 너머의 덤불은 베지 못한다. 덤불 가운데가 아니라 내 쪽 가장자리까지만 본다.
                if (gap > 0 && SwingBlocked(feet, feet + way.normalized * gap)) continue;
                best = i;
                bestGap = gap;
            }
            if (best < 0) return;
            swingCut = true;
            var slash = Flat(lineTip - sweepTip);
            if (slash.sqrMagnitude < 1e-4f) slash = Quaternion.Euler(0, 90, 0) * SwingAhead;
            // 다 꺾여 사라지기 전에 자리를 읽어 흔든다.
            ShakeBush(best, slash);
            leafBurst ??= new LeafBurst(transform);
            leafBurst.Play(Vector3.Lerp(lineGrip, lineTip, .75f), slash);
            if (bushes.Ready(best)) ClaimBerries(best);
            else TakeBranches(best);
        }

        void ShakeBush(int bush, Vector3 way)
        {
            if (bush >= 0) PlantSway.Shake(bushes.Center(bush), Mathf.Max(CutMinRadius, bushes.Radius(bush)) * ShakeSpread, way);
        }

        // 다른 사람이 꺾거나 벤 덤불을 내 화면에서도 흔든다.
        void ShakeBush(Vector3Int key) => ShakeBush(bushes.IndexOf(key), Vector3.right);

        // 카메라·몸 자리가 정해진 LateUpdate에서 부른다. 다른 사람은 그 아바타(NetworkSurvivor)가 알린다.
        void TickPlants(float dt)
        {
            PlantSway.Walk(this, _player.position);
            PlantSway.Tick(view.transform.position, dt);
            leafBurst?.Tick(dt);
        }
    }
}
