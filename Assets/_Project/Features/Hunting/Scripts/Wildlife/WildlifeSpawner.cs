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
        // 굴 입구 앞에 늑대가 ResidentMin~ResidentMax마리(12-16 사용자 결정)가 될 때까지 무리(ResidentPackMin~Max마리)를 채운다.
        // 잡은 만큼은 그날 다시 나오지 않고 다음 날 아침에 채운다(ZoneQuota). 상주 늑대는 생존자가 WolfPack.ResidentKeep(m)보다 멀어져야 치운다.
        const float ResidentWake = 250;
        const int ResidentMin = 5, ResidentMax = 7, ResidentPackMin = 2, ResidentPackMax = 3;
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
        // 잡은 만큼은 다음 날 아침에 다시 채운다(ZoneQuota). 늑대처럼 생존자가 WolfPack.ResidentKeep(m)보다 멀어져야 치운다.
        const int BoarGroupMin = 2, BoarGroupMax = 3;
        // 사냥감 풀밭(GDD 6-4)마다 하루에 사슴이나 토끼 MeadowMin~Max마리.
        const int MeadowMin = 2, MeadowMax = 3;

        // 서식지 중심부(L01 5장: 활동 범위 100m 중 가운데 50m). 바위·굴에 다가간 사람에게 보이게 동물은 이 안에 내보내고 주로 머물게 한다.
        const float ZoneCore = .5f;
        // 상주 늑대가 나오는 자리(WildlifeZone.Gather = 굴 입구 앞) 둘레 반지름과, 우두머리가 돌아다니는 범위(WolfPack.Radius, 70%에서 돌아섬).
        const float GatherSpread = 12, GatherRoam = 18;
        // 나란히 나오는 무리끼리 떨어지는 거리.
        const float PackGap = 5;
        // 처음 채울 때는 이미 굴 앞에 와 있는 사람(바로 이동·저장본에서 시작)에게도 입구 앞에서 보이게 가까운 자리도 쓴다.
        // 걸어오면 ResidentWake 밖에서 먼저 채워지므로 눈앞에서 튀어나오지 않는다.
        const float FirstNear = 10;

        // 서식지 멧돼지가 나오는 자리(WildlifeZone.Gather = 진흙탕 가운데에서의 거리, 진흙 속은 피함)와 머무는 범위.
        // 머무는 범위의 80%를 넘으면 진흙탕 쪽으로 돌아선다(FieldBoar.HomeRadius).
        const float WallowNear = 11, WallowFar = 20, WallowRoam = 24;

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
        // 상주 영역마다: 무리가 나오는 자리.
        List<Vector3> territoryGather;
        List<Vector3> boarZones;
        List<float> boarZoneRadius;
        // 서식지마다: 사람이 다가온 뒤 무리를 다 채웠는지, 오늘의 마릿수.
        bool[] boarZoneFilled;
        ZoneQuota[] boarQuota, wolfQuota;
        List<ZoneQuota> meadows;
        float meadowRadius, meadowWait = WolfCheck;
        float boarZoneWait = WolfCheck;
        float roamWait = RoamFirstWait;
        Vector3 wolfStart;

        /// <summary>늑대 영역 가운데(아직 안 골랐으면 비어 있음).</summary>
        public IReadOnlyList<Vector3> WolfTerritoryCentres => territories ?? (IReadOnlyList<Vector3>)System.Array.Empty<Vector3>();

        public WildlifeSpawner(IslandField field, IWildlifeHabitat habitat)
        {
            this.field = field;
            this.habitat = habitat;
            field.AlphaKilled += OnAlphaKilled;
            field.PupHurt += OnPupHurt;
            field.ZoneGameKilled += OnGameKilled;
        }

        public void Tick(float dt)
        {
            if (!habitat.HabitatReady) return;
            TickBoars(dt);
            TickBoarZones(dt);
            TickMeadows(dt);
            TickWolves(dt);
            TickDen(dt);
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

        // 늑대 서식지: 생존자가 다가오면 굴 입구 앞에 무리를 채워 늘 여럿이 머물게 한다.
        void TickResident(int t)
        {
            var home = territories[t];
            float radius = territoryRadius[t];
            // 모두 멀리 떠나 상주 무리가 치워졌으면 다음에 올 때 다시 바로 채운다(사냥해서 준 것과 구분).
            if (!AnyPlayerWithin(home, WolfPack.ResidentKeep)) territoryFilled[t] = false;
            if (!AnyPlayerWithin(home, ResidentWake)) return;
            TryPlacePups();
            // 우두머리를 잡은 뒤로는 굴을 다시 채우지 않는다(달아난 무리는 통을 든 사람을 쫓으러 돌아올 뿐, TickDen).
            if (GimmickStates.Get(GimmickKeys.WolfAlphaKilled) != 0) return;
            // 사람을 쫓아 굴에서 멀어진 늑대도 센다(그 사이에 더 나오지 않게).
            int living = field.CountResidentWolves(home, radius * ZoneCore * 1.4f), wanted = wolfQuota[t].Wanted;
            if (living >= wanted)
            {
                territoryFilled[t] = true;
                return;
            }
            // 이미 채운 뒤에 모자란 것은 날이 밝아 다시 채우는 몫이다. 이때는 눈앞에서 나오지 않게 한다.
            bool first = !territoryFilled[t];
            // 자리를 못 찾은 몫은 다음 확인 때 마저 채운다.
            do
            {
                if (!PickGather(territoryGather[t], first ? FirstNear : WolfNear, out var point)) return;
                int count = Mathf.Min(Random.Range(ResidentPackMin, ResidentPackMax + 1), wanted - living);
                // 굴에 살아 있는 우두머리가 없으면 이번 무리의 첫 마리가 우두머리다(GDD 4-1).
                if (!field.SpawnWolfPackNear(point, territoryGather[t], GatherRoam, count, true, !field.AlphaAlive())) return;
                living += count;
            }
            while (living < wanted);
        }

        // ---- 늑대 굴 우두머리와 통 추격 (GDD 4-1, 12-16) ----
        // 우두머리가 잡히면 굴 둘레 ScatterRadius(m) 안의 늑대가 모두 달아난다. 굴 안 통을 누가 들면 달아났던 무리(적어도 ChaseMin마리)가
        // 돌아와 통을 든 사람을 쫓는다. 통을 든 사람이 굴에서 낮 100m·밤 150m(기획 표 WolfCanChaseDay·Night) 밖으로 나가면 그만둔다.
        // 달아난 늑대가 이미 치워졌으면 굴 너머 ReturnFrom(m)에서 그만큼 다시 낸다(한 번 들 때마다 한 번).
        const float ScatterRadius = 80, ReturnFrom = 45, DenCheck = .5f;
        const float ChaseDayDefault = 100, ChaseNightDefault = 150;
        const int ChaseMin = 2, ChaseMax = 4;
        readonly List<FieldWolf> denWolves = new List<FieldWolf>();
        int denFled;
        bool denReturned;
        float denWait;

        // 늑대 서식지(상주 영역) 가운데. 없으면 false.
        bool TryDen(out Vector3 centre)
        {
            centre = default;
            if (territories == null) return false;
            for (int t = 0; t < territories.Count; t++)
                if (territoryResident[t])
                {
                    centre = territories[t];
                    return true;
                }
            return false;
        }

        // ---- 새끼 늑대 (GDD 4-1, 12-16) ----
        // 늑대 굴 안 통 둘레에 PupCount마리. 한 판에 한 번만 둔다(잡혀도 다시 채우지 않음). 새끼가 다치면 굴 둘레 늑대(우두머리가 잡혔으면
        // 달아났던 무리)가 RallySeconds 동안 굴 입구로 몰려온다. 입구 가까이 오면 평소처럼 사람을 알아채고 덤빈다.
        const int PupCount = 2;
        const float RallySeconds = 20;
        bool pupsPlaced, rallying;
        float rallyLeft;

        void TryPlacePups()
        {
            if (pupsPlaced) return;
            foreach (var can in EscapeSites.FuelCans)
            {
                if (can.Site != FuelSite.WolfHabitat || can.Prop == null) continue;
                pupsPlaced = true;
                field.SpawnPups(can.Prop.transform.position, PupCount);
                return;
            }
        }

        // 굴 입구(상주 무리가 나오는 자리). 없으면 굴 가운데.
        bool TryDenEntrance(out Vector3 entrance)
        {
            entrance = default;
            if (territories == null) return false;
            for (int t = 0; t < territories.Count; t++)
                if (territoryResident[t])
                {
                    entrance = territoryGather != null && t < territoryGather.Count ? territoryGather[t] : territories[t];
                    return true;
                }
            return false;
        }

        void OnPupHurt(FieldWolfPup pup)
        {
            if (!TryDen(out var den)) return;
            rallyLeft = RallySeconds;
            // 우두머리가 살아 있으면 굴 둘레에 머무는 무리를 부른다. 잡혔으면 달아났던 무리(denWolves)를 그대로 부른다.
            if (GimmickStates.Get(GimmickKeys.WolfAlphaKilled) == 0) field.CollectWolves(den, ScatterRadius, denWolves);
            else if (denWolves.Count < ChaseMin)
            {
                // 달아난 늑대가 이미 치워졌으면 굴 너머에서 다시 낸다.
                var away = den - pup.Body.position; away.y = 0;
                away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
                field.SpawnChasers(den + away * ReturnFrom, den, ScatterRadius, Mathf.Max(ChaseMin, denFled) - denWolves.Count, denWolves);
            }
            denWait = 0;
        }

        void OnAlphaKilled(FieldWolf alpha)
        {
            GimmickStates.Set(GimmickKeys.WolfAlphaKilled, 1);
            GimmickStates.Set(GimmickKeys.WolfAlphaId, 0);
            var den = TryDen(out var centre) ? centre : alpha.Body.position;
            field.ScatterWolves(den, ScatterRadius, denWolves);
            denFled = Mathf.Clamp(denWolves.Count, ChaseMin, ChaseMax);
            denReturned = false;
        }

        void TickDen(float dt)
        {
            rallyLeft -= dt;
            denWait -= dt;
            if (denWait > 0) return;
            denWait = DenCheck;
            // 치워졌거나 잡힌 늑대는 뺀다(치운 늑대는 몸이 없어진다).
            denWolves.RemoveAll(w => w == null || w.Dead || w.Body == null);
            // 새끼가 다쳤다: 굴 입구로 몰려온다.
            if (rallyLeft > 0 && TryDenEntrance(out var entrance))
            {
                rallying = true;
                foreach (var w in denWolves) w.Summon(entrance);
                return;
            }
            if (rallying)
            {
                rallying = false;
                foreach (var w in denWolves) w.Summon(null);
                // 우두머리가 살아 있을 때 부른 굴 둘레 무리는 다시 놓아준다(달아난 무리 목록과 섞이지 않게).
                if (GimmickStates.Get(GimmickKeys.WolfAlphaKilled) == 0) denWolves.Clear();
            }
            if (GimmickStates.Get(GimmickKeys.WolfAlphaKilled) == 0 || !TryDen(out var den)) return;
            bool night = WorldClock.Running && WorldClock.IsNight;
            float reach = (night ? Tables.Config.WolfCanChaseNight : Tables.Config.WolfCanChaseDay) ?? (night ? ChaseNightDefault : ChaseDayDefault);
            bool chase = FuelCanRelease.TryGetCarried(FuelSite.WolfHabitat, out var carrier) && Flat2(carrier - den) <= reach * reach;
            if (!chase)
            {
                foreach (var w in denWolves) w.Summon(null);
                // 통을 내려놓았다가 다시 들면 또 돌아온다.
                if (!FuelCanRelease.TryGetCarried(FuelSite.WolfHabitat, out _)) denReturned = false;
                return;
            }
            if (!denReturned)
            {
                denReturned = true;
                int missing = Mathf.Max(ChaseMin, denFled) - denWolves.Count;
                if (missing > 0)
                {
                    // 굴 너머(통을 든 사람 반대쪽)에서 돌아온다.
                    var away = den - carrier; away.y = 0;
                    away = away.sqrMagnitude > 1e-4f ? away.normalized : Vector3.forward;
                    field.SpawnChasers(den + away * ReturnFrom, den, reach, missing, denWolves);
                }
            }
            foreach (var w in denWolves) w.Summon(carrier);
        }

        // 굴 입구 앞 빈 땅 한 곳. 굴 뒤에서 나오지 않게 다른 자리로 넓혀 찾지 않는다.
        bool PickGather(Vector3 gather, float near, out Vector3 point)
        {
            for (int i = 0; i < 40; i++)
            {
                var r = Random.insideUnitCircle * GatherSpread;
                if (!field.GroundPoint(gather + new Vector3(r.x, 0f, r.y), out point)) continue;
                if (AnyPlayerWithin(point, near) || field.Repels(point) || field.CountWolves(point, PackGap) > 0) continue;
                return true;
            }
            point = default;
            return false;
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
                if (!field.SpawnWolfPackNear(point, point, RoamRadius, count)) roamWait = RetryWait;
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
            territoryGather = new List<Vector3>();
            var zones = new List<WildlifeZone>();
            foreach (var zone in habitat.Zones)
            {
                if (zone.Kind != WildlifeZoneKind.Wolf) continue;
                zones.Add(zone);
                territories.Add(zone.Center);
                territoryRadius.Add(zone.Radius);
                territoryResident.Add(true);
                territoryGather.Add(zone.Gather);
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
                territoryGather.Add(p);
            }
            territoryRest = new float[territories.Count];
            territoryFilled = new bool[territories.Count];
            wolfQuota = new ZoneQuota[territories.Count];
            for (int t = 0; t < wolfQuota.Length; t++)
                if (territoryResident[t]) wolfQuota[t] = new ZoneQuota("wildlife.wolf" + t, territoryGather[t], ResidentMin, ResidentMax);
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

        // 진흙탕 둘레의 빈 땅 한 곳.
        bool PickWallow(Vector3 wallow, float near, out Vector3 point)
        {
            for (int i = 0; i < 40; i++)
            {
                var offset = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(WallowNear, WallowFar);
                if (!field.GroundPoint(wallow + offset, out point)) continue;
                if (AnyPlayerWithin(point, near) || field.Repels(point)) continue;
                return true;
            }
            point = default;
            return false;
        }

        // 멧돼지 서식지(L02): 생존자가 다가오면 진흙탕 둘레에 무리를 둔다. 서식지가 없는 섬에서는 아무것도 하지 않는다.
        void TickBoarZones(float dt)
        {
            if (boarZones == null)
            {
                boarZones = new List<Vector3>();
                boarZoneRadius = new List<float>();
                foreach (var zone in habitat.Zones)
                {
                    if (zone.Kind != WildlifeZoneKind.Boar) continue;
                    boarZones.Add(zone.Gather);
                    boarZoneRadius.Add(zone.Radius);
                }
                boarZoneFilled = new bool[boarZones.Count];
                boarQuota = new ZoneQuota[boarZones.Count];
                for (int z = 0; z < boarQuota.Length; z++) boarQuota[z] = new ZoneQuota("wildlife.boar" + z, boarZones[z], BoarGroupMin, BoarGroupMax);
            }
            if (boarZones.Count == 0) return;
            boarZoneWait -= dt;
            if (boarZoneWait > 0) return;
            boarZoneWait = WolfCheck;
            field.GetPlayerPositions(players);
            if (players.Count == 0) return;
            for (int z = 0; z < boarZones.Count; z++)
            {
                var home = boarZones[z];
                float radius = boarZoneRadius[z];
                // 모두 멀리 떠나 무리가 치워졌으면 다음에 올 때 다시 바로 채운다(오늘 잡은 만큼은 빼고).
                if (!AnyPlayerWithin(home, WolfPack.ResidentKeep)) boarZoneFilled[z] = false;
                if (!AnyPlayerWithin(home, PackWake + radius)) continue;
                int living = field.CountHomeBoars(home, WallowRoam), wanted = boarQuota[z].Wanted;
                // 이미 채운 뒤에 모자란 것은 날이 밝아 다시 채우는 몫이다. 이때는 사람 눈앞에서 나오지 않게 멀리 낸다.
                // 자리를 못 찾은 마리는 다음 확인 때 마저 채운다.
                while (living < wanted && PickWallow(home, boarZoneFilled[z] ? WolfNear : FirstNear, out var point) && field.SpawnBoarNear(point, home, WallowRoam)) living++;
                if (living >= wanted) boarZoneFilled[z] = true;
            }
        }

        // 사냥감 풀밭: 생존자가 다가오면 사슴 무리나 토끼 몇 마리를 둔다. 어느 쪽인지는 날마다 다르다.
        void TickMeadows(float dt)
        {
            meadowWait -= dt;
            if (meadowWait > 0) return;
            meadowWait = WolfCheck;
            if (meadows == null)
            {
                meadows = new List<ZoneQuota>();
                foreach (var zone in habitat.Zones)
                    if (zone.Kind == WildlifeZoneKind.Meadow)
                    {
                        meadows.Add(new ZoneQuota("wildlife.meadow" + meadows.Count, zone.Gather, MeadowMin, MeadowMax));
                        meadowRadius = zone.Radius;
                    }
            }
            if (meadows.Count == 0) return;
            field.GetPlayerPositions(players);
            foreach (var meadow in meadows)
            {
                if (!AnyPlayerWithin(meadow.Home, PackWake)) continue;
                int missing = meadow.Wanted - field.CountMeadowGame(meadow.Home, meadowRadius);
                if (missing <= 0) continue;
                bool deer = meadow.Roll / 16 % 2 == 0;
                for (int tries = 0; tries < 20 && missing > 0; tries++)
                {
                    var r = Random.insideUnitCircle * (meadowRadius * .8f);
                    if (!field.GroundPoint(meadow.Home + new Vector3(r.x, 0f, r.y), out var point) || AnyPlayerWithin(point, DeerNear)) continue;
                    int placed = field.SpawnMeadowGame(point, meadow.Home, deer ? missing : 1, deer);
                    missing -= placed;
                }
            }
        }

        // 서식지에 사는 동물이 잡혔다. 방장이 바뀌어 소속을 잃은 동물은 잡힌 자리로 알아본다.
        void OnGameKilled(WildlifeZoneKind kind, Vector3? home, Vector3 at)
        {
            IEnumerable<ZoneQuota> quotas = kind == WildlifeZoneKind.Boar ? boarQuota : kind == WildlifeZoneKind.Wolf ? wolfQuota : (IEnumerable<ZoneQuota>)meadows;
            if (quotas == null) return;
            float core = kind == WildlifeZoneKind.Boar ? WallowRoam : kind == WildlifeZoneKind.Wolf ? GatherRoam * 2 : meadowRadius;
            foreach (var quota in quotas)
                if (quota != null && (home == quota.Home || home == null && Flat2(at - quota.Home) < core * core))
                {
                    quota.NoteKill();
                    return;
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
