using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 생존자 근처 얕은 물(바다·강)에서 헤엄치는 물고기. 연못·샘에는 살지 않는다(12-29 사용자). 돌 창으로 찔러 잡는다(IslandField의 창 낚시).
    /// - 생존자가 물가에 있을 때만 주변 물에 몇 마리를 만들고, 모두에게서 멀어지면 없앤다(섬 전체에 두지 않음).
    /// - 천천히 물속을 돌아다니다가, 낚시 중이면 겨누는 곳 근처로 자주 지나간다. 빗나가면 놀라서 흩어진다.
    /// - 물인지는 IWaterMap(섬 생성)에 묻는다. 연못 수면 높이는 모르므로 가까운 물가 땅 높이를 수면으로 본다.
    /// 로컬 멀티(12-09): 방장 PC만 물고기를 만들고 움직인다(모든 생존자 둘레에). 참가자 PC(Remote)는 방장이 보낸
    /// 물고기만 두고 위치를 따라간다. 참가자가 잡으면 자기 화면에서 바로 없애고 방장에게 알리고(Caught),
    /// 빗나가 놀라게 한 것도 방장에게 알린다(ScareRequested). 방장이 없앤 물고기는 Removed로 모두에게 알린다.
    /// </summary>
    public sealed class FishSchool : System.IDisposable
    {
        /// <summary>날생선 색(은회색). 모닥불 꼬챙이에서 구울 때 이 색에서 갈색으로 바뀐다.</summary>
        public static readonly Color Scales = new Color(.58f, .64f, .68f);
        static readonly Color Back = new Color(.28f, .36f, .4f);

        // 생존자 한 명 둘레에 있는 물고기 수, 생존자에게서 만드는 거리(m), 모두에게서 이보다 멀면 없앰,
        // 생존자가 물에서 이만큼 안이어야 만듦(모두 임시값).
        const int MaxFish = 5;
        const float SpawnNear = 2f, SpawnFar = 8f, DespawnRange = 25f, WaterSearch = 8f;
        // 수면 바로 아래(.1m)에 있으면 바다 셰이더의 물가 거품(_FoamDistance)에 덮여 하얗게 보여서(12-09) 조금 깊이 헤엄친다.
        // 헤엄 빠르기·놀라 달아나는 빠르기(m/s), 달아나는 시간(초), 수면 아래 깊이(m).
        const float SwimSpeed = .5f, FleeSpeed = 3f, FleeSeconds = 2.5f, SwimDepth = .35f, MinSeaDepth = .8f, MinFreshDepth = .5f;
        // 바다 물고기(Animal pack, 길이 0.6~0.8m)는 몸이 커서 더 깊이 헤엄친다. 그래서 바다는 MinSeaDepth(0.8m) 이상인 곳에만 산다(12-15).
        // 너무 깊게 잡으면 물가에 선 생존자 둘레로 모여들 자리가 없어서 이 정도로 둔다.
        const float SeaSwimDepth = .45f;
        // 다음 목표까지 거리(m), 낚시 중 겨누는 곳으로 가는 비율, 그 둘레(m), 이보다 먼 낚시 자리에는 끌리지 않음.
        const float WanderRange = 2.5f, LureChance = .5f, LureRange = .8f, LurePull = 12f;
        // 헤엄 방향 바꾸기(12-18): 예전에는 목표에 닿으면 그 자리에 딱 서서 0.3초 쉬고, 새 목표(뒤쪽일 수도)로 초당 360°로 홱 돌며
        // 몸이 돌기도 전에 새 방향으로 미끄러져 갔다. 좁은 강에서는 둘레 2.5m 아무 데나 고른 목표가 자주 땅이라 서고 돌기를 더 자주 했다.
        // 이제 몸이 향한 쪽으로만 나아가며 CruiseTurn(°/s, 달아날 때 FleeTurn)으로 천천히 돌고, 목표 쪽과 몸 방향이 많이 다르면 느려진다.
        // 빠르기는 Accel(m/s², 달아날 때 FleeAccel)로 붙거나 줄고, 목표에 Arrive(m)만큼 다가오면 서지 않고 다음 목표로 이어 간다.
        // 다음 목표는 지금 가는 쪽(±WanderSpread°)부터 WanderMin~WanderRange(m) 앞에서 찾아서, 강에서는 물길을 따라간다.
        // RestChance 확률로만 RestMin~RestMax(초) 천천히 멈춰 떠 있다.
        const float CruiseTurn = 110f, FleeTurn = 320f, Accel = 1.2f, FleeAccel = 8f, Arrive = .4f;
        const float WanderMin = 1.2f, WanderSpread = 50f, RestChance = .25f, RestMin = .8f, RestMax = 2.5f;
        // 땅 속으로 헤엄치지 않게(12-18): 목표만 물인지 봐서 연못 물가가 굽은 곳에서는 가는 길이 땅을 지나갔다.
        // 목표까지 PathStep(m)마다 물이 충분히 깊은지 보고, 헤엄치는 동안에도 몸 앞 LookAhead(m)가 물인지 본다.
        const float PathStep = .4f, LookAhead = .35f;
        // 사람 경계(12-15): FearRange(m) 안에서 생존자가 StillSpeed(m/s)보다 빨리 움직이면 FleeRun만큼 달아난다.
        // 생존자가 GatherDelay(초) 넘게 가만히 있으면 GatherRange 안 물고기가 점점(GatherBuild초에 걸쳐 최대 GatherChance) 그 둘레
        // CuriousNear~CuriousFar(m)로 모여든다. 낚시하며 가만히 기다리면 물고기가 찌 가까이 온다.
        const float FearRange = 4f, StillSpeed = .35f, FleeRun = 5f;
        const float GatherDelay = 1.5f, GatherBuild = 6f, GatherChance = .85f, GatherRange = 9f, CuriousNear = 2f, CuriousFar = 5f;
        // 이 지점과 앞뒤·좌우 InWaterProbe(m) 모두 바로 옆이 물이어야 물 안으로 본다(물가 땅에 걸치지 않게).
        const float InWaterProbe = .3f, SpawnEvery = .5f, GoalRetry = .3f;
        // 참가자 PC에서 방장이 보낸 위치를 따라가는 빠르기(클수록 바로).
        const float Follow = 12f;
        static readonly Vector3[] Probes = { Vector3.zero, Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
        // 낚싯대 미끼(12-11): 찌로 다가가는 빠르기 배율, 찌 아래 깊이(m, 보이게 얕게), 입이 찌에 닿게 몸 중심을 찌에서 뺄 거리(m),
        // 미끼를 쪼며 앞뒤로 움직이는 폭(m)·빠르기.
        // (12-11 플레이 확인) 찌에서 떨어져 보여서 더 얕고 가깝게 붙였다.
        const float BaitSpeed = 1.3f, BaitDepth = .12f, BaitMouth = .08f, NibbleSway = .025f, NibbleRate = 9f;
        // 팩 바다 물고기(길이 0.6~0.8m)의 몸 가운데~입 거리(m).
        const float PackMouth = .26f;

        sealed class Fish
        {
            // 갈 곳을 못 찾았을 때 다시 찾기까지 남은 시간(초).
            public float retry;
            public long id;
            public Transform body;
            // 잡으면 얻는 것(농어·강꼬치고기·연어).
            public ResourceType species;
            // Animal pack 물고기면 헤엄 동작(없으면 null: 예전 코드 모양·인벤토리 모델).
            public PackMotion motion;
            public Vector3 goal;
            // speed: 이번 목표로 갈 빠르기(m/s), pace: 지금 빠르기(m/s, speed로 천천히 붙음), rest: 멈춰 떠 있을 남은 시간(초).
            public float speed, pace, rest, flee, wiggle;
            // 몸이 향한 수평 방향(헤엄쳐 나아가는 쪽).
            public Vector3 heading;
            // 낚싯대 찌를 물러 가는 물고기면 true. baitDir: 찌 쪽 방향(입이 찌를 향함).
            public bool bait;
            public Vector3 baitDir;
            // 몸 가운데에서 입까지(m). 팩 바다 물고기는 몸이 길어서 입이 더 앞에 있다.
            public float mouth;
            // 참가자: 방장이 보낸 위치·방향.
            public Vector3 shownAt;
            public Quaternion shownFacing;
        }

        readonly IWaterMap water;
        readonly Transform parent;
        readonly Material paint;
        readonly Mesh mesh;
        readonly List<Fish> fish = new List<Fish>();
        readonly List<Vector3> onePlayer = new List<Vector3>(1);
        readonly List<Vector3> oneLure = new List<Vector3>(1);
        // 생존자마다 지난 위치·빠르기(m/s)·가만히 있은 시간(초). players 순서대로(방장 목록은 순서가 잘 안 바뀜).
        readonly List<Vector3> lastPlayers = new List<Vector3>();
        readonly List<float> playerSpeed = new List<float>();
        readonly List<float> playerStill = new List<float>();
        List<Vector3> watched;
        float spawnClock;
        long nextId = 1;
        // 참가자: 잡았거나 방장이 없앤 물고기 번호. 늦게 도착한 위치 소식(순서 보장 없음)으로 다시 생기지 않게 막는다.
        readonly HashSet<long> gone = new HashSet<long>();

        /// <summary>참가자 PC면 true: 물고기를 만들거나 움직이지 않고 방장이 보낸 것만 보인다.</summary>
        public bool Remote { get; set; }

        /// <summary>방장·혼자: 물고기를 만들었다(id, 위치, 방향).</summary>
        public event System.Action<long, Vector3, Quaternion> Spawned;
        /// <summary>방장·혼자: 물고기를 없앴다(멀어짐·잡힘).</summary>
        public event System.Action<long> Removed;
        /// <summary>참가자: 내가 이 물고기를 잡았다(방장이 없애야 함).</summary>
        public event System.Action<long> Caught;
        /// <summary>참가자: 빗나간 창으로 point 둘레 radius 물고기를 놀라게 했다(방장이 흩어지게 해야 함).</summary>
        public event System.Action<Vector3, float> ScareRequested;

        public FishSchool(IWaterMap water, Transform parent, Material paint)
        {
            this.water = water;
            this.parent = parent;
            this.paint = paint;
            mesh = BuildMesh(1);
        }

        /// <summary>물고기 모양(길이 약 .3m × scale, 로컬 +z가 머리). 모델이 없을 때 쓴다.</summary>
        public static Mesh BuildMesh(float scale)
        {
            var s = new TreeCritters.Sculpt();
            s.Blob(new Vector3(0, 0, .02f) * scale, new Vector3(.04f, .05f, .13f) * scale, Scales, 7, 4);
            s.Blob(new Vector3(0, .02f, .02f) * scale, new Vector3(.03f, .03f, .11f) * scale, Back, 6, 3);
            // 꼬리지느러미: 납작한 두 장.
            s.Cone(new Vector3(0, 0, -.1f) * scale, new Vector3(0, .05f, -.17f) * scale, .015f * scale, Back, 3);
            s.Cone(new Vector3(0, 0, -.1f) * scale, new Vector3(0, -.05f, -.17f) * scale, .015f * scale, Back, 3);
            return s.Build("Fish");
        }

        /// <summary>혼자 할 때: 생존자 한 명. lure: 낚시 중 겨누는 곳(물고기가 자주 지나감). 낚시 중이 아니면 null.</summary>
        public void Tick(float dt, Vector3 player, Vector3? lure)
        {
            onePlayer.Clear();
            onePlayer.Add(player);
            oneLure.Clear();
            if (lure.HasValue) oneLure.Add(lure.Value);
            Tick(dt, onePlayer, oneLure);
        }

        /// <summary>players: 물고기를 둘 생존자 위치(방장은 참가자까지). lures: 지금 낚시 중인 자리들.</summary>
        public void Tick(float dt, List<Vector3> players, List<Vector3> lures)
        {
            if (water == null) return;
            if (Remote)
            {
                // 방장이 0.1초마다 보내는 위치를 부드럽게 따라간다.
                float t = 1 - Mathf.Exp(-Follow * dt);
                foreach (var f in fish)
                {
                    if (!f.body) continue;
                    f.body.position = Vector3.Lerp(f.body.position, f.shownAt, t);
                    f.body.rotation = Quaternion.Slerp(f.body.rotation, f.shownFacing, t);
                }
                Animate(dt);
                return;
            }
            TrackPlayers(dt, players);
            for (int i = fish.Count - 1; i >= 0; i--)
            {
                var f = fish[i];
                if (!NearAny(f.body.position, players, DespawnRange)) Remove(i);
                else
                {
                    Watch(f);
                    Swim(f, dt, lures);
                }
            }
            Animate(dt);
            if ((spawnClock -= dt) > 0) return;
            spawnClock = SpawnEvery;
            // 생존자마다 둘레 물고기가 모자라면 한 마리씩 만든다(같이 있으면 둘레 물고기를 함께 센다).
            foreach (var player in players)
                if (CountNear(player, SpawnFar + WanderRange) < MaxFish && water.WaterNear(player, WaterSearch) != WaterKind.None)
                    TrySpawn(player);
        }

        // 강에는 강꼬치고기와 연어, 바다에는 농어와 연어가 산다(12-29 사용자). 번호로 정해서 방장과 참가자가 같은 종을 보고,
        // 연어는 어느 물에서나 같은 번호라 강과 바다를 오가도 종이 바뀌지 않는다.
        ResourceType SpeciesOf(long id, Vector3 at) =>
            id % 2 == 1 ? ResourceType.Salmon : River(at) ? ResourceType.Pike : ResourceType.Perch;

        // 하구의 깊은 강은 바닥이 해수면보다 낮아 바다로도 잡히므로 강인지를 먼저 묻는다.
        bool River(Vector3 at) => water.TryGetPondColumn(at, out _, out _);

        // 강꼬치고기는 강에, 농어는 바다에 머문다. 찌를 따라 밖으로 나와 있으면 막지 않는다(그 자리에 갇히지 않게).
        bool Home(Fish f, Vector3 at)
        {
            if (f.species == ResourceType.Salmon) return true;
            bool river = f.species == ResourceType.Pike;
            return River(at) == river || River(f.body.position) != river;
        }

        /// <summary>물고기 무리와 상관없이 입질로 잡았을 때 그 물에 사는 종 하나.</summary>
        public ResourceType AnySpecies(Vector3 at) => SpeciesOf(Random.Range(0, 2), at);

        /// <summary>방장 판정용: 그 번호 물고기의 종류. 없으면 false.</summary>
        public bool TryGetSpecies(long id, out ResourceType species)
        {
            int i = Find(id);
            species = i >= 0 ? fish[i].species : ResourceType.Salmon;
            return i >= 0;
        }

        // Animal pack 물고기의 꼬리 동작: 놀라 달아날 때(참가자는 방장 위치를 빨리 따라갈 때) 빠른 헤엄.
        void Animate(float dt)
        {
            foreach (var f in fish)
            {
                if (f.motion == null) continue;
                bool dash = Remote ? (f.shownAt - f.body.position).sqrMagnitude > .04f : f.flee > 0;
                f.motion.Play(dash ? "DASH" : "SWIM");
                f.motion.Tick(dt);
            }
        }

        static bool NearAny(Vector3 at, List<Vector3> players, float range)
        {
            foreach (var p in players)
            {
                var gap = at - p;
                gap.y = 0;
                if (gap.sqrMagnitude <= range * range) return true;
            }
            return false;
        }

        int CountNear(Vector3 at, float range)
        {
            int count = 0;
            foreach (var f in fish)
            {
                var gap = f.body.position - at;
                gap.y = 0;
                if (gap.sqrMagnitude <= range * range) count++;
            }
            return count;
        }

        void TrySpawn(Vector3 player)
        {
            for (int tries = 0; tries < 4; tries++)
            {
                float a = Random.value * Mathf.PI * 2, r = Random.Range(SpawnNear, SpawnFar);
                var at = player + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r;
                if (!SwimPoint(at, player.y, out var point)) continue;
                var f = Add(nextId++, point, Quaternion.Euler(0, Random.value * 360, 0));
                f.goal = point;
                f.speed = SwimSpeed;
                f.wiggle = Random.value * 10;
                Spawned?.Invoke(f.id, point, f.body.rotation);
                return;
            }
        }

        Fish Add(long id, Vector3 position, Quaternion rotation)
        {
            var species = SpeciesOf(id, position);
            var body = Body(parent, species, out var motion);
            body.position = position;
            body.rotation = rotation;
            var f = new Fish { id = id, species = species, body = body, motion = motion, shownAt = position, shownFacing = rotation, mouth = motion != null ? PackMouth : BaitMouth };
            f.heading = FlatDir(rotation * Vector3.forward);
            fish.Add(f);
            return f;
        }

        // Animal pack 물고기(preview/animal 12-15). 팩 모델이 없을 때는 인벤토리의 물고기 모델, 그것도 없으면 예전 코드 모양을 쓴다.
        // 종은 만든 자리와 번호로 정해서 참가자도 같은 모델을 본다.
        Transform Body(Transform under, ResourceType type, out PackMotion motion)
        {
            motion = null;
            var species = PackModels.FishOf(type);
            if (PackModels.Prefab(species))
            {
                var holder = new GameObject("Fish " + species).transform;
                holder.SetParent(under, false);
                var pack = PackModels.Spawn(species, holder, Random.Range(.85f, 1.1f));
                foreach (var r in pack.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                motion = new PackMotion(pack, species);
                motion.Play("SWIM", true, Random.value);
                return holder;
            }
            var model = ItemModelShape.Fish(type, "Fish", under);
            if (model != null) return model;
            var body = new GameObject("Fish", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            body.SetParent(under, false);
            body.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = body.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = paint;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return body;
        }

        void Swim(Fish f, float dt, List<Vector3> lures)
        {
            f.flee -= dt;
            if (f.bait && Nibble(f, dt)) return;
            bool fleeing = f.flee > 0;
            var pos = f.body.position;
            var gap = f.goal - pos;
            gap.y = 0;
            float dist = gap.magnitude;
            // 멈춰 떠 있기가 끝나면 다음 목표로. 목표에 다 오면 서지 않고 바로 다음 목표를 고른다(가끔만 쉰다).
            // 미끼를 물러 가는 물고기는 찌에 닿을 때까지 목표를 바꾸지 않는다(예전에는 찌 0.2m 앞에서 다른 곳을 골라 입질이 오지 않았다).
            bool resting = f.rest > 0;
            if (resting && (f.rest -= dt) <= 0)
            {
                resting = false;
                PickGoal(f, lures);
            }
            else if (!resting && !f.bait && dist < Arrive && (f.retry -= dt) <= 0)
            {
                if (!fleeing && Random.value < RestChance) { f.rest = Random.Range(RestMin, RestMax); resting = true; }
                else PickGoal(f, lures);
            }
            gap = f.goal - pos;
            gap.y = 0;
            dist = gap.magnitude;
            // 갈 곳이 없으면(쉬는 중, 새 목표를 못 찾음) 천천히 선다.
            bool stop = resting || (!f.bait && dist < Arrive);
            var want = dist > 1e-3f ? gap / dist : f.heading;
            f.heading = Vector3.RotateTowards(f.heading, want, (fleeing ? FleeTurn : CruiseTurn) * Mathf.Deg2Rad * dt, 0);
            // 목표가 옆·뒤면 느려져서 제자리에서 돌듯 방향을 바꾼다(큰 원을 그리며 빙빙 돌지 않게).
            float target = stop ? 0 : (fleeing ? FleeSpeed : f.speed) * Mathf.Lerp(.2f, 1, Mathf.Clamp01(Vector3.Dot(f.heading, want)));
            if (f.bait) target *= Mathf.Clamp(dist / .6f, .25f, 1);
            f.pace = Mathf.MoveTowards(f.pace, target, (fleeing ? FleeAccel : Accel) * dt);
            // 찌 바로 앞에서는 입이 찌에 닿게 곧장 다가간다.
            var move = f.bait && dist < .4f ? want : f.heading;
            var step = move * (f.bait ? Mathf.Min(dist, f.pace * dt) : f.pace * dt);
            float swimY = f.goal.y;
            bool here = Column(pos, pos.y, out float hereY);
            if (here) swimY = hereY;
            // 물 안에 있는 물고기는 땅·얕은 물로 나아가지 않는다(앞을 보는 거리는 물가 가까운 목표를 넘지 않게).
            // 목표까지 길이 막혔거나, 목표를 바라보는데도 막혔으면 새 목표를 고른다. 목표 쪽으로 돌아서는 중이면 그대로 돈다.
            if (here && !f.bait && step.sqrMagnitude > 0 && !Column(pos + f.heading * Mathf.Min(LookAhead, dist) + step, pos.y, out _))
            {
                step = Vector3.zero;
                f.pace = Mathf.MoveTowards(f.pace, 0, FleeAccel * dt);
                if ((f.retry -= dt) <= 0)
                {
                    f.retry = GoalRetry;
                    if (Vector3.Dot(f.heading, want) > .95f || !PathClear(pos, f.goal))
                    {
                        f.rest = 0;
                        PickGoal(f, lures);
                    }
                }
            }
            var next = pos + step;
            next.y = Mathf.MoveTowards(pos.y, swimY, .5f * dt);
            f.body.position = next;
            // 몸을 좌우로 흔들며 나아간다(헤엄 동작이 있는 팩 물고기는 조금만). 느릴수록 덜 흔든다.
            f.wiggle += dt * (fleeing ? 14 : 6) * Mathf.Clamp01(f.pace / SwimSpeed + .4f);
            float sway = Mathf.Sin(f.wiggle) * (f.motion != null ? 4 : 10) * Mathf.Clamp01(f.pace / SwimSpeed + .3f);
            f.body.rotation = Quaternion.LookRotation(f.heading) * Quaternion.Euler(0, sway, 0);
        }

        // 미끼를 물러 간 물고기가 찌에 닿았으면 그 자리에서 찌를 쪼며 머문다(true). 아직 가는 중이면 false(평소처럼 헤엄).
        bool Nibble(Fish f, float dt)
        {
            var gap = f.goal - f.body.position;
            gap.y = 0;
            if (gap.sqrMagnitude > .01f) return false;
            f.wiggle += dt * NibbleRate;
            var at = f.goal + f.baitDir * (Mathf.Sin(f.wiggle) * NibbleSway);
            f.body.position = Vector3.MoveTowards(f.body.position, at, dt);
            var face = Quaternion.LookRotation(f.baitDir) * Quaternion.Euler(0, Mathf.Sin(f.wiggle * .5f) * 6, 0);
            f.body.rotation = Quaternion.RotateTowards(f.body.rotation, face, 360 * dt);
            f.heading = f.baitDir;
            f.pace = 0;
            return true;
        }

        /// <summary>
        /// 방장·혼자: lure(찌, 수면 높이) 둘레 range(m) 안에서 가장 가까운 물고기 한 마리를 찌로 보내 미끼를 물게 한다.
        /// 이미 보낸 물고기가 있으면 true. 보낼 물고기가 없거나 참가자 PC(물고기를 움직이지 않음)면 false.
        /// </summary>
        public bool TryBait(Vector3 lure, float range)
        {
            if (Remote) return false;
            Fish best = null;
            float bestGap = range * range;
            foreach (var f in fish)
            {
                if (!f.body) continue;
                if (f.bait) return true;
                if (f.flee > 0) continue;
                var gap = f.body.position - lure;
                gap.y = 0;
                if (gap.sqrMagnitude > bestGap) continue;
                bestGap = gap.sqrMagnitude;
                best = f;
            }
            if (best == null) return false;
            var dir = lure - best.body.position;
            dir.y = 0;
            dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : best.body.forward;
            best.bait = true;
            best.baitDir = dir;
            best.goal = new Vector3(lure.x, lure.y - BaitDepth, lure.z) - dir * best.mouth;
            best.speed = SwimSpeed * BaitSpeed;
            return true;
        }

        /// <summary>
        /// 물고기가 찌를 물었는지. 방장·혼자는 찌로 보낸 물고기가 찌에 다 와서 쪼기 시작했을 때만(지나가는 물고기는 세지 않음),
        /// 참가자는 방장이 보낸 위치로 입이 찌 수평 reach(m) 안에 있는지 본다.
        /// </summary>
        public bool Biting(Vector3 lure, float reach)
        {
            foreach (var f in fish)
            {
                if (!f.body || f.flee > 0) continue;
                if (!Remote)
                {
                    if (!f.bait) continue;
                    var left = f.goal - f.body.position;
                    left.y = 0;
                    if (left.sqrMagnitude <= .0025f) return true;
                    continue;
                }
                var mouth = f.body.position + f.body.forward * f.mouth - lure;
                mouth.y = 0;
                if (mouth.sqrMagnitude <= reach * reach) return true;
            }
            return false;
        }

        /// <summary>찌를 거뒀다: 미끼를 물러 가던 물고기는 다시 돌아다닌다(놀라게 하려면 Scare를 따로 부른다).</summary>
        public void ReleaseBait()
        {
            foreach (var f in fish)
            {
                if (!f.bait) continue;
                f.bait = false;
                if (f.body) f.goal = f.body.position;
            }
        }

        void PickGoal(Fish f, List<Vector3> lures)
        {
            var from = f.body.position;
            // 가까운 낚시 자리 하나에만 끌린다.
            Vector3? lure = null;
            float best = LurePull * LurePull;
            foreach (var l in lures)
            {
                var gap = l - from;
                gap.y = 0;
                if (gap.sqrMagnitude > best) continue;
                best = gap.sqrMagnitude;
                lure = l;
            }
            bool gather = Curious(from, out var still);
            for (int tries = 0; tries < 6; tries++)
            {
                Vector3 at;
                if (lure.HasValue && Random.value < LureChance)
                    at = lure.Value + Flat(Random.insideUnitCircle * LureRange);
                else if (gather)
                {
                    // 가만히 있는 생존자 쪽(물고기에서 본 방향 ±70°) 둘레로 모인다.
                    var toFish = from - still;
                    toFish.y = 0;
                    var side = Quaternion.Euler(0, Random.Range(-70f, 70f), 0) * (toFish.sqrMagnitude > 1e-4f ? toFish.normalized : Vector3.forward);
                    at = still + side * Random.Range(CuriousNear, CuriousFar);
                }
                else
                {
                    // 지금 가는 쪽 앞부터 보고(좁은 강에서는 물길을 따라가고, 뒤로 홱 돌지 않게), 안 되면 점점 넓게 본다.
                    float spread = tries < 3 ? WanderSpread : tries < 5 ? WanderSpread * 2.4f : 180f;
                    var dir = Quaternion.Euler(0, Random.Range(-spread, spread), 0) * f.heading;
                    at = from + dir * Random.Range(WanderMin, WanderRange);
                }
                // 가벼운 검사(수심·가는 길)를 먼저 하고 물가 검사(SwimPoint)는 마지막에.
                if (!Column(at, from.y, out _) || !PathClear(from, at) || !Home(f, new Vector3(at.x, from.y, at.z)) || !SwimPoint(at, from.y, out var point)) continue;
                f.goal = point;
                f.speed = SwimSpeed * Random.Range(.6f, 1.3f);
                return;
            }
            // 좁은 강에서는 갈 곳을 자주 못 찾는다. 바로 다음 프레임에 또 찾지 않고 잠깐 머문다.
            f.retry = GoalRetry;
        }

        // 생존자마다 이번 프레임 빠르기와 가만히 있은 시간을 잰다.
        void TrackPlayers(float dt, List<Vector3> players)
        {
            watched = players;
            while (playerSpeed.Count < players.Count)
            {
                playerSpeed.Add(0);
                playerStill.Add(0);
            }
            for (int i = 0; i < players.Count; i++)
            {
                float speed = 0;
                if (i < lastPlayers.Count && dt > 0)
                {
                    var moved = players[i] - lastPlayers[i];
                    moved.y = 0;
                    speed = moved.magnitude / dt;
                }
                playerSpeed[i] = speed;
                playerStill[i] = speed <= StillSpeed ? playerStill[i] + dt : 0;
            }
            lastPlayers.Clear();
            lastPlayers.AddRange(players);
        }

        // 가까이(FearRange)에서 움직이는 생존자가 있으면 미끼도 버리고 반대쪽으로 달아난다.
        void Watch(Fish f)
        {
            if (watched == null || f.flee > 0) return;
            for (int i = 0; i < watched.Count && i < playerSpeed.Count; i++)
            {
                if (playerSpeed[i] <= StillSpeed) continue;
                var away = f.body.position - watched[i];
                away.y = 0;
                if (away.sqrMagnitude > FearRange * FearRange) continue;
                f.bait = false;
                if (away.sqrMagnitude < 1e-4f) away = f.body.forward;
                away.y = 0;
                // 곧장 반대쪽이 물이 아니면 조금씩 비껴 본다.
                for (int tries = 0; tries < 4; tries++)
                {
                    var dir = Quaternion.Euler(0, (tries % 2 == 0 ? 1 : -1) * tries * 35f, 0) * away.normalized;
                    if (!SwimPoint(f.body.position + dir * FleeRun, f.body.position.y, out var p) || !Home(f, p) || !PathClear(f.body.position, p)) continue;
                    f.goal = p;
                    break;
                }
                f.flee = FleeSeconds;
                return;
            }
        }

        // from 둘레(GatherRange)에 가만히 있는 생존자가 있으면, 가만히 있은 시간만큼 커지는 확률로 그쪽에 모인다(true, still = 그 생존자).
        bool Curious(Vector3 from, out Vector3 still)
        {
            still = from;
            if (watched == null) return false;
            float best = GatherRange * GatherRange, chance = 0;
            for (int i = 0; i < watched.Count && i < playerStill.Count; i++)
            {
                var gap = watched[i] - from;
                gap.y = 0;
                if (gap.sqrMagnitude > best || playerStill[i] < GatherDelay) continue;
                best = gap.sqrMagnitude;
                still = watched[i];
                chance = Mathf.Clamp01((playerStill[i] - GatherDelay) / GatherBuild) * GatherChance;
            }
            return chance > 0 && Random.value < chance;
        }

        /// <summary>point 둘레 radius(m) 안의 물고기가 놀라 반대쪽으로 달아난다(빗나간 창). 참가자는 방장에게 알린다.</summary>
        public void Scare(Vector3 point, float radius)
        {
            if (Remote)
            {
                ScareRequested?.Invoke(point, radius);
                return;
            }
            foreach (var f in fish)
            {
                var away = f.body.position - point;
                away.y = 0;
                if (away.sqrMagnitude > radius * radius) continue;
                f.bait = false;
                if (away.sqrMagnitude < 1e-4f) away = Random.insideUnitSphere;
                away.y = 0;
                var at = f.body.position + away.normalized * WanderRange;
                if (SwimPoint(at, f.body.position.y, out var p) && Home(f, p) && PathClear(f.body.position, p)) f.goal = p;
                f.flee = FleeSeconds;
            }
        }

        /// <summary>point에서 수평 radius(m) 안의 가장 가까운 물고기를 잡는다(없앰). 잡았으면 true와 그 종류.</summary>
        public bool TryCatch(Vector3 point, float radius, out ResourceType species)
        {
            species = ResourceType.Salmon;
            int best = -1;
            float bestGap = radius * radius;
            for (int i = 0; i < fish.Count; i++)
            {
                var gap = fish[i].body.position - point;
                gap.y = 0;
                if (gap.sqrMagnitude > bestGap) continue;
                bestGap = gap.sqrMagnitude;
                best = i;
            }
            if (best < 0) return false;
            species = fish[best].species;
            // 참가자는 자기 화면에서 바로 없애고(잡은 느낌이 늦지 않게) 방장에게 알린다.
            if (Remote) Caught?.Invoke(fish[best].id);
            Remove(best);
            return true;
        }

        /// <summary>point에서 수평 radius(m) 안에 물고기가 있는지(겨누는 표시 색).</summary>
        public bool Any(Vector3 point, float radius)
        {
            foreach (var f in fish)
            {
                var gap = f.body.position - point;
                gap.y = 0;
                if (gap.sqrMagnitude <= radius * radius) return true;
            }
            return false;
        }

        // ---- 로컬 멀티

        /// <summary>방장: 지금 있는 물고기의 위치·방향(0.1초마다 보내기, 늦게 들어온 사람에게 보내기).</summary>
        public void Collect(List<long> ids, List<Vector3> positions, List<Quaternion> rotations)
        {
            ids.Clear();
            positions.Clear();
            rotations.Clear();
            foreach (var f in fish)
            {
                if (!f.body) continue;
                ids.Add(f.id);
                positions.Add(f.body.position);
                rotations.Add(f.body.rotation);
            }
        }

        /// <summary>참가자: 방장이 만든 물고기를 이 PC에도 둔다.</summary>
        public void SpawnRemote(long id, Vector3 position, Quaternion rotation)
        {
            if (gone.Contains(id) || Find(id) >= 0) return;
            Add(id, position, rotation);
        }

        /// <summary>참가자: 방장이 보낸 위치. 모르는 물고기면(만들기 소식을 놓침) 새로 둔다.</summary>
        public void SetPose(long id, Vector3 position, Quaternion rotation)
        {
            if (gone.Contains(id)) return;
            int i = Find(id);
            if (i < 0)
            {
                Add(id, position, rotation);
                return;
            }
            fish[i].shownAt = position;
            fish[i].shownFacing = rotation;
        }

        /// <summary>방장이 없앤 물고기(참가자), 참가자가 잡은 물고기(방장).</summary>
        public void RemoveById(long id)
        {
            int i = Find(id);
            if (i >= 0) Remove(i);
        }

        /// <summary>방장 판정용: 그 번호 물고기의 지금 자리. 없으면 false.</summary>
        public bool TryGetPosition(long id, out Vector3 position)
        {
            int i = Find(id);
            position = i >= 0 && fish[i].body != null ? fish[i].body.position : default;
            return i >= 0 && fish[i].body != null;
        }

        int Find(long id)
        {
            for (int i = 0; i < fish.Count; i++)
                if (fish[i].id == id) return i;
            return -1;
        }

        /// <summary>at이 물고기가 헤엄칠 수 있는 물 안이면 그 수면 바로 아래 점.</summary>
        public bool SwimPoint(Vector3 at, float nearY, out Vector3 point)
        {
            point = at;
            if (water.InStillWater(new Vector3(at.x, nearY, at.z))) return false;
            // 둘레가 물인지부터 본다. 땅에서 TrySurface를 부르면 5m 둘레의 물가를 다 뒤져서, 강가에서 프레임마다 15ms까지 썼다(12-17 프로파일러).
            foreach (var probe in Probes)
                if (!water.TryFindShore(new Vector3(at.x, nearY, at.z) + probe * InWaterProbe, .15f, out _, out _)) return false;
            if (!TrySurface(at, nearY, out float surface)) return false;
            float depth = Sea(at) ? SeaSwimDepth : SwimDepth;
            point = new Vector3(at.x, Column(at, nearY, out float swimY) ? swimY : surface - depth, at.z);
            return true;
        }

        // at에 물고기가 헤엄칠 만큼 깊은 물이 있으면 헤엄칠 높이(true). 물가 찾기(TryFindShore)를 하지 않아 매 프레임 불러도 가볍다.
        // 얕은 곳에서는 수면과 바닥 가운데쯤으로 올라와 바닥에 묻히지 않는다(민물은 수심 0.5m부터 사는데 0.35m 아래로 헤엄쳐 바닥에 닿았다).
        bool Column(Vector3 at, float nearY, out float swimY)
        {
            swimY = 0;
            if (water.InStillWater(new Vector3(at.x, nearY, at.z))) return false;
            if (water.TryGetPondColumn(new Vector3(at.x, nearY, at.z), out float surface, out float depth))
            {
                if (depth < MinFreshDepth) return false;
                swimY = surface - Mathf.Min(SwimDepth, depth * .5f);
                return true;
            }
            if (!water.TryGetWaterColumn(at, out surface, out depth) || depth < MinSeaDepth) return false;
            swimY = surface - Mathf.Min(SeaSwimDepth, depth * .5f);
            return true;
        }

        // from에서 to까지 곧장 헤엄쳐 가는 길이 PathStep마다 물(Column)인지. 물 밖(얕은 찌 아래 등)에서 시작했으면
        // 물에 들어갈 때까지는 보지 않는다(물 밖에 갇히지 않게).
        bool PathClear(Vector3 from, Vector3 to)
        {
            var gap = to - from;
            gap.y = 0;
            int steps = Mathf.CeilToInt(gap.magnitude / PathStep);
            bool entered = Column(from, from.y, out _);
            for (int i = 1; i < steps; i++)
            {
                bool ok = Column(from + gap * (i / (float)steps), from.y, out _);
                if (ok) entered = true;
                else if (entered) return false;
            }
            return true;
        }

        bool Sea(Vector3 at) => water.TryGetWaterColumn(at, out _, out float depth) && depth > 0;

        /// <summary>at의 수면 높이. 바다는 해수면, 연못은 가까운 물가 땅 높이로 본다.</summary>
        public bool TrySurface(Vector3 at, float nearY, out float surface)
        {
            surface = 0;
            // 강은 자리마다 수면 높이가 다르므로 섬이 아는 민물 수면을 먼저 쓴다. 얕은 여울에는 물고기가 없다.
            if (water.TryGetPondColumn(new Vector3(at.x, nearY, at.z), out surface, out float fresh)) return fresh >= MinFreshDepth;
            // 바다는 물고기가 잠길 만큼(MinSeaDepth) 깊어야 한다.
            if (water.TryGetWaterColumn(at, out surface, out float depth) && depth > 0) return depth >= MinSeaDepth;
            if (!water.TryFindShore(new Vector3(at.x, nearY, at.z), WanderRange * 2, out var edge, out _)) return false;
            surface = edge.y;
            return true;
        }

        static Vector3 Flat(Vector2 v) => new Vector3(v.x, 0, v.y);

        static Vector3 FlatDir(Vector3 v)
        {
            v.y = 0;
            return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward;
        }

        // 방장·혼자가 없애면 모두에게 알린다(참가자는 방장 소식으로만 없앤다).
        void Remove(int i)
        {
            var f = fish[i];
            f.motion?.Dispose();
            if (f.body) Object.Destroy(f.body.gameObject);
            fish.RemoveAt(i);
            if (Remote) gone.Add(f.id);
            else Removed?.Invoke(f.id);
        }

        public void Dispose()
        {
            foreach (var f in fish)
            {
                f.motion?.Dispose();
                if (f.body) Object.Destroy(f.body.gameObject);
            }
            fish.Clear();
            gone.Clear();
            Object.Destroy(mesh);
        }
    }
}
