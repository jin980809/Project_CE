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
        // 플레이어 CountRadius 안에 살아 있는 토끼가 MaxRabbits마리보다 적을 때만 내보낸다. 쥐는 섬에 나오지 않는다(12-29 사용자).
        const float CountRadius = 80f;
        const int MaxRabbits = 2;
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
        // 영역 안 서식지에 2~3마리 무리를 낸다. 잡혔으면 다음 날 아침까지 다시 내지 않는다(12-17).
        const int WolfTerritories = 2;
        const float TerritoryRadius = 40, TerritoryFromStart = 120, TerritoryApart = 120, PackWake = 110;
        const float WolfCheck = 5, WolfNear = 35;
        const int PackMin = 2, PackMax = 3;
        // 늑대 서식지 상주 무리(12-10 "서식지 주변에 좀 더 많이 머물러야"): 생존자가 서식지 가운데에서 ResidentWake(m) 안에 오면
        // 굴 앞 우두머리와 굴 둘레 순찰 구역 무리(아래 Sectors)를 채운다. 잡힌 늑대는 다음 날 아침에 다시 채운다(12-17). 상주 늑대는 생존자가 WolfPack.ResidentKeep(m)보다 멀어져야 치운다.
        const float ResidentWake = 250;
        // 늑대 서식지 순찰 범위(굴에서, 낮·밤 m, 레벨 디자인 피드백 12-17). 아침 리스폰이 잡힌 늑대를 서식지에 셀 때 쓴다.
        const float PatrolDay = 100, PatrolNight = 150;
        // 늑대 굴 순찰 고리(12-17 사용자): 굴 입구를 원점으로 반지름 DenClear(m) 원 바깥 ~ PatrolOuter(m) 안을 돈다. 낮·밤 같음.
        // 구역(60도씩, 한 팀 2마리)은 처음 두는 방위만 정한다. 두는 자리는 굴에서 SectorSpawnAt(m) 떨어진 구역 가운데 둘레 SectorSpawn 안.
        // 12-17 플레이테스트 뒤: 처음에는 사람이 다가오는 구역에 순찰 팀 하나만 두고, 나머지는 우두머리가 부를 때 한 팀씩(최대 Sectors 팀) 나온다.
        const int Sectors = 6, SectorWolves = 2;
        const float SectorDegrees = 360f / Sectors, DenClear = 60, PatrolOuter = 100, SectorSpawnAt = 80, SectorSpawn = 15;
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
        // 새·야생 닭(12-31 사용자: 다른 동물처럼 나오게). 생존자 CountRadius 안에 새가 MaxBirds보다 적으면 MinWait~MaxWait초마다
        // SpawnNear~SpawnFar 떨어진 가지에 한 마리. 닭은 CountRadius 안에 한 마리도 없으면 ChickenMinWait~ChickenMaxWait초마다
        // 맹수 서식지·늑대 영역 밖에 ChickenMin~Max마리 한 무리. 둘 다 멀어지면 치운다. 수치는 기획 확정 전 임시값.
        const float BirdFirstWait = 6, ChickenFirstWait = 12, ChickenMinWait = 45, ChickenMaxWait = 90;
        const int MaxBirds = 2, ChickenMin = 2, ChickenMax = 3;
        // 멧돼지 서식지 무리: 생존자가 서식지 가운데에서 PackWake 안에 들어오고 서식지에 멧돼지가 없으면 BoarGroupMin~Max마리.
        // 잡힌 멧돼지는 다음 날 아침에 다시 채운다(12-17). 늑대처럼 생존자가 WolfPack.ResidentKeep(m)보다 멀어져야 치운다.
        // 마릿수는 시트 AnimalSpawn 3504(인원 1~2·3~4·5~6명)를 따르고, 표에 없으면 BoarGroupMin~Max.
        const int BoarGroupMin = 2, BoarGroupMax = 3;
        const int BoarHabitatRow = 3504, PupRow = 3503;

        // 시트 AnimalSpawn 표의 마릿수. 인원별 칸이 비었으면 CountMin~CountMax에서 고르고, 그것도 없으면 0.
        internal static int SheetCount(int row, int people)
        {
            if (!Tables.AnimalSpawn.TryGet(row, out var r)) return 0;
            int? byPeople = people <= 2 ? r.CountSmall : people <= 4 ? r.CountLarge : r.CountXL;
            if (byPeople > 0) return byPeople.Value;
            return r.CountMin > 0 && r.CountMax >= r.CountMin ? Random.Range(r.CountMin.Value, r.CountMax.Value + 1) : 0;
        }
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
        // 서식지 반지름에 이만큼(m) 더한 안에 박치기 바위가 있으면 그 서식지 멧돼지는 대머리 멧돼지다.
        const float BaldRockMargin = 20;

        readonly IslandField field;
        readonly IWildlifeHabitat habitat;
        readonly List<Vector3> hidden = new List<Vector3>(), seen = new List<Vector3>(), players = new List<Vector3>();
        float wait = FirstWait, boarWait = BoarFirstWait, wolfWait = WolfCheck, deerWait = DeerFirstWait, birdWait = BirdFirstWait, chickenWait = ChickenFirstWait;
        List<Vector3> territories;
        List<float> territoryRadius;
        // 영역마다 오늘(WorldClock.Day) 잡힌 늑대 수와 그 날. 날이 바뀌면 다시 0(아침 리스폰, 12-17).
        int[] territoryKilled, territoryKillDay;
        // 늑대 서식지마다 순찰 구역별 무리와 오늘 잡힌 수.
        WolfPack[][] sectorPacks;
        int[][] sectorKilled, sectorKillDay;
        // 영역마다: 늑대 서식지(상주)인지, 상주 무리를 처음 다 채웠는지.
        List<bool> territoryResident;
        bool[] territoryFilled;
        // 상주 영역마다 무리가 나오는 자리(굴 입구 앞).
        List<Vector3> territoryGather;
        List<Vector3> boarZones;
        List<float> boarZoneRadius;
        int[] boarZoneKilled, boarZoneKillDay;
        // 서식지마다: 사람이 와서 한 번 채웠는지(그 뒤로는 눈앞에서 나오지 않게 멀리 둠), 머물 마릿수(0 = 아직 안 정함).
        bool[] boarZoneSeen;
        int[] boarZoneCount;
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
            field.WildKilled += OnWildKilled;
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
            TickBirds(dt);
            TickChickens(dt);
            wait -= dt;
            if (wait > 0) return;
            wait = Random.Range(MinWait, MaxWait);

            // 로컬 멀티(방장)에서는 사람마다 주변을 따로 본다. 혼자면 나 하나.
            field.GetPlayerPositions(players);
            if (players.Count > 0) field.DespawnBeyond(players[0], DespawnRadius);
            GroupPlayers();
            for (int g = 0; g < groupAt.Count; g++)
            {
                var player = Member(g);
                field.CountLiving(groupAt[g], CountRadius + groupReach[g], out int rabbits, out _);
                if (rabbits >= MaxRabbits) continue;
                if (!PickPoint(player, SpawnNear, out var point) || !field.SpawnRabbitNear(point))
                    wait = RetryWait;
            }
        }

        void TickBoars(float dt)
        {
            boarWait -= dt;
            if (boarWait > 0) return;
            boarWait = Random.Range(BoarMinWait, BoarMaxWait);
            field.GetPlayerPositions(players);
            GroupPlayers();
            for (int g = 0; g < groupAt.Count; g++)
            {
                var player = Member(g);
                if (field.CountBoars(groupAt[g], CountRadius + groupReach[g]) >= MaxBoars) continue;
                if (!PickPoint(player, BoarNear, out var point) || !field.SpawnBoarNear(point)) boarWait = RetryWait;
            }
        }

        void TickWolves(float dt)
        {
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

        // 떠도는 영역: 무리가 없고 생존자가 가까우면 한 무리. 오늘 이 영역에서 잡혔으면 다음 날 아침까지 비워 둔다(12-17).
        void TickWanderer(int t)
        {
            var home = territories[t];
            float radius = territoryRadius[t];
            if (KilledToday(territoryKilled, territoryKillDay, t) > 0) return;
            if (field.CountWolves(home, radius * 1.5f) > 0) return;
            if (!AnyPlayerWithin(home, PackWake)) return;
            if (!PickInside(home, radius, WolfNear, out var point)) return;
            int count = habitat.Zones.Count > 0 ? WanderPack : Random.Range(PackMin, PackMax + 1);
            field.SpawnWolfPackNear(point, home, radius, count);
        }

        // 늑대 서식지: 생존자가 다가오면 늑대를 채운다. 우두머리는 혼자 굴 입구를 지키고, 나머지 무리(2~3마리씩)는 서식지 안을
        // 돌아다닌다(가운데에서 낮 PatrolDay·밤 PatrolNight m, 레벨 디자인 피드백 12-17). 잡힌 늑대는 다음 날 아침에야 다시 채운다.
        // 모두 멀리 떠나 치워진 늑대는 돌아오면 바로 다시 둔다(오늘 잡힌 수만큼 덜).
        // 순찰 구역 배치가 바뀌면 콘솔에 남긴다(구역마다 살아 있는 늑대 수, 굴 입구에서 DenClear~PatrolOuter m 고리). Unity에서 확인용.
        int sectorLogged = -1;

        void LogSectors(int t)
        {
            int total = 0, filled = 0;
            var line = new System.Text.StringBuilder();
            for (int s = 0; s < Sectors; s++)
            {
                int n = Living(sectorPacks[t][s]);
                total += n;
                if (n > 0) filled++;
                line.Append(s == 0 ? "" : " ").Append((int)((s + .5f) * SectorDegrees)).Append("°:").Append(n);
            }
            int key = total * 10 + filled;
            if (key == sectorLogged) return;
            sectorLogged = key;
            Debug.Log($"[늑대 굴] 순찰 늑대 {total}마리, {filled}/{Sectors}구역 (굴 입구에서 {DenClear}~{PatrolOuter}m 고리) — {line}");
        }

        void TickResident(int t)
        {
            var home = territories[t];
            if (!AnyPlayerWithin(home, WolfPack.ResidentKeep)) territoryFilled[t] = false;
            if (!AnyPlayerWithin(home, ResidentWake)) return;
            TryPlacePups();
            // 우두머리를 잡은 뒤로는 굴을 다시 채우지 않는다(달아난 무리는 통을 든 사람을 쫓으러 돌아올 뿐, TickDen).
            if (GimmickStates.Get(GimmickKeys.WolfAlphaKilled) != 0) return;
            // 처음 채울 때는 이미 굴 앞에 와 있는 사람에게도 보이게 가까운 자리도 쓴다. 그 뒤로는 눈앞에서 튀어나오지 않게 멀리.
            float near = territoryFilled[t] ? WolfNear : FirstNear;
            var den = territoryGather[t];
            // 우두머리는 굴 안(통 자리)에 숨어 있다가 도입 연출이나 사람이 다가오면 입구로 나온다(12-17 사용자).
            if (!field.AlphaAlive() && !field.SpawnAlphaInDen(den, GatherRoam)) return;
            // 12-17 4인 플레이테스트 뒤 사용자: 서식지에 들어오면 순찰 무리 한 팀(GuardSlot)만 먼저 만나고, 그다음 우두머리를 만난다.
            // 나머지 무리는 미리 두지 않고 우두머리가 하울링으로 부를 때만 한 팀씩 새로 나온다(TickBossHelp → SpawnHelpPack).
            // 순찰 팀은 사람이 다가오는 쪽 구역 가운데(굴에서 SectorSpawnAt m)에 둔다. 잡힌 순찰 팀은 다음 날 아침에 다시 채우고,
            // 멀리 떠나 치워졌으면 돌아왔을 때 바로 다시 둔다.
            // 순찰 늑대를 모두(Sectors × SectorWolves마리, 부른 무리 포함) 잡았으면 더 내지 않는다(12-17 사용자). 잡은 수는 저장된다.
            if (GimmickStates.Get(GimmickKeys.WolfPatrolKilled) >= Sectors * SectorWolves) { territoryFilled[t] = true; return; }
            EnsureSectorArrays(t);
            var guard = sectorPacks[t][GuardSlot];
            int wanted = SectorWolves - KilledToday(sectorKilled[t], sectorKillDay[t], GuardSlot);
            if (Living(guard) == 0 && wanted > 0)
            {
                int s = ApproachSector(den);
                var way = Quaternion.Euler(0, (s + .5f) * SectorDegrees, 0) * Vector3.forward;
                var centre = den + way * SectorSpawnAt;
                // 자리를 못 찾으면 다음 확인 때 다시 본다.
                if (!PickInside(centre, SectorSpawn, near, out var point)) return;
                // 무리는 범위(Radius)의 70%를 넘으면 가운데로 돌아서므로(FieldWolf) 그만큼 넓혀 준다.
                sectorPacks[t][GuardSlot] = PatrolRing(field.SpawnWolfPackAt(point, den, PatrolOuter / .7f, wanted, PatrolOuter / .7f));
            }
            LogSectors(t);
            territoryFilled[t] = true;
        }

        // 순찰 팀이 쓰는 자리. 나머지 자리(1 ~ Sectors-1)는 우두머리가 부른 무리가 쓴다.
        const int GuardSlot = 0;

        // 굴 둘레 고리(DenClear ~ PatrolOuter) 안을 돌게 한다. 범위(Radius)의 70%를 넘으면 돌아서므로(FieldWolf) Radius는 PatrolOuter / .7.
        static WolfPack PatrolRing(WolfPack pack)
        {
            if (pack != null) pack.InnerRadius = DenClear;
            return pack;
        }

        void EnsureSectorArrays(int t)
        {
            if (sectorPacks[t] != null) return;
            sectorPacks[t] = new WolfPack[Sectors];
            sectorKilled[t] = new int[Sectors];
            sectorKillDay[t] = new int[Sectors];
        }

        // 굴에 가장 가까이 온 사람이 있는 구역(굴 입구에서 본 방위). 순찰 팀이 그 사람 앞을 막게 한다.
        int ApproachSector(Vector3 den)
        {
            field.GetPlayerPositions(sectorPlayers);
            float best = float.MaxValue;
            var nearest = den + Vector3.forward;
            foreach (var p in sectorPlayers)
            {
                float g = Flat2(p - den);
                if (g >= best) continue;
                best = g;
                nearest = p;
            }
            return SectorOf(den, nearest);
        }

        // ---- 늑대 굴 우두머리와 통 추격 (GDD 4-1, 12-16) ----
        // 우두머리가 잡히면 굴 둘레 ScatterRadius(m) 안의 늑대가 모두 달아난다. 굴 안 통을 누가 들면 달아났던 무리(적어도 ChaseMin마리)가
        // 돌아와 통을 든 사람을 쫓는다. 통을 든 사람이 굴에서 낮 100m·밤 150m(기획 표 WolfCanChaseDay·Night) 밖으로 나가면 그만둔다.
        // 달아난 늑대가 이미 치워졌으면 굴 너머 ReturnFrom(m)에서 그만큼 다시 낸다(한 번 들 때마다 한 번).
        // 무리가 서식지(가운데에서 밤 150m)를 돌아다니므로 그보다 넓게 본다(12-17).
        const float ScatterRadius = 180, ReturnFrom = 45, DenCheck = .5f;
        const float ChaseDayDefault = 100, ChaseNightDefault = 150;
        const int ChaseMin = 2;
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
        // 늑대 굴 안 통 둘레에 새끼 늑대. 섬 하나에 한 번만 나온다(잡혀도 다시 채우지 않음). 처음 둔 수와 잡은 수를 GimmickStates에 적어
        // 저장되게 하고(12-28), 섬을 다시 열거나 아침으로 되감으면 남은 수만큼만 다시 둔다. 새끼가 다치면 굴 둘레 늑대(우두머리가 잡혔으면
        // 달아났던 무리)가 RallySeconds 동안 굴 입구로 몰려온다. 입구 가까이 오면 평소처럼 사람을 알아채고 덤빈다.
        // 마릿수는 시트 AnimalSpawn 3503. 표에 없으면 2마리.
        const int PupFallback = 2;
        const float RallySeconds = 20;
        // 새끼는 굴 둘레(FieldWolfPup.Leash)를 벗어나지 않으므로 이 안(m)이면 모두 센다.
        const float PupsAround = 100;
        bool pupsFailed, rallying;
        float rallyLeft;

        void TryPlacePups()
        {
            if (pupsFailed) return;
            int total = GimmickStates.Get(GimmickKeys.WolfPupsPlaced);
            if (total <= 0)
            {
                field.GetPlayerPositions(players);
                total = SheetCount(PupRow, players.Count);
                if (total <= 0) total = PupFallback;
            }
            int left = total - GimmickStates.Get(GimmickKeys.WolfPupsKilled);
            if (left <= 0) return;
            // 굴 안 둥지에 눕혀 둔다(12-17 사용자). 둥지를 모르면 예전처럼 통 둘레.
            if (GimmickSpots.TryGet(GimmickSpots.WolfDenNest, out var nest))
            {
                FillPups(nest, total, left, true);
                return;
            }
            foreach (var can in EscapeSites.FuelCans)
            {
                if (can.Site != FuelSite.WolfHabitat || can.Prop == null) continue;
                // 누가 통을 굴 밖으로 옮겼으면 통을 따라 새끼를 새로 두지 않는다.
                if (TryDen(out var den) && Vector3.Distance(can.Prop.transform.position, den) > PupsAround) return;
                FillPups(can.Prop.transform.position, total, left, false);
                return;
            }
        }

        // 살아 있는 새끼가 left보다 적으면 모자란 만큼 둔다(처음, 섬을 다시 열었을 때, 아침으로 되감아 잡은 수가 줄었을 때).
        void FillPups(Vector3 home, int total, int left, bool nested)
        {
            GimmickStates.Set(GimmickKeys.WolfPupsPlaced, total);
            int missing = left - field.CountPups(home, PupsAround);
            if (missing <= 0) return;
            // 모델이 없으면 확인할 때마다 경고가 쌓이지 않게 그만둔다.
            if (field.SpawnPups(home, missing, nested) < missing) pupsFailed = true;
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
            GimmickStates.Set(GimmickKeys.WolfPupsKilled, GimmickStates.Get(GimmickKeys.WolfPupsKilled) + 1);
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
            denFled = Mathf.Max(denWolves.Count, ChaseMin);
            denReturned = false;
        }

        // ---- 굴 순찰 늑대 지원 (12-17 사용자) ----
        // 우두머리가 굴에 들어온 사람과 싸우는 동안 무리(2마리)가 한 팀씩 거든다. 순찰 팀이 아직 살아 있으면 그 팀이 먼저 거들고,
        // 거들던 팀이 모두 잡히면 우두머리가 하울링 소환 패턴으로 새 팀을 부른다(12-17 플레이테스트 뒤: 미리 깔린 무리를 끌어오지 않고
        // 부를 때만 새로 나옴). 싸움이 끝나면 놓아주어 제 자리로 돌아간다.
        WolfPack helpPack;

        void TickBossHelp()
        {
            var boss = field.LiveAlpha();
            if (boss == null || !boss.Fighting || sectorPacks == null)
            {
                if (boss != null) boss.HelpReady = false;
                ReleaseHelp();
                return;
            }
            boss.HelpReady = false;
            // 체력이 절반 아래로 떨어진 뒤부터 거든다(GDD 6-3). 그 전에는 순찰 팀이 제 구역만 지킨다(TickSectorGuard).
            if (helpPack == null && boss.HealthShare >= .5f) return;
            if (Living(helpPack) == 0)
            {
                helpPack = null;
                int t = ResidentTerritory();
                if (t < 0) return;
                EnsureSectorArrays(t);
                // 순찰 팀이 아직 살아 있으면 따로 부르지 않고 그 팀이 거든다.
                var guard = sectorPacks[t][GuardSlot];
                if (Living(guard) > 0) helpPack = guard;
                else
                {
                    int slot = FreeHelpSlot(t);
                    boss.HelpReady = slot >= 0 && GimmickStates.Get(GimmickKeys.WolfPatrolKilled) < Sectors * SectorWolves;
                    if (!boss.HelpReady || !boss.TakeHelpCall()) return;
                    helpPack = SpawnHelpPack(t, slot, boss.Body.position);
                    if (helpPack == null) return;
                }
            }
            foreach (var w in helpPack.Members)
                if (!w.Dead) w.Summon(boss.Body.position);
        }

        int ResidentTerritory()
        {
            if (territories == null) return -1;
            for (int t = 0; t < territories.Count; t++)
                if (territoryResident[t]) return t;
            return -1;
        }

        // 부른 무리가 쓸 빈 자리(살아 있는 늑대가 없는 자리). 없으면 -1.
        int FreeHelpSlot(int t)
        {
            for (int s = GuardSlot + 1; s < Sectors; s++)
                if (Living(sectorPacks[t][s]) == 0) return s;
            return -1;
        }

        // 하울링에 맞춰 굴 둘레(사람에게 보이지 않는 서식지 자리)에서 새 팀을 내보낸다. 우두머리 쪽으로 달려온다(Summon).
        WolfPack SpawnHelpPack(int t, int slot, Vector3 boss)
        {
            var den = territoryGather[t];
            int start = Random.Range(0, Sectors);
            for (int i = 0; i < Sectors; i++)
            {
                var way = Quaternion.Euler(0, (start + i + .5f) * SectorDegrees, 0) * Vector3.forward;
                var centre = den + way * SectorSpawnAt;
                if (!PickInside(centre, SectorSpawn, WolfNear, out var point)) continue;
                var pack = PatrolRing(field.SpawnWolfPackAt(point, den, PatrolOuter / .7f, SectorWolves, PatrolOuter / .7f));
                if (pack == null) continue;
                sectorPacks[t][slot] = pack;
                LogSectors(t);
                return pack;
            }
            return null;
        }

        void ReleaseHelp()
        {
            if (helpPack == null) return;
            foreach (var w in helpPack.Members)
                if (!w.Dead) w.Summon(null);
            helpPack = null;
        }

        static int Living(WolfPack pack)
        {
            if (pack == null) return 0;
            int count = 0;
            foreach (var w in pack.Members)
                if (!w.Dead) count++;
            return count;
        }

        // ---- 순찰 팀 지키기 (12-17 사용자) ----
        // 사람이 서식지 순찰 범위(굴 입구에서 PatrolOuter m, 낮·밤 같음) 안에 들어오면 순찰 팀(GuardSlot)이 스스로 덤벼든다.
        // 멀면(SectorProvoke 밖) 그 사람 쪽으로 달려가고, 가까워지면 울부짖고 달려든다. 모두 범위를 벗어나면 놓아주어 제자리로 돌아간다.
        // 우두머리가 부른 무리(나머지 자리)는 싸움이 끝나면 제자리를 돌아다니며 평소처럼 보이는 사람에게만 덤빈다.
        const float SectorProvoke = 25;
        bool[][] sectorAlerted;
        readonly List<Vector3> sectorPlayers = new List<Vector3>();

        void TickSectorGuard()
        {
            if (sectorPacks == null || territories == null) return;
            field.GetPlayerPositions(sectorPlayers);
            float reach = PatrolOuter;
            sectorAlerted ??= new bool[territories.Count][];
            for (int t = 0; t < territories.Count; t++)
            {
                if (!territoryResident[t] || sectorPacks[t] == null) continue;
                sectorAlerted[t] ??= new bool[Sectors];
                var den = territoryGather[t];
                for (int s = GuardSlot; s <= GuardSlot; s++)
                {
                    var pack = sectorPacks[t][s];
                    // 우두머리를 거들러 간 무리는 TickBossHelp가 맡는다.
                    if (Living(pack) == 0 || pack == helpPack) continue;
                    bool any = false;
                    var intruder = default(Vector3);
                    float best = float.MaxValue;
                    foreach (var p in sectorPlayers)
                    {
                        if (Flat2(p - den) > reach * reach) continue;
                        float g = Flat2(p - pack.Leader.Body.position);
                        if (g >= best) continue;
                        best = g;
                        intruder = p;
                        any = true;
                    }
                    if (!any)
                    {
                        if (!sectorAlerted[t][s]) continue;
                        sectorAlerted[t][s] = false;
                        foreach (var w in pack.Members)
                            if (!w.Dead) w.Summon(null);
                        continue;
                    }
                    sectorAlerted[t][s] = true;
                    foreach (var w in pack.Members)
                    {
                        if (w.Dead) continue;
                        if (Flat2(intruder - w.Body.position) <= SectorProvoke * SectorProvoke) w.Provoke();
                        else w.Summon(intruder);
                    }
                }
            }
        }

        // 굴 입구에서 본 point의 방위 구역(0 ~ Sectors-1). 구역 s는 (s, s+1) × SectorDegrees, 북쪽(+Z)에서 시계 방향.
        static int SectorOf(Vector3 den, Vector3 point)
        {
            var d = point - den;
            float angle = Mathf.Repeat(Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg, 360f);
            return Mathf.Min(Sectors - 1, (int)(angle / SectorDegrees));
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
            if (GimmickStates.Get(GimmickKeys.WolfAlphaKilled) == 0)
            {
                TickBossHelp();
                TickSectorGuard();
            }
            else ReleaseHelp();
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
                // 남은 무리 전체가 울부짖고 쫓아온다(GDD 6-3).
                foreach (var w in denWolves) w.Cry();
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
            GroupPlayers();
            for (int g = 0; g < groupAt.Count; g++)
            {
                var player = Member(g);
                if (field.CountWolves(groupAt[g], RoamClear + groupReach[g]) > 0) continue;
                if (!PickPoint(player, RoamNear, out var point) || Flat2(point - wolfStart) < RoamFromStart * RoamFromStart)
                {
                    roamWait = RetryWait;
                    continue;
                }
                int count = Random.Range(RoamPackMin, RoamPackMax + 1);
                if (!field.SpawnWolfPackNear(point, point, RoamRadius, count)) roamWait = RetryWait;
            }
        }

        // 12-18 사용자: 거점에 여럿이 모여 있으면 사람마다 주변을 따로 채워 한곳에 동물이 너무 많았다.
        // GroupRadius(m) 안에 모인 사람은 한 무리로 보고 무리 주변을 1인분으로 채운다. 멀리 떨어진 사람은 따로 무리가 되어 그 사람 주변에도 나온다.
        const float GroupRadius = 80f;
        // 무리마다 처음 사람 자리(가운데)와 가장 먼 사람까지 거리. 무리 주변은 CountRadius에 이 거리를 더해 센다.
        readonly List<Vector3> groupAt = new List<Vector3>();
        readonly List<float> groupReach = new List<float>();
        // 사람마다 속한 무리(players와 같은 순서).
        readonly List<int> groupOf = new List<int>();

        // players(막 GetPlayerPositions로 채운 목록)를 가까운 사람끼리 묶는다.
        void GroupPlayers()
        {
            groupAt.Clear();
            groupReach.Clear();
            groupOf.Clear();
            foreach (var player in players)
            {
                int found = -1;
                for (int g = 0; g < groupAt.Count && found < 0; g++)
                    if (Flat2(player - groupAt[g]) < GroupRadius * GroupRadius) found = g;
                if (found < 0)
                {
                    found = groupAt.Count;
                    groupAt.Add(player);
                    groupReach.Add(0f);
                }
                else groupReach[found] = Mathf.Max(groupReach[found], Mathf.Sqrt(Flat2(player - groupAt[found])));
                groupOf.Add(found);
            }
        }

        // 무리 g 안의 사람 하나(아무나). 그 사람 둘레에 내보내 매번 같은 쪽에만 나오지 않게 한다.
        Vector3 Member(int g)
        {
            int pick = Random.Range(0, players.Count);
            for (int i = 0; i < players.Count; i++)
            {
                int at = (pick + i) % players.Count;
                if (groupOf[at] == g) return players[at];
            }
            return groupAt[g];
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
            territoryKilled = new int[territories.Count];
            sectorPacks = new WolfPack[territories.Count][];
            sectorKilled = new int[territories.Count][];
            sectorKillDay = new int[territories.Count][];
            territoryKillDay = new int[territories.Count];
            territoryFilled = new bool[territories.Count];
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
        // 잡힌 멧돼지는 다음 날 아침에야 다시 채운다(레벨 디자인 피드백 12-17). 멀어져 치워진 것은 돌아오면 바로 다시 둔다.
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
                boarZoneSeen = new bool[boarZones.Count];
                boarZoneCount = new int[boarZones.Count];
                boarZoneKilled = new int[boarZones.Count];
                boarZoneKillDay = new int[boarZones.Count];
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
                int killed = KilledToday(boarZoneKilled, boarZoneKillDay, z);
                // 모두 멀리 떠나 무리가 치워졌으면 다음에 올 때 서식지 가까이에서도 다시 둔다.
                if (!AnyPlayerWithin(home, WolfPack.ResidentKeep)) boarZoneSeen[z] = false;
                if (!AnyPlayerWithin(home, PackWake + radius)) continue;
                // 떠돌다 가장자리에 들어온 멧돼지 한 마리 때문에 무리가 안 나오는 일이 없게, 서식지에 사는 것만 센다.
                int living = field.CountHomeBoars(home, WallowRoam);
                if (boarZoneCount[z] == 0)
                {
                    int sheet = SheetCount(BoarHabitatRow, players.Count);
                    boarZoneCount[z] = sheet > 0 ? sheet : Random.Range(BoarGroupMin, BoarGroupMax + 1);
                }
                int wanted = boarZoneCount[z] - killed;
                // 박치기 바위가 있는 서식지 멧돼지는 대머리 멧돼지다(GDD 4-1, 12-17).
                bool bald = RamTargets.AnyNear(home, radius + BaldRockMargin);
                // 이미 보고 있는 사람 눈앞에서는 튀어나오지 않게 멀리 둔다. 자리를 못 찾은 마리는 다음 확인 때 마저 채운다.
                while (living < wanted && PickWallow(home, boarZoneSeen[z] ? WolfNear : FirstNear, out var point) && field.SpawnBoarNear(point, home, WallowRoam, bald)) living++;
                boarZoneSeen[z] = true;
            }
        }

        // 잡힌 수(오늘). 날이 바뀌었으면(아침) 0으로 돌린다.
        static int KilledToday(int[] killed, int[] killDay, int i)
        {
            if (killDay[i] != WorldClock.Day)
            {
                killDay[i] = WorldClock.Day;
                killed[i] = 0;
            }
            return killed[i];
        }

        // 방장에서 동물이 잡혔다: 어느 영역·서식지 것인지 세어 둔다(다음 날 아침까지 그만큼 덜 채움).
        void OnWildKilled(object animal)
        {
            if (animal is FieldWolf wolf && territories != null)
            {
                // 굴 순찰 구역 무리면 그 구역에 센다.
                for (int t = 0; t < territories.Count; t++)
                    for (int s = 0; sectorPacks[t] != null && s < Sectors; s++)
                    {
                        if (wolf.Pack == null || sectorPacks[t][s] != wolf.Pack) continue;
                        KilledToday(sectorKilled[t], sectorKillDay[t], s);
                        sectorKilled[t][s]++;
                        GimmickStates.Set(GimmickKeys.WolfPatrolKilled, GimmickStates.Get(GimmickKeys.WolfPatrolKilled) + 1);
                        return;
                    }
                var at = wolf.Body.position;
                for (int t = 0; t < territories.Count; t++)
                {
                    float reach = territoryResident[t] ? PatrolNight * 1.2f : territoryRadius[t] * 2f;
                    if (Flat2(territories[t] - at) > reach * reach) continue;
                    KilledToday(territoryKilled, territoryKillDay, t);
                    territoryKilled[t]++;
                    return;
                }
            }
            else if (animal is FieldBoar boar && boarZones != null)
            {
                for (int z = 0; z < boarZones.Count; z++)
                {
                    if (boar.Home != boarZones[z]) continue;
                    KilledToday(boarZoneKilled, boarZoneKillDay, z);
                    boarZoneKilled[z]++;
                    return;
                }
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
            if (kind != WildlifeZoneKind.Meadow || meadows == null) return;
            foreach (var quota in meadows)
                if (home == quota.Home || home == null && Flat2(at - quota.Home) < meadowRadius * meadowRadius)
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
            GroupPlayers();
            for (int g = 0; g < groupAt.Count; g++)
            {
                var player = Member(g);
                if (field.CountDeerHerds(groupAt[g], CountRadius + groupReach[g]) >= MaxHerds) continue;
                // 늑대 영역 밖 서식지만 쓴다.
                if (!PickPoint(player, DeerNear, out var point) || InWolfTerritory(point)
                    || !field.SpawnDeerHerdNear(point, Random.Range(HerdMin, HerdMax + 1)))
                    deerWait = RetryWait;
            }
        }

        void TickBirds(float dt)
        {
            birdWait -= dt;
            if (birdWait > 0) return;
            birdWait = Random.Range(MinWait, MaxWait);
            field.GetPlayerPositions(players);
            GroupPlayers();
            for (int g = 0; g < groupAt.Count; g++)
            {
                if (field.CountBirds(groupAt[g], CountRadius + groupReach[g]) >= MaxBirds) continue;
                var player = Member(g);
                // 둘레에 앉을 나무가 없으면 다음 차례에 다시 본다.
                field.SpawnBirdWhere(p => Flat2(p - player) < SpawnFar * SpawnFar && !AnyPlayerWithin(p, SpawnNear));
            }
        }

        void TickChickens(float dt)
        {
            chickenWait -= dt;
            if (chickenWait > 0) return;
            chickenWait = Random.Range(ChickenMinWait, ChickenMaxWait);
            field.GetPlayerPositions(players);
            GroupPlayers();
            for (int g = 0; g < groupAt.Count; g++)
            {
                if (field.CountChickens(groupAt[g], CountRadius + groupReach[g]) > 0) continue;
                if (!PickPoint(Member(g), SpawnNear, out var point) || InWolfTerritory(point) || InBeastZone(point)
                    || field.SpawnChickens(point, Random.Range(ChickenMin, ChickenMax + 1)) == 0)
                    chickenWait = RetryWait;
            }
        }

        // 늑대·멧돼지 서식지 안인지.
        bool InBeastZone(Vector3 point)
        {
            foreach (var zone in habitat.Zones)
                if (zone.Kind != WildlifeZoneKind.Meadow && Flat2(point - zone.Center) < zone.Radius * zone.Radius) return true;
            return false;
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
                // 같은 무리의 다른 사람 바로 옆에서 튀어나오지 않게, 누구에게서든 near보다 가까운 점은 뺀다(12-18).
                if (d2 > far2 || AnyPlayerWithin(p, near) || d2 < near2 || field.LivingAnimalNear(p, Apart)) continue;
                (field.InView(p) ? seen : hidden).Add(p);
            }
            var pool = hidden.Count > 0 ? hidden : seen;
            point = pool.Count > 0 ? pool[Random.Range(0, pool.Count)] : default;
            return pool.Count > 0;
        }
    }
}
