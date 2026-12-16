using System;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 섬 생성(WorldGen)이 놓은 큰 나무(연료통 기믹, GDD 4-1)를 도끼로 벨 수 있게 바꾸는 연결 고리.
    /// 섬 생성은 채집(Inventory)을 모르므로 나무를 여기에 내놓고, 채집 쪽이 찍는 횟수를 가진 채집물로 만든다.
    /// 나무가 쓰러지면 채집 쪽이 <see cref="Felled"/>로 알리고, 섬 생성이 꼭대기의 연료통을 떨어뜨린다.
    /// </summary>
    public static class ChoppableLandmarks
    {
        /// <summary>채집 쪽이 정한다(나무, 쓰러뜨리는 데 찍는 횟수, 통나무를 자르는 횟수, 줄기 반지름 m). 채집물로 만들었으면 true.</summary>
        public static Func<GameObject, int, int, float, bool> Prepare;

        /// <summary>내놓은 나무가 쓰러졌다(나무, 쓰러진 쪽 °, 넘어가는 모습을 보이는지). 저장본·늦게 들어온 사람은 animate가 false.</summary>
        public static event Action<GameObject, float, bool> Felled;

        /// <summary>섬 생성이 나무를 내놓는다. 받는 쪽이 없으면 베지 못하는 장식으로 남는다.</summary>
        public static bool Offer(GameObject tree, int strikes, int logPieces, float radius) =>
            tree != null && Prepare != null && Prepare(tree, strikes, logPieces, radius);

        public static void RaiseFelled(GameObject tree, float yaw, bool animate) => Felled?.Invoke(tree, yaw, animate);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Felled = null;
    }
}
