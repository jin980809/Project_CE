using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 업힌 사람의 자리: 쓰러진 자세 그대로 업은 사람의 양어깨 위에 가로로 걸친다.
    /// 업는·업히는 전용 클립이 없어 자리만 맞춘다(클립이 정해지면 여기 값과 SurvivorMotion 활동을 함께 손본다).
    /// 업힌 사람 자신의 화면과 다른 사람 화면이 같은 모습이 되도록 한곳에서 계산한다.
    /// </summary>
    public static class RescuePose
    {
        // 업은 사람 발에서 몸 가운데까지 높이와 뒤로 물린 거리(m).
        const float Height = 1.45f, Back = .16f;
        // 몸 가운데: 엉덩이에서 머리 쪽으로 이만큼(0~1).
        const float Middle = .35f;

        /// <summary>hips·head는 업힌 사람 모델 기준 좌표.</summary>
        public static Pose OnShoulders(Transform carrier, Vector3 hips, Vector3 head)
        {
            var along = head - hips;
            along.y = 0;
            // 아직 서 있다가 쓰러지는 중이면 몸 방향이 없다. 그때는 업은 사람과 같은 쪽을 본다.
            var rotation = along.sqrMagnitude < .04f
                ? carrier.rotation
                : Quaternion.LookRotation(carrier.right) * Quaternion.Inverse(Quaternion.LookRotation(along));
            var middle = carrier.position + Vector3.up * Height - carrier.forward * Back;
            return new Pose(middle - rotation * Vector3.Lerp(hips, head, Middle), rotation);
        }
    }
}
