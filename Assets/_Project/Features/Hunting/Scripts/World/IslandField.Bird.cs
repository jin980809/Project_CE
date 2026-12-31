using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬의 새와 야생 닭. 언제 몇 마리를 둘지는 다른 동물처럼 WildlifeSpawner가 정하고(플레이어 둘레에 시간마다, 멀어지면 치움, 12-31 사용자),
    // 여기서는 자리를 잡아 놓기만 한다. 새가 앉는 자리는 섬 생성이 나무에서 모아 준 것(Core IBirdPerches)을 쓴다.
    // 방장(혼자)만 만들고, 참가자는 다른 동물처럼 번호로 받는다(IslandField.Net). 움직임은 TreeCritters.Birds·Chickens.
    public sealed partial class IslandField
    {
        bool birdPerchesTaken;

        void TickBirds()
        {
            if (RemoteWildlife || habitat == null || birdPerchesTaken) return;
            // 섬을 다 만들 때까지 기다린다.
            var list = (_habitatBehaviour as IBirdPerches)?.BirdPerches;
            if (list == null) return;
            birdPerchesTaken = true;
            critters.UseIslandPerches(list);
        }

        /// <summary>살아 있는 새 수(평면 거리 radius 안). 닭은 빼고 센다.</summary>
        internal int CountBirds(Vector3 around, float radius) => critters.CountFeathered(around, radius, false);
        /// <summary>살아 있는 닭 수(평면 거리 radius 안).</summary>
        internal int CountChickens(Vector3 around, float radius) => critters.CountFeathered(around, radius, true);

        /// <summary>fits에 맞는 빈 가지에 새 한 마리를 앉힌다. 화면 밖 가지를 먼저 쓴다. 자리가 없으면 false.</summary>
        internal bool SpawnBirdWhere(System.Predicate<Vector3> fits) =>
            critters.AddBirdWhere(p => fits(p) && !InView(p)) || critters.AddBirdWhere(fits);

        internal long AnnounceBird(TreeCritters.Critter bird) => Announce(bird.chicken ? WildlifeKind.Chicken : WildlifeKind.Bird, bird, bird.Root);

        // 한 무리가 흩어져 나오는 반지름(m).
        const float ChickenSpread = 2.5f;

        /// <summary>home 둘레에 닭 count마리를 둔다. 둔 마릿수.</summary>
        internal int SpawnChickens(Vector3 home, int count)
        {
            int placed = 0;
            for (int i = 0; i < count; i++)
            {
                var offset = Random.insideUnitCircle * ChickenSpread;
                if (OpenGround(home + new Vector3(offset.x, 0, offset.y), out var ground, out _) && critters.AddChicken(ground, home)) placed++;
            }
            return placed;
        }

        // 떨어진 새가 누울 땅(물이면 false).
        internal bool LandingAt(Vector3 at, out Vector3 point, out Vector3 normal)
        {
            bool found = LandHit(at, out var hit);
            point = hit.point;
            normal = hit.normal;
            return found;
        }
    }
}
