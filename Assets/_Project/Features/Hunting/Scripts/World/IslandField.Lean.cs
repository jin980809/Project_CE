using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 바라보는 쪽으로 상체 기울이기(12-23 사용자): 공격과 작업을 하는 동안만 상체를 카메라가 보는 쪽으로 돌리고
    // 숙이거나 젖힌다. 자세는 Archer.Lean이 만든다. 공격은 12-29부터 몸 전체가 카메라 쪽으로 돌고(SwingFacing) 상체는 위아래만 따라간다.
    public sealed partial class IslandField
    {
        // 카메라가 위아래로 움직인 만큼 중 상체가 따라가는 비율과, 젖히기·숙이기·좌우 돌리기 한도(도).
        const float LeanPitchShare = .6f, LeanBack = 20, LeanDown = 25, LeanSide = 40;
        // 카메라가 몸 옆을 지나 앞에서 비추면(이 각도 사이에서) 돌리지 않는다. 등 뒤로는 돌 수 없기 때문이다.
        const float LeanFadeFrom = 100, LeanFadeTo = 150;
        // 작업은 대상을 맞혀야 하므로 시선은 이만큼만 따라가고, 나머지는 대상의 높이에 맞춘다.
        const float WorkLookShare = .25f;
        // 기울기가 따라가는 빠르기, 대상의 높이를 잴 때의 어깨 높이(m).
        const float LeanSharpness = 14, LeanShoulder = 1.35f;
        // 나무는 채집 쪽이 손 높이(1.1m)의 줄기를 알려 준다. 그보다 낮은 통나무는 숙여서 찍는다.
        const float ChopTargetHeight = 1.1f;

        // 숙임(+)·젖힘(-)과 오른쪽(+)·왼쪽(-) 돌리기(도). wanted는 가려는 값, lean은 지금 값.
        Vector2 lean, leanWanted;
        // 지금 작업 대상의 높이에 맞춰 숙일 각도(도).
        float workPitch;

        /// <summary>카메라가 보는 쪽(몸 기준). 카메라가 앞에서 비추면 좌우는 0.</summary>
        Vector2 LookLean()
        {
            if (cam == null || !cam.ThirdPerson) return Vector2.zero;
            float side = Mathf.DeltaAngle(_player.eulerAngles.y, cam.Yaw);
            float yaw = Mathf.Clamp(side, -LeanSide, LeanSide) * (1 - Mathf.InverseLerp(LeanFadeFrom, LeanFadeTo, Mathf.Abs(side)));
            return new Vector2(Mathf.Clamp(cam.LookDown * LeanPitchShare, -LeanBack, LeanDown), yaw);
        }

        void TickLean(float dt)
        {
            leanWanted = Vector2.zero;
            if (SwingPhase >= 0)
            {
                leanWanted = LookLean();
                // 몸이 이미 카메라 쪽으로 도므로 상체까지 더 돌리지 않는다.
                if (SwingFacing) leanWanted.y = 0;
            }
            else if (playerMotion != null && !playerMotion.Cutting)
                switch (playerMotion.Shown)
                {
                    case SurvivorMotion.Activity.Chop:
                    case SurvivorMotion.Activity.Mine:
                    case SurvivorMotion.Activity.Crack:
                        if (!MovementLocked) break;
                        leanWanted = LookLean() * WorkLookShare;
                        leanWanted.x = Mathf.Clamp(leanWanted.x + workPitch, -LeanBack, LeanDown);
                        break;
                    case SurvivorMotion.Activity.Dig:
                        if (MovementLocked) leanWanted = LookLean() * WorkLookShare;
                        break;
                }
            lean = Vector2.Lerp(lean, leanWanted, 1 - Mathf.Exp(-LeanSharpness * dt));
            if (leanWanted == Vector2.zero && lean.sqrMagnitude < .01f) lean = Vector2.zero;
        }

        // 클립이 치는 높이(clipHeight)와 실제 대상 높이의 차이를 어깨에서 본 각도로 바꾼다.
        void AimWork(Vector3 target, float clipHeight, float reach)
        {
            float Down(float height) => Mathf.Atan2(LeanShoulder - height, reach) * Mathf.Rad2Deg;
            workPitch = Mathf.Clamp(Down(target.y - _player.position.y) - Down(clipHeight), -LeanBack, LeanDown);
        }

        /// <summary>공격이 향하는 쪽(수평). 맞은 짐승을 이쪽으로 민다.</summary>
        Vector3 SwingAhead => Quaternion.Euler(0, lean.y, 0) * Flat(_player.forward);
    }
}
