using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 시드 섬에서 동물을 "가끔 한 마리씩" 보이게 한다. 섬 전체에 미리 깔아 두면 수가 많고 물리 비용도 커서,
    // 플레이어 주변 서식지(IWildlifeHabitat, 숲 안쪽 위주)에서만 몇 초~몇십 초마다 한 마리를 내보내고 멀어진 것은 치운다.
    // 서식지 계산은 WorldGen이 하고, 여기서는 그 점 목록만 Core 인터페이스로 읽는다.
    sealed class WildlifeSpawner
    {
        // 첫 등장은 시작하고 조금 뒤, 그다음부터는 MinWait~MaxWait초마다 한 번 확인한다.
        const float FirstWait = 3f, MinWait = 15f, MaxWait = 35f, RetryWait = 4f;
        // 플레이어 CountRadius 안에 살아 있는 토끼가 MaxRabbits, 쥐가 MaxRats 마리보다 적을 때만 내보낸다.
        const float CountRadius = 80f;
        const int MaxRabbits = 2, MaxRats = 1;
        const float RabbitShare = .7f;
        // 너무 가까우면 눈앞에서 튀어나오고, 너무 멀면 보이지 않는다.
        const float SpawnNear = 30f, SpawnFar = 70f;
        // 다른 동물과 이만큼 떨어진 자리만 쓴다(한곳에 몰리지 않게).
        const float Apart = 20f;
        // 이보다 멀어지고 화면에 없는 살아 있는 동물은 치운다.
        const float DespawnRadius = 120f;

        // 멧돼지: 시작하고 BoarFirstWait초 뒤부터 BoarMinWait~BoarMaxWait초마다 확인해, CountRadius 안에 살아 있는 멧돼지가
        // MaxBoars보다 적으면 BoarNear~SpawnFar 떨어진 서식지에 한 마리. 위험한 동물이라 토끼보다 멀리, 드물게 낸다.
        const float BoarFirstWait = 60, BoarMinWait = 40, BoarMaxWait = 90, BoarNear = 40;
        const int MaxBoars = 1;
        // 늑대 영역: 서식지 점 중 시작 자리에서 TerritoryFromStart(m) 넘게 떨어진 곳에서 WolfTerritories곳을(서로 TerritoryApart 이상)
        // 섬마다 같게 고른다(서식지 점으로 정한 시드). 생존자가 영역 가운데에서 PackWake(m) 안에 들어오고 그 영역에 늑대가 없으면
        // 영역 안 서식지에 2~3마리 무리를 낸다. 무리가 사라지면(사냥·멀어져 치움) PackRespawn초 뒤에야 다시 낸다.
        const int WolfTerritories = 2;
        const float TerritoryRadius = 40, TerritoryFromStart = 120, TerritoryApart = 120, PackWake = 110, PackRespawn = 240;
        const float WolfCheck = 5, WolfNear = 35;
        const int PackMin = 2, PackMax = 3;
        // 사슴: 늑대 영역 밖 서식지에 2~4마리 무리. 생존자 CountRadius 안에 무리가 MaxHerds보다 적을 때 DeerMinWait~DeerMaxWait초마다.
        const float DeerFirstWait = 20, DeerMinWait = 45, DeerMaxWait = 90, DeerNear = 35;
        const int MaxHerds = 1, HerdMin = 2, HerdMax = 4;

        readonly IslandField field;
        readonly IWildlifeHabitat habitat;
        readonly List<Vector3> hidden = new List<Vector3>(), seen = new List<Vector3>(), players = new List<Vector3>();
        float wait = FirstWait, boarWait = BoarFirstWait, wolfWait = WolfCheck, deerWait = DeerFirstWait;
        List<Vector3> territories;
        float[] territoryRest;

        /// <summary>늑대 영역 가운데(아직 안 골랐으면 비어 있음).</summary>
        public IReadOnlyList<Vector3> WolfTerritoryCentres => territories ?? (IReadOnlyList<Vector3>)System.Array.Empty<Vector3>();

        public WildlifeSpawner(IslandField field, IWildlifeHabitat habitat)
        {
            this.field = field;
            this.habitat = habitat;
        }

        public void Tick(float dt)
        {
            if (!habitat.HabitatReady) return;
            TickBoars(dt);
            TickWolves(dt);
            TickDeer(dt);
            wait -= dt;
            if (wait > 0) return;
            wait = Random.Range(MinWait, MaxWait);

            // 로컬 멀티(방장)에서는 사람마다 주변을 따로 본다. 혼자면 나 하나.
            field.GetPlayerPositions(players);
            if (players.Count > 0) field.DespawnBeyond(players[0], DespawnRadius);
            foreach (var player in players)
            {
                field.CountLiving(player, CountRadius, out int rabbits, out int rats);
                bool wantRabbit = rabbits < MaxRabbits, wantRat = rats < MaxRats;
                if (!wantRabbit && !wantRat) continue;
                bool rabbit = wantRabbit && (!wantRat || Random.value < RabbitShare);

                if (!PickPoint(player, SpawnNear, out var point) || !(rabbit ? field.SpawnRabbitNear(point) : field.SpawnRatNear(point)))
                    wait = RetryWait;
            }
        }

        void TickBoars(float dt)
        {
            boarWait -= dt;
            if (boarWait > 0) return;
            boarWait = Random.Range(BoarMinWait, BoarMaxWait);
            field.GetPlayerPositions(players);
            foreach (var player in players)
            {
                if (field.CountBoars(player, CountRadius) >= MaxBoars) continue;
                if (!PickPoint(player, BoarNear, out var point) || !field.SpawnBoarNear(point)) boarWait = RetryWait;
            }
        }

        void TickWolves(float dt)
        {
            for (int i = 0; territoryRest != null && i < territoryRest.Length; i++) territoryRest[i] -= dt;
            wolfWait -= dt;
            if (wolfWait > 0) return;
            wolfWait = WolfCheck;
            field.GetPlayerPositions(players);
            if (players.Count == 0) return;
            if (territories == null) PickTerritories(players[0]);
            for (int t = 0; t < territories.Count; t++)
            {
                var home = territories[t];
                if (field.CountWolves(home, TerritoryRadius * 1.5f) > 0)
                {
                    // 무리가 살아 있는 동안은 쉬는 시간을 계속 채운다(사라진 뒤부터 센다).
                    territoryRest[t] = PackRespawn;
                    continue;
                }
                if (territoryRest[t] > 0 && territoryRest[t] < PackRespawn) continue;
                bool near = false;
                foreach (var player in players)
                    if (Flat2(player - home) < PackWake * PackWake) near = true;
                if (!near) continue;
                if (!PickInside(home, TerritoryRadius, WolfNear, out var point)) continue;
                if (field.SpawnWolfPackNear(point, home, TerritoryRadius, Random.Range(PackMin, PackMax + 1))) territoryRest[t] = PackRespawn;
            }
        }

        // 섬마다 같은 늑대 영역: 서식지 점 순서·위치로 시드를 만들어 시작 자리에서 먼 점들 중에서 고른다.
        void PickTerritories(Vector3 start)
        {
            territories = new List<Vector3>();
            var points = habitat.HabitatPoints;
            int seed = points.Count;
            for (int i = 0; i < points.Count; i += 7) seed = seed * 31 + Mathf.RoundToInt(points[i].x * 10) * 17 + Mathf.RoundToInt(points[i].z * 10);
            var rng = new System.Random(seed);
            var far = new List<Vector3>();
            foreach (var p in points)
                if (Flat2(p - start) > TerritoryFromStart * TerritoryFromStart) far.Add(p);
            // 섬이 작아 먼 점이 없으면 가장 먼 점들을 쓴다.
            if (far.Count == 0)
            {
                far.AddRange(points);
                far.Sort((a, b) => Flat2(b - start).CompareTo(Flat2(a - start)));
                if (far.Count > 10) far.RemoveRange(10, far.Count - 10);
            }
            for (int tries = 0; tries < 200 && territories.Count < WolfTerritories && far.Count > 0; tries++)
            {
                var p = far[rng.Next(far.Count)];
                bool apart = true;
                foreach (var t in territories)
                    if (Flat2(t - p) < TerritoryApart * TerritoryApart) apart = false;
                if (apart) territories.Add(p);
            }
            territoryRest = new float[territories.Count];
        }

        /// <summary>point가 늑대 영역 안이면 true.</summary>
        public bool InWolfTerritory(Vector3 point)
        {
            if (territories == null) return false;
            foreach (var t in territories)
                if (Flat2(t - point) < TerritoryRadius * TerritoryRadius) return true;
            return false;
        }

        // home 둘레 radius 안 서식지 점 중 모든 생존자에게서 near 넘게 떨어진 점. 화면 밖 점을 먼저.
        bool PickInside(Vector3 home, float radius, float near, out Vector3 point)
        {
            hidden.Clear();
            seen.Clear();
            var points = habitat.HabitatPoints;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                if (Flat2(p - home) > radius * radius) continue;
                bool close = false;
                foreach (var player in players)
                    if (Flat2(p - player) < near * near) close = true;
                if (close) continue;
                (field.InView(p) ? seen : hidden).Add(p);
            }
            var pool = hidden.Count > 0 ? hidden : seen;
            point = pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : default;
            return pool.Count > 0;
        }

        void TickDeer(float dt)
        {
            deerWait -= dt;
            if (deerWait > 0) return;
            deerWait = Random.Range(DeerMinWait, DeerMaxWait);
            field.GetPlayerPositions(players);
            foreach (var player in players)
            {
                if (field.CountDeerHerds(player, CountRadius) >= MaxHerds) continue;
                // 늑대 영역 밖 서식지만 쓴다.
                if (!PickPoint(player, DeerNear, out var point) || InWolfTerritory(point)
                    || !field.SpawnDeerHerdNear(point, Random.Range(HerdMin, HerdMax + 1)))
                    deerWait = RetryWait;
            }
        }

        static float Flat2(Vector3 v) => v.x * v.x + v.z * v.z;

        // 플레이어에게서 near~SpawnFar 떨어진 서식지 점 하나. 화면 밖 점을 먼저 고른다.
        bool PickPoint(Vector3 player, float near, out Vector3 point)
        {
            hidden.Clear();
            seen.Clear();
            float near2 = near * near, far2 = SpawnFar * SpawnFar;
            var points = habitat.HabitatPoints;
            for (int i = 0; i < points.Count; i++)
            {
                var p = points[i];
                float dx = p.x - player.x, dz = p.z - player.z, d2 = dx * dx + dz * dz;
                if (d2 < near2 || d2 > far2 || field.LivingAnimalNear(p, Apart)) continue;
                (field.InView(p) ? seen : hidden).Add(p);
            }
            var pool = hidden.Count > 0 ? hidden : seen;
            point = pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : default;
            return pool.Count > 0;
        }
    }
}
