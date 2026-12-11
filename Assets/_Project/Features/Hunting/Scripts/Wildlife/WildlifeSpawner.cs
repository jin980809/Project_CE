using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 시드 섬에서 동물을 "가끔 한 마리씩" 보이게 한다. 섬 전체에 미리 깔아 두면 수가 많고 물리 비용도 커서,
    // 플레이어 주변 서식지(IWildlifeHabitat, 숲 안쪽 위주)에서만 몇 초~몇십 초마다 한 마리를 내보내고 멀어진 것은 치운다.
    // 서식지 계산은 WorldGen이 하고, 여기서는 그 점 목록만 Core 인터페이스로 읽는다.
    // 섬 생성이 멧돼지·늑대 서식지(IWildlifeHabitat.Zones, 레벨 기획 L02)를 정해 두었으면 늑대 서식지에는 늑대 무리 여럿이 머물고(상주),
    // 서식지 밖에도 떠도는 작은 영역이 있어 가끔 늑대가 보인다. 멧돼지 서식지에는 무리가 상주한다(밖에서도 예전처럼 가끔 한 마리).
    // 서식지가 없는 섬은 예전 방식(서식지 점에서 영역 2곳)만 쓴다.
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
        // 늑대 서식지 상주 무리(12-10 "서식지 주변에 좀 더 많이 머물러야"): 생존자가 서식지 가운데에서 ResidentWake(m) 안에 오면
        // 살아 있는 늑대가 ResidentWolves마리가 될 때까지 무리(ResidentPackMin~Max마리)를 채운다. 처음 채울 때는 바로바로,
        // 사냥으로 줄면 ResidentRespawn초마다 한 무리씩. 상주 늑대는 생존자가 WolfPack.ResidentKeep(m)보다 멀어져야 치운다.
        const float ResidentWake = 250, ResidentRespawn = 120;
        const int ResidentWolves = 5, ResidentPackMin = 2, ResidentPackMax = 3;
        // 서식지가 있는 섬의 떠도는 늑대 영역: 늑대 서식지에서 WanderFromZone(m) 넘게 떨어진 곳에 Wanderers곳, 무리는 2마리.
        const int Wanderers = 2, WanderPack = 2;
        const float WanderFromZone = 120;
        // 떠도는 늑대(12-10 "그냥 돌아다니는 늑대"): 정해진 영역 없이 섬 어디서나 가끔. 생존자 RoamClear(m) 안에 늑대가 없으면
        // RoamMinWait~RoamMaxWait초마다 생존자에게서 RoamNear~SpawnFar 떨어진 서식지 점에 1~2마리. 시작 자리 RoamFromStart(m) 안에는 두지 않는다.
        // 무리는 나온 자리 둘레 RoamRadius(m)를 돌아다니고, 멀어지면 보통 동물처럼 치운다.
        const float RoamFirstWait = 45, RoamMinWait = 60, RoamMaxWait = 120, RoamClear = 90, RoamNear = 45, RoamFromStart = 90, RoamRadius = 60;
        const int RoamPackMin = 1, RoamPackMax = 2;
        // 사슴: 늑대 영역 밖 서식지에 2~4마리 무리. 생존자 CountRadius 안에 무리가 MaxHerds보다 적을 때 DeerMinWait~DeerMaxWait초마다.
        const float DeerFirstWait = 20, DeerMinWait = 45, DeerMaxWait = 90, DeerNear = 35;
        const int MaxHerds = 1, HerdMin = 2, HerdMax = 4;
        // 멧돼지 서식지 무리: 생존자가 서식지 가운데에서 PackWake 안에 들어오고 서식지에 멧돼지가 없으면 BoarGroupMin~Max마리.
        // 무리가 사라지면 PackRespawn초 뒤에 다시 낸다(늑대와 같은 규칙).
        const int BoarGroupMin = 2, BoarGroupMax = 3;

        readonly IslandField field;
        readonly IWildlifeHabitat habitat;
        readonly List<Vector3> hidden = new List<Vector3>(), seen = new List<Vector3>(), players = new List<Vector3>();
        float wait = FirstWait, boarWait = BoarFirstWait, wolfWait = WolfCheck, deerWait = DeerFirstWait;
        List<Vector3> territories;
        List<float> territoryRadius;
        float[] territoryRest;
        // 영역마다: 늑대 서식지(상주)인지, 상주 무리를 처음 다 채웠는지.
        List<bool> territoryResident;
        bool[] territoryFilled;
        bool[] territoryWarned;
        List<Vector3> boarZones;
        List<float> boarZoneRadius;
        float[] boarZoneRest;
        float boarZoneWait = WolfCheck;
        float roamWait = RoamFirstWait;
        Vector3 wolfStart;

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
            TickBoarZones(dt);
            TickWolves(dt);
            TickRoamingWolves(dt);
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
                if (territoryResident[t]) TickResident(t);
                else TickWanderer(t);
            }
        }

        // 떠도는 영역: 무리가 없고 쉬는 시간이 지났고 생존자가 가까우면 한 무리.
        void TickWanderer(int t)
        {
            var home = territories[t];
            float radius = territoryRadius[t];
            if (field.CountWolves(home, radius * 1.5f) > 0)
            {
                // 무리가 살아 있는 동안은 쉬는 시간을 계속 채운다(사라진 뒤부터 센다).
                territoryRest[t] = PackRespawn;
                return;
            }
            if (territoryRest[t] > 0 && territoryRest[t] < PackRespawn) return;
            if (!AnyPlayerWithin(home, PackWake)) return;
            if (!PickInside(home, radius, WolfNear, out var point)) return;
            int count = habitat.Zones.Count > 0 ? WanderPack : Random.Range(PackMin, PackMax + 1);
            if (field.SpawnWolfPackNear(point, home, radius, count)) territoryRest[t] = PackRespawn;
        }

        // 늑대 서식지: 생존자가 다가오면 ResidentWolves마리가 될 때까지 무리를 채워 늘 여럿이 머물게 한다.
        void TickResident(int t)
        {
            var home = territories[t];
            float radius = territoryRadius[t];
            // 모두 멀리 떠나 상주 무리가 치워졌으면 다음에 올 때 다시 바로 채운다(사냥해서 준 것과 구분).
            if (!AnyPlayerWithin(home, WolfPack.ResidentKeep)) territoryFilled[t] = false;
            if (!AnyPlayerWithin(home, ResidentWake)) return;
            int living = field.CountWolves(home, radius * 1.5f);
            if (living >= ResidentWolves)
            {
                territoryFilled[t] = true;
                return;
            }
            if (territoryFilled[t] && territoryRest[t] > 0) return;
            if (!PickInside(home, radius, WolfNear, out var point))
            {
                Warn(t, "늑대 서식지 안에서 늑대를 둘 땅을 못 찾음");
                return;
            }
            int count = Mathf.Min(Random.Range(ResidentPackMin, ResidentPackMax + 1), ResidentWolves - living);
            if (!field.SpawnWolfPackNear(point, home, radius, Mathf.Max(1, count), true))
            {
                Warn(t, "고른 자리(" + Mathf.RoundToInt(point.x) + "," + Mathf.RoundToInt(point.z) + ")가 탁 트인 땅이 아니라 늑대를 못 둠");
                return;
            }
            Debug.Log("[WildlifeSpawner] 늑대 서식지에 늑대 " + Mathf.Max(1, count) + "마리 (지금 " + field.CountWolves(home, radius * 1.5f) + "마리)");
            if (territoryFilled[t]) territoryRest[t] = ResidentRespawn;
        }

        void Warn(int t, string why)
        {
            if (territoryWarned[t]) return;
            territoryWarned[t] = true;
            Debug.LogWarning("[WildlifeSpawner] " + why + " — 서식지 " + Mathf.RoundToInt(territories[t].x) + "," + Mathf.RoundToInt(territories[t].z));
        }

        void TickRoamingWolves(float dt)
        {
            if (territories == null) return;
            roamWait -= dt;
            if (roamWait > 0) return;
            roamWait = Random.Range(RoamMinWait, RoamMaxWait);
            field.GetPlayerPositions(players);
            foreach (var player in players)
            {
                if (field.CountWolves(player, RoamClear) > 0) continue;
                if (!PickPoint(player, RoamNear, out var point) || Flat2(point - wolfStart) < RoamFromStart * RoamFromStart)
                {
                    roamWait = RetryWait;
                    continue;
                }
                int count = Random.Range(RoamPackMin, RoamPackMax + 1);
                if (field.SpawnWolfPackNear(point, point, RoamRadius, count))
                    Debug.Log("[WildlifeSpawner] 떠도는 늑대 " + count + "마리 (" + Mathf.RoundToInt(point.x) + "," + Mathf.RoundToInt(point.z) + ")");
                else roamWait = RetryWait;
            }
        }

        bool AnyPlayerWithin(Vector3 point, float range)
        {
            foreach (var player in players)
                if (Flat2(player - point) < range * range) return true;
            return false;
        }

        // 늑대 영역: 섬 생성이 정한 늑대 서식지가 있으면 그것을 상주 영역으로 쓰고, 그 밖에 떠도는 영역 Wanderers곳을 더 고른다.
        // 떠도는 영역은 섬마다 같게 서식지 점 순서·위치로 시드를 만들어 시작 자리에서 먼 점들 중에서 고른다(서식지가 없는 섬은 WolfTerritories곳).
        void PickTerritories(Vector3 start)
        {
            wolfStart = start;
            territories = new List<Vector3>();
            territoryRadius = new List<float>();
            territoryResident = new List<bool>();
            var zones = new List<WildlifeZone>();
            foreach (var zone in habitat.Zones)
            {
                if (zone.Kind != WildlifeZoneKind.Wolf) continue;
                zones.Add(zone);
                territories.Add(zone.Center);
                territoryRadius.Add(zone.Radius);
                territoryResident.Add(true);
            }
            int wanted = zones.Count > 0 ? Wanderers : WolfTerritories;
            var points = habitat.HabitatPoints;
            int seed = points.Count;
            for (int i = 0; i < points.Count; i += 7) seed = seed * 31 + Mathf.RoundToInt(points[i].x * 10) * 17 + Mathf.RoundToInt(points[i].z * 10);
            var rng = new System.Random(seed);
            var far = new List<Vector3>();
            foreach (var p in points)
                if (Flat2(p - start) > TerritoryFromStart * TerritoryFromStart && !NearZone(zones, p)) far.Add(p);
            // 섬이 작아 먼 점이 없으면 가장 먼 점들을 쓴다.
            if (far.Count == 0)
            {
                foreach (var p in points)
                    if (!NearZone(zones, p)) far.Add(p);
                far.Sort((a, b) => Flat2(b - start).CompareTo(Flat2(a - start)));
                if (far.Count > 10) far.RemoveRange(10, far.Count - 10);
            }
            int first = territories.Count;
            for (int tries = 0; tries < 200 && territories.Count - first < wanted && far.Count > 0; tries++)
            {
                var p = far[rng.Next(far.Count)];
                bool apart = true;
                foreach (var t in territories)
                    if (Flat2(t - p) < TerritoryApart * TerritoryApart) apart = false;
                if (!apart) continue;
                territories.Add(p);
                territoryRadius.Add(TerritoryRadius);
                territoryResident.Add(false);
            }
            territoryRest = new float[territories.Count];
            territoryFilled = new bool[territories.Count];
            territoryWarned = new bool[territories.Count];
            // 늑대가 안 보일 때 어디서 막혔는지 Console에서 바로 알 수 있게 한 번 남긴다.
            var log = new System.Text.StringBuilder("[WildlifeSpawner] 늑대 서식지 ").Append(zones.Count).Append("곳");
            for (int t = 0; t < territories.Count; t++)
                log.Append(territoryResident[t] ? " / 서식지 " : " / 떠도는 영역 ").Append(Mathf.RoundToInt(territories[t].x)).Append(',').Append(Mathf.RoundToInt(territories[t].z))
                   .Append(" 반지름 ").Append(Mathf.RoundToInt(territoryRadius[t]));
            if (zones.Count == 0) log.Append(" (섬 생성에 늑대 서식지가 없어 예전 방식만 씀: 섬을 다시 만들었는지 확인)");
            Debug.Log(log.ToString());
        }

        static bool NearZone(List<WildlifeZone> zones, Vector3 p)
        {
            foreach (var zone in zones)
            {
                float r = zone.Radius + WanderFromZone;
                if (Flat2(zone.Center - p) < r * r) return true;
            }
            return false;
        }

        /// <summary>point가 늑대 영역 안이면 true.</summary>
        public bool InWolfTerritory(Vector3 point)
        {
            if (territories == null) return false;
            for (int t = 0; t < territories.Count; t++)
                if (Flat2(territories[t] - point) < territoryRadius[t] * territoryRadius[t]) return true;
            return false;
        }

        // 멧돼지 서식지(L02): 생존자가 다가오면 서식지 안에 무리를 둔다. 서식지가 없는 섬에서는 아무것도 하지 않는다.
        void TickBoarZones(float dt)
        {
            if (boarZones == null)
            {
                boarZones = new List<Vector3>();
                boarZoneRadius = new List<float>();
                foreach (var zone in habitat.Zones)
                {
                    if (zone.Kind != WildlifeZoneKind.Boar) continue;
                    boarZones.Add(zone.Center);
                    boarZoneRadius.Add(zone.Radius);
                }
                boarZoneRest = new float[boarZones.Count];
            }
            if (boarZones.Count == 0) return;
            for (int i = 0; i < boarZoneRest.Length; i++) boarZoneRest[i] -= dt;
            boarZoneWait -= dt;
            if (boarZoneWait > 0) return;
            boarZoneWait = WolfCheck;
            field.GetPlayerPositions(players);
            if (players.Count == 0) return;
            for (int z = 0; z < boarZones.Count; z++)
            {
                var home = boarZones[z];
                float radius = boarZoneRadius[z];
                if (field.CountBoars(home, radius * 1.2f) > 0)
                {
                    boarZoneRest[z] = PackRespawn;
                    continue;
                }
                if (boarZoneRest[z] > 0 && boarZoneRest[z] < PackRespawn) continue;
                bool near = false;
                foreach (var player in players)
                    if (Flat2(player - home) < (PackWake + radius) * (PackWake + radius)) near = true;
                if (!near) continue;
                int count = Random.Range(BoarGroupMin, BoarGroupMax + 1), spawned = 0;
                for (int k = 0; k < count; k++)
                    if (PickInside(home, radius, WolfNear, out var point) && field.SpawnBoarNear(point)) spawned++;
                if (spawned > 0) boarZoneRest[z] = PackRespawn;
            }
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
            // 서식지 안에 서식지 점(숲 안쪽)이 하나도 없으면 영역 안 아무 땅이나 고른다(그래서 늑대가 안 나오는 일이 없게).
            if (hidden.Count == 0 && seen.Count == 0)
                for (int i = 0; i < 16; i++)
                {
                    var r = Random.insideUnitCircle * radius;
                    if (!field.GroundPoint(home + new Vector3(r.x, 0f, r.y), out var g)) continue;
                    bool close = false;
                    foreach (var player in players)
                        if (Flat2(g - player) < near * near) close = true;
                    if (close) continue;
                    (field.InView(g) ? seen : hidden).Add(g);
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
