using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬에 새를 두는 부분(12-22 기획 C36). 앉는 자리는 섬 생성이 나무에서 모아 준 것(Core IBirdPerches)을 쓰고,
    // 마릿수는 시트 AnimalSpawn 3509(섬 전체, 매일 아침 다시 채움)를 따른다. 새의 움직임은 TreeCritters.Birds.cs.
    // 방장(혼자)만 새를 만들고, 참가자는 다른 동물처럼 번호로 받는다(IslandField.Net).
    public sealed partial class IslandField
    {
        const int BirdRow = 3509, DefaultBirds = 10;

        // 마지막으로 새를 채운 날(WorldClock.Day). 0 = 아직.
        int birdDay;
        bool birdPerchesTaken;

        void TickBirds()
        {
            if (RemoteWildlife || habitat == null) return;
            TickChickens();
            if (!birdPerchesTaken)
            {
                // 섬을 다 만들 때까지 기다린다.
                var list = (_habitatBehaviour as IBirdPerches)?.BirdPerches;
                if (list == null) return;
                birdPerchesTaken = true;
                critters.UseIslandPerches(list);
            }
            if (birdDay == WorldClock.Day || !critters.HasPerches) return;
            bool first = birdDay == 0;
            birdDay = WorldClock.Day;
            int wanted = WildlifeSpawner.SheetCount(BirdRow, peers.Count + 1);
            if (wanted <= 0) wanted = DefaultBirds;
            GetPlayerPositions(birdPlayers);
            critters.FillBirds(wanted - critters.LivingBirds, first, StartPoint, birdPlayers);
        }

        readonly System.Collections.Generic.List<Vector3> birdPlayers = new System.Collections.Generic.List<Vector3>();

        internal long AnnounceBird(TreeCritters.Critter bird) => Announce(bird.chicken ? WildlifeKind.Chicken : WildlifeKind.Bird, bird, bird.Root);

        // ---- 야생 닭(12-23 사용자 요청). 시트에 아직 없어 마릿수는 임시 값이다.
        // 숲 서식지 점에 ChickenFlock마리씩 ChickenFlocks무리. 한 무리는 첫날 만날 수 있게 시작 자리 근처에 둔다. 잡힌 만큼 매일 아침 채운다.
        const int ChickenFlocks = 4, ChickenFlock = 3;
        const float ChickenSpread = 2.5f, ChickenStartNear = 25, ChickenStartFar = 130, ChickenApart = 80, ChickenRefillClear = 50;
        int chickenDay;

        void TickChickens()
        {
            if (chickenDay == WorldClock.Day || !habitat.HabitatReady || habitat.HabitatPoints.Count == 0) return;
            bool first = chickenDay == 0;
            chickenDay = WorldClock.Day;
            GetPlayerPositions(birdPlayers);
            int left = ChickenFlocks * ChickenFlock - critters.LivingChickens;
            for (int f = 0; left > 0 && f < ChickenFlocks; f++)
            {
                if (!ChickenSpot(first && f == 0, first, out var home)) continue;
                left -= SpawnChickens(home, Mathf.Min(ChickenFlock, left));
            }
        }

        // 맹수 서식지 밖 서식지 점 하나. 다른 닭과는 되도록 ChickenApart(m) 떨어뜨린다.
        bool ChickenSpot(bool nearStart, bool first, out Vector3 spot)
        {
            var points = habitat.HabitatPoints;
            spot = default;
            for (int attempt = 0; attempt < 200; attempt++)
            {
                var p = points[Random.Range(0, points.Count)];
                float start = FlatGap(p, StartPoint);
                if (start < ChickenStartNear * ChickenStartNear) continue;
                // 시작 자리 근처에 마땅한 점이 없으면 뒤쪽 시도에서는 아무 데나 받는다.
                if (nearStart && attempt < 120 && start > ChickenStartFar * ChickenStartFar) continue;
                if (attempt < 160 && critters.ChickenNear(p, ChickenApart)) continue;
                bool bad = false;
                if (!first)
                    foreach (var player in birdPlayers) bad |= FlatGap(p, player) < ChickenRefillClear * ChickenRefillClear;
                foreach (var zone in habitat.Zones)
                    bad |= zone.Kind != WildlifeZoneKind.Meadow && FlatGap(p, zone.Center) < zone.Radius * zone.Radius;
                if (bad) continue;
                spot = p;
                return true;
            }
            return false;
        }

        int SpawnChickens(Vector3 home, int count)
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
