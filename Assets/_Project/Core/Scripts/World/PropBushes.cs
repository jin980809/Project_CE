using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 지형 나무가 아니라 오브젝트로 놓은 덤불(12-11). 섬 생성(WorldGen)이 돌산 윗면에 얹은 덤불을 적고, 사냥(덤불 열매·가지)이 읽는다.
    /// 땅 위 덤불은 지형 나무라 지형 데이터에서 읽지만, 돌산 위 덤불은 바위 모델 높이에 맞춰야 해서 오브젝트로 놓는다.
    /// 그래서 예전에는 열매·가지 상호작용이 안 됐다. 목록이 바뀌면 <see cref="Version"/>이 올라 읽는 쪽이 다시 모은다.
    /// </summary>
    public static class PropBushes
    {
        static readonly List<GameObject> all = new List<GameObject>();

        public static IReadOnlyList<GameObject> All => all;

        /// <summary>목록이 바뀔 때마다 1씩 오른다.</summary>
        public static int Version { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            all.Clear();
            Version = 0;
        }

        public static void Add(GameObject bush)
        {
            if (bush == null || all.Contains(bush)) return;
            all.Add(bush);
            Version++;
        }

        /// <summary>섬을 다시 만들 때 등 목록을 비운다.</summary>
        public static void Clear()
        {
            if (all.Count == 0) return;
            all.Clear();
            Version++;
        }
    }
}
