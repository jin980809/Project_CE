using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 기믹이 구조물에 걸린 연료통을 땅에 떨어뜨리는 연결 고리(큰 나무가 쓰러짐, 둥지가 떨어짐 등).
    /// 섬 생성은 통 모델(<see cref="EscapeSites.FuelCanSite.Prop"/>)만 알고 들기·저장 상태는 탈출 기능(Escape)이 가지므로,
    /// 탈출 기능이 <see cref="AtHome"/>·<see cref="Rest"/>를 채운다.
    /// 기믹 결과(나무가 쓰러진 쪽 등)는 이미 모든 PC가 같게 받으므로, 각 PC가 같은 자리에 떨어뜨린다.
    /// </summary>
    public static class FuelCanRelease
    {
        /// <summary>통이 아직 섬 생성이 놓은 처음 자리에 걸려 있는지(누가 들거나 옮긴 적이 없음).</summary>
        public static Func<GameObject, bool> AtHome;

        /// <summary>통을 ground(바닥이 닿을 땅 위 점)에 yaw(°)로 내려놓는다. 이미 옮겨진 통이면 아무것도 하지 않는다.</summary>
        public static Action<GameObject, Vector3, float> Rest;

        /// <summary>내가 든 통을 발밑에 떨어뜨린다(멧돼지 돌진에 맞음). 들고 있지 않으면 아무것도 하지 않는다.</summary>
        public static Action DropMine;

        /// <summary>
        /// 그 구조물의 통을 누가 들고 있으면 통의 자리(늑대 굴 통을 든 사람을 무리가 쫓는 데 씀). 아무도 안 들면 false.
        /// 탈출 기능이 채운다.
        /// </summary>
        public static TryCarried Carried;

        public delegate bool TryCarried(FuelSite site, out Vector3 position);

        public static bool IsAtHome(GameObject prop) => prop != null && (AtHome == null || AtHome(prop));

        public static bool TryGetCarried(FuelSite site, out Vector3 position)
        {
            position = default;
            return Carried != null && Carried(site, out position);
        }

        public static void RestAt(GameObject prop, Vector3 ground, float yaw)
        {
            if (prop != null) Rest?.Invoke(prop, ground, yaw);
        }
    }
}
