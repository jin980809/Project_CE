using ProjectCE.Core;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 서식지 하나의 하루 마릿수(GDD: 매일 아침 정한 마릿수만큼 다시 채워지고, 잡힌 동물은 그날 다시 나타나지 않는다).
    /// 오늘 잡은 수는 <see cref="GimmickStates"/>에 두어 저장하고 불러오거나 방장이 바뀌어도 이어진다.
    /// </summary>
    sealed class ZoneQuota
    {
        /// <summary>서식지가 정한 자리(WildlifeZone.Gather).</summary>
        public readonly Vector3 Home;
        readonly string key;
        readonly int min, max;

        public ZoneQuota(string key, Vector3 home, int min, int max)
        {
            this.key = key;
            Home = home;
            this.min = min;
            this.max = max;
        }

        /// <summary>오늘 이 서식지에 정해진 값. 같은 날에는 다시 불러와도 같다.</summary>
        public ulong Roll => SeedHash.Combine(SeedHash.Id(key), (ulong)WorldClock.Day, (ulong)(uint)Mathf.RoundToInt(Home.x * 10f), (ulong)(uint)Mathf.RoundToInt(Home.z * 10f));

        /// <summary>오늘 살아 있어야 하는 수: 아침에 채운 마릿수에서 오늘 잡은 수를 뺀 것.</summary>
        public int Wanted => Mathf.Max(0, min + (int)(Roll % (ulong)(max - min + 1)) - Killed);

        // 날짜와 잡은 수를 한 값에 담는다. 날이 바뀌면 저절로 0으로 본다.
        int Killed
        {
            get
            {
                int value = GimmickStates.Get(key);
                return value / 100 == WorldClock.Day ? value % 100 : 0;
            }
        }

        public void NoteKill() => GimmickStates.Set(key, WorldClock.Day * 100 + Mathf.Min(99, Killed + 1));
    }
}
