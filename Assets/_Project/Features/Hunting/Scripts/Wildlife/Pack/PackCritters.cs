using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 섬 둘레 작은 동물과 물속 위험(preview/animal, 12-15). Animal pack 모델을 쓴다.
    // - 게: 바닷가 모래, 옆으로 걷다가 가까이 오면 재빨리 달아난다. 맨손(E)으로 잡거나 화살·창으로 잡는다.
    //   맨손으로 산 게를 잡으면 CrabPinch 확률로 집게에 찔려 출혈.
    // - 상어: 섬에서 멀리 떨어진 깊은 바다(SharkDepth 이상)에만 산다. 생존자가 그 바다에서 헤엄치면 다가와 문다(출혈).
    //   무기 데미지를 합쳐 SharkHealth만큼 맞으면 죽어 배를 위로 뒤집으며 수면 가까이 떠오르고, 다가가 E로 고기를 얻는다.
    // - 개구리·달팽이·나비·거위·독사: 12-15 사용자 요청으로 보류(Counts 0). 움직임 코드는 다시 쓸 수 있게 남겨 둔다.
    // 생존자 둘레에서만 만들고 멀어지면 없앤다. 게는 멀티에서 PC마다 따로 움직인다(나무 위 다람쥐·새처럼 맞추지 않음).
    // 상어(12-17 플레이테스트: 사람마다 다른 상어가 보였다)는 방장이 만들고 움직인다. 방장은 모든 사람(SharkPrey) 둘레에 한 마리씩 두고,
    // 바다에서 헤엄치거나 뗏목을 탄 사람 중 가까운 사람을 쫓는다. IslandField(Net)가 번호를 붙여 참가자에게 보내고(SharkSpawned),
    // 참가자(RemoteSharks)는 상어를 직접 만들지 않고 받은 위치·동작(SetSharkPose)만 따라간다. 맞히기·고기 얻기는 다른 동물처럼 방장이 판정한다.
    public sealed class PackCritters : System.IDisposable
    {
        /// <summary>방장이 상어에게 보여 주는 사람 한 명(자리 번호 -1 = 이 PC 생존자). atSea: 바다에서 헤엄치거나 뗏목을 타는 중.</summary>
        public struct SharkPrey
        {
            public int Slot;
            public Vector3 Position;
            public bool AtSea;
            // 뗏목 위(몰거나 갑판에 서 있음). 상어가 둘레를 맴돌다가 가끔 가장자리(SharkEdge) 사람에게 솟구친다(12-23 사용자). 가운데와 노 젓는 자리는 안전하다.
            public bool Rafting;
            // 타고 있는 뗏목. 못 찾았으면 null(그때는 맴돌기만 한다).
            public FieldRaft Raft;
        }

        /// <summary>섬(IslandField)이 알려 주는 것. 기능 사이를 직접 묶지 않으려고 대리자로 받는다.</summary>
        public sealed class Hooks
        {
            /// <summary>그 자리의 땅(연못 물 위는 아님). 없으면 false.</summary>
            public System.Func<Vector3, (bool ok, Vector3 point)> Land;
            /// <summary>몸을 그 자리로 옮길 때 딛는 땅. 깔아 둔 묶음 바닥에도 올라선다.</summary>
            public System.Func<Transform, Vector3, (bool ok, Vector3 point)> Step;
            /// <summary>바닥에 오르내리는 높이를 고르게 한 다음 자리.</summary>
            public System.Func<Transform, Vector3, Vector3> Ease;
            /// <summary>나무·바위에 막히면 true.</summary>
            public System.Func<Vector3, bool> Blocked;
            /// <summary>그 자리·눈높이의 동물이 사람을 알아챌 수 있으면 true(사이에 물체가 없음).</summary>
            public System.Func<Vector3, float, Vector3, bool> Aware;
            /// <summary>해안의 게 자리(모든 PC에서 같은 순서).</summary>
            public System.Func<IReadOnlyList<Vector3>> CrabSpots;
            /// <summary>생존자가 물림: 물린 자리, 밀려나는 방향·비율, 피해. 들어갔으면 true.</summary>
            public System.Func<Vector3, Vector3, float, bool> Bite;
            /// <summary>독사에게 물렸을 때 중독.</summary>
            public System.Action Venom;
            /// <summary>안내 문구.</summary>
            public System.Action<string> Notify;
            /// <summary>방장: 상어가 다른 참가자(자리 번호)를 물었다(상어 위치, 밀려나는 방향·비율, 피해).</summary>
            public System.Action<int, Vector3, Vector3, float> PeerBite;
            /// <summary>방장: 상어를 새로 만들었다. 네트워크 번호를 돌려준다(혼자면 0).</summary>
            public System.Func<Critter, long> SharkSpawned;
            /// <summary>번호가 있는 상어를 장면에서 치웠다.</summary>
            public System.Action<long> SharkGone;
            /// <summary>물보라: 수면 위 자리, 크기.</summary>
            public System.Action<Vector3, float> Splash;
            /// <summary>물에 번지는 피: 수면 자리, 맞은 순간이면 true(한꺼번에 퍼짐).</summary>
            public System.Action<Vector3, bool> Blood;
        }

        /// <summary>E로 잡을 수 있는 것.</summary>
        public enum Catch { None, Crab, DeadCrab, Shark }

        internal enum Kind { Crab, Frog, Snail, Butterfly, Goose, Viper, Shark }

        // 종류마다 생존자 둘레에 두는 수. 개구리·달팽이·나비·거위·독사는 보류(0).
        static readonly int[] Counts = { 0, 0, 0, 0, 0, 0, 1 };
        // 게는 해안 정해진 자리(Hooks.CrabSpots)에 2마리씩(12-28). 자리에서 돌아다니는 거리, 사람이 이 안(m)에 오면 만들고 더 멀어지면 치운다.
        public const int CrabsPerSpot = 2;
        const float CrabRoam = 10, CrabScatter = 5, CrabShow = 70, CrabHide = 85;
        // 만드는 거리(m). 모두에게서 Despawn보다 멀면 없앤다. 상어는 먼바다에 있어서 더 멀리까지 둔다.
        const float SpawnNear = 14, SpawnFar = 40, Despawn = 60, SpawnEvery = .7f;
        const float SharkSpawnNear = 30, SharkSpawnFar = 80, SharkDespawn = 110;
        // 땅 동물: 돌아다니는 반경(m), 걷기·달아나기 빠르기(m/s), 알아채는 거리(m).
        static readonly float[] WalkSpeed = { .35f, .5f, .03f, 1.2f, .6f, .35f, 2.2f };
        static readonly float[] RunSpeed = { 1.6f, 2.2f, .03f, 2f, 2.6f, 1.4f, 5f };
        static readonly float[] Alarm = { 3, 3, 0, 0, 5, 0, 0 };
        const float WanderRange = 4, FleeDistance = 7;
        // 독사(보류): 쉿 하는 거리, 무는 거리, 피해, 다시 물 때까지(초).
        const float ViperWarn = 4, ViperStrike = 1.3f, ViperDamage = 8, ViperRest = 3;
        // 상어: 바다 수심이 이만큼은 돼야 산다(물가에서 대략 50m 밖), 수면 아래 깊이, 생존자를 쫓는 거리, 무는 거리, 피해, 다시 물 때까지(초).
        const float SharkDepth = 8, SharkSwimDepth = 1.1f, SharkHunt = 22, SharkBiteReach = 2.2f, SharkDamage = 20, SharkRest = 5;
        // 맞으면 달아나지 않고 반격한다(12-23 사용자): 성난 시간(초), 그동안 쫓는 거리(m), 물고 빠지던 중이면 되돌아올 때까지·솟구칠 때까지 최대(초), 솟구친 뒤 다음까지(초).
        const float AngerSeconds = 12, AngerHunt = 45, AngerTurn = 1, AngerLunge = .4f, AngerWaitMin = 2, AngerWaitMax = 3.5f;
        // 출혈(AnimalWound와 같은 비율): 이 시간(초) 동안 최대 체력의 10%가 줄고, 끝나면 천천히 찬다. 출혈만으로는 죽지 않는다. 피를 흘리는 간격(초).
        const float SharkBleedSeconds = 10, SharkBleedShare = .1f, SharkRegenShare = .005f, SharkBleedMin = .05f, SharkDripEvery = .25f;
        // 뗏목 가운데에서 맴도는 거리(m, 갑판 가장자리에서 창 찌르기가 닿을 만큼 가깝게)와 그때 빠르기(m/s).
        const float SharkCircle = 3.4f, SharkCircleSpeed = 2.8f;
        // 솟구쳐 물기: 갑판 가장자리에서 이 안(m)에 있는 사람만 노린다. 다음 솟구치기까지(초).
        const float SharkEdge = .75f, LungeWaitMin = 7, LungeWaitMax = 12;
        // 가라앉아 겨누는 시간(이때 알리므로 피할 수 있다), 솟는 시간, 떠 있는 시간, 떨어지는 시간(초), 치켜드는 각도.
        const float LungeAim = .9f, LungeRise = .3f, LungeHold = .2f, LungeFall = .7f, LungePitch = 40;
        // 사냥: 체력(게는 화살 1·창 2, 상어는 무기 데미지: 화살 20 8번·던진 창 25 6번, GDD 6-3), 맨손으로 잡는 거리, 산 게를 잡다 찔릴 확률, 죽은 상어에게서 고기를 얻는 거리.
        const int CrabHealth = 1, SharkHealth = 150;
        public const float CatchReach = 1.4f, SharkReach = 4f, CrabPinch = .05f;
        // 맞을 판정 크기(모델 크기 1 기준, m). 게는 공, 상어는 꼬리~주둥이 캡슐.
        const float CrabRadius = .2f, SharkTail = 2.4f, SharkNose = 1.8f, SharkRadius = .75f;
        // 죽은 상어가 떠오르는 깊이(수면 아래, m).
        const float SharkFloat = .5f;
        // 죽은 상어가 배를 위로 뒤집는 데 걸리는 시간(초).
        const float SharkRollTime = 2;

        /// <summary>한 마리. 밖(IslandField)에서는 상어를 네트워크 동물로 다룰 때만 쓴다.</summary>
        public sealed class Critter
        {
            internal Kind kind;
            internal Transform body, model;
            internal PackMotion motion;
            // 맞으면 깜빡임(상어만, 나머지는 null).
            internal HitFlash flash;
            internal Vector3 goal;
            internal float timer, cooldown, phase, size;
            // 죽은 상어가 뒤집힌 정도(0 그대로, 1 배가 위).
            internal float belly;
            // 뗏목 옆 솟구치기: 지난 시간(하지 않는 중이면 -1), 다음까지 남은 시간, 노리는 뗏목과 가장자리(뗏목 기준), 시작 자세.
            internal float lunge = -1, lungeWait = 5;
            internal FieldRaft raft;
            internal Vector3 lungeEdge, lungeOut, lungeFrom;
            internal Quaternion lungeTurn;
            internal bool lungeBit, lungeWarned, breached;
            internal float health;
            // 게 자리 번호(CrabStock)와 그 자리. 게가 아니면 -1.
            internal int slot = -1;
            internal Vector3 home;
            // 상어: 성난 남은 시간, 출혈 남은 시간(방장), 참가자 화면의 출혈 여부, 다음 피까지, 방금 맞아 피가 터질 차례.
            internal float anger, bleedLeft, dripClock;
            internal bool netBleeding, bloodBurst;
            internal bool fleeing, floating, dead;
            // 네트워크(상어만): 번호, 참가자 화면이면 remote(방장 위치를 따라감), 방장이 보낸 위치·방향·동작.
            internal long netId;
            internal bool remote, netSet;
            internal Vector3 netPos;
            internal Quaternion netRot = Quaternion.identity;
            internal byte act;

            public long NetId => netId;
            public bool Dead => dead;
            public Transform Body => body;
            /// <summary>방장: 지금 동작(0 헤엄, 1 돌진, 2 물기, 3 솟구치려고 겨눔). 출혈 중이면 AnimalWound.BleedBit도 싣는다. 참가자 화면이 같은 동작을 튼다.</summary>
            public byte Act => bleedLeft > 0 ? (byte)(act | AnimalWound.BleedBit) : act;
            /// <summary>맞은 몸을 잠깐 하얗게 깜빡이고 피가 터진다. 맞힌 사람 화면에서 부른다(IslandField.HitAnimal).</summary>
            public void Flash()
            {
                flash?.Trigger(.22f);
                bloodBurst = true;
            }
        }

        // 상어 동작 번호(Act).
        const byte SwimAct = 0, DashAct = 1, BiteAct = 2, AimAct = 3;

        readonly Transform parent;
        readonly IWaterMap water;
        readonly Hooks hooks;
        readonly List<Critter> critters = new List<Critter>();
        readonly List<SharkPrey> prey = new List<SharkPrey>();
        float spawnClock;
        bool sharkWarned;

        /// <summary>참가자: 상어는 방장이 보낸 것만 둔다(직접 만들거나 움직이지 않음).</summary>
        public bool RemoteSharks { get; set; }

        public PackCritters(Transform parent, IWaterMap water, Hooks hooks)
        {
            this.parent = parent;
            this.water = water;
            this.hooks = hooks;
        }

        /// <summary>
        /// player: 이 PC 생존자 위치. inSea: 바다에서 헤엄치거나 뗏목을 타는 중. night: 밤이면 나비가 없다.
        /// others: 방장이면 다른 참가자들(상어가 함께 본다). 혼자·참가자는 null. rafting: 이 PC 생존자가 뗏목 위, raft: 그 뗏목.
        /// </summary>
        public void Tick(float dt, Vector3 player, bool inSea, bool night, List<SharkPrey> others = null, bool rafting = false, FieldRaft raft = null)
        {
            prey.Clear();
            prey.Add(new SharkPrey { Slot = -1, Position = player, AtSea = inSea, Rafting = rafting && inSea, Raft = raft });
            if (others != null && !RemoteSharks) prey.AddRange(others);
            if (!inSea) sharkWarned = false;
            for (int i = critters.Count - 1; i >= 0; i--)
            {
                var c = critters[i];
                bool shark = c.kind == Kind.Shark;
                // 참가자 화면의 상어는 방장이 치울 때까지 둔다. 방장 상어는 모든 사람에게서 멀어야 치운다.
                bool gone = !c.body || night && c.kind == Kind.Butterfly
                    || !c.remote && (shark ? FarFromAll(c.body.position, SharkDespawn) : c.kind == Kind.Crab ? Flat(c.body.position - player).sqrMagnitude > CrabHide * CrabHide
                        : Flat(c.body.position - player).sqrMagnitude > Despawn * Despawn);
                if (gone)
                {
                    Remove(i);
                    continue;
                }
                if (c.remote) FollowNet(c, dt, player, inSea);
                else if (c.dead) Dead(c, dt);
                else
                    switch (c.kind)
                    {
                        case Kind.Butterfly: Flutter(c, dt); break;
                        case Kind.Viper: Viper(c, dt, player); break;
                        case Kind.Shark: Shark(c, dt); break;
                        default: Walk(c, dt, player); break;
                    }
                if (shark)
                {
                    SharkSurface(c);
                    SharkBlood(c, dt);
                }
                c.motion.Tick(dt);
                c.flash?.Tick(dt);
            }
            if ((spawnClock -= dt) > 0) return;
            spawnClock = SpawnEvery;
            TickCrabs(player);
            for (int k = 0; k < Counts.Length; k++)
            {
                var kind = (Kind)k;
                if (kind == Kind.Butterfly && night) continue;
                if (kind == Kind.Shark)
                {
                    if (!RemoteSharks) SpawnSharks();
                    continue;
                }
                if (Count(kind) < Counts[k]) TrySpawn(kind, player);
            }
        }

        bool FarFromAll(Vector3 at, float far)
        {
            foreach (var p in prey)
                if (Flat(at - p.Position).sqrMagnitude <= far * far) return false;
            return true;
        }

        // 자리마다 2마리. 누가 잡았으면(다른 PC 포함) 이틀 뒤까지 비워 둔다.
        void TickCrabs(Vector3 player)
        {
            var spots = hooks.CrabSpots?.Invoke();
            if (spots == null || spots.Count == 0) return;
            for (int i = critters.Count - 1; i >= 0; i--)
                if (critters[i].kind == Kind.Crab && !critters[i].dead && (critters[i].slot >= CrabStock.Count || !CrabStock.Available(critters[i].slot))) Remove(i);
            int count = Mathf.Min(CrabStock.Count, spots.Count * CrabsPerSpot);
            for (int slot = 0; slot < count; slot++)
            {
                var home = spots[slot / CrabsPerSpot];
                if (Flat(home - player).sqrMagnitude > CrabShow * CrabShow || !CrabStock.Available(slot)) continue;
                bool here = false;
                foreach (var c in critters)
                    if (c.slot == slot && !c.dead) here = true;
                if (here) continue;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    var around = Random.insideUnitCircle * CrabScatter;
                    if (!Place(Kind.Crab, home + new Vector3(around.x, 0, around.y), out var point, out _)) continue;
                    var crab = Spawn(Kind.Crab, point, false);
                    crab.slot = slot;
                    crab.home = home;
                    break;
                }
            }
        }

        // 방장·혼자: 사람마다 둘레(SharkSpawnFar)에 상어가 Counts만큼 있게 한다. 여럿이 모여 있으면 한 마리를 같이 본다.
        void SpawnSharks()
        {
            int want = Counts[(int)Kind.Shark];
            foreach (var p in prey)
            {
                int near = 0;
                foreach (var c in critters)
                    if (c.kind == Kind.Shark && !c.dead && c.body && Flat(c.body.position - p.Position).sqrMagnitude <= SharkSpawnFar * SharkSpawnFar) near++;
                if (near < want) TrySpawn(Kind.Shark, p.Position);
            }
        }

        int Count(Kind kind)
        {
            int n = 0;
            foreach (var c in critters) if (c.kind == kind) n++;
            return n;
        }

        // 한 번에 몇 자리만 시험해 본다(못 찾으면 다음 차례에 다시).
        void TrySpawn(Kind kind, Vector3 player)
        {
            bool shark = kind == Kind.Shark;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                var around = Random.insideUnitCircle.normalized * (shark ? Random.Range(SharkSpawnNear, SharkSpawnFar) : Random.Range(SpawnNear, SpawnFar));
                var at = player + new Vector3(around.x, 0, around.y);
                if (!Place(kind, at, out var point, out bool floating)) continue;
                Spawn(kind, point, floating);
                return;
            }
        }

        bool DeepSea(Vector3 at, float depthNeeded, out float surface) =>
            water.WaterNear(at, .5f) == WaterKind.Sea & water.TryGetWaterColumn(at, out surface, out float depth) && depth >= depthNeeded;

        bool Place(Kind kind, Vector3 at, out Vector3 point, out bool floating)
        {
            point = at;
            floating = false;
            if (water == null) return false;
            switch (kind)
            {
                case Kind.Shark:
                    if (!DeepSea(at, SharkDepth, out float surface)) return false;
                    point = new Vector3(at.x, surface - SharkSwimDepth, at.z);
                    return true;
                case Kind.Goose when Random.value < .5f:
                    // 연못 위에 떠 있는 거위.
                    if (!water.TryGetPondColumn(at, out float pond, out float pondDepth) || pondDepth < .3f) return false;
                    point = new Vector3(at.x, pond - .05f, at.z);
                    floating = true;
                    return true;
            }
            var land = hooks.Land(at);
            if (!land.ok || hooks.Blocked(land.point)) return false;
            point = land.point;
            var near = water.WaterNear(point, 6);
            switch (kind)
            {
                case Kind.Crab: return near == WaterKind.Sea;
                case Kind.Frog:
                case Kind.Goose: return near == WaterKind.Fresh;
                case Kind.Butterfly:
                    point += Vector3.up * Random.Range(.6f, 1.6f);
                    return water.WaterNear(point, 12) != WaterKind.Sea;
                default: return water.WaterNear(point, 10) == WaterKind.None;
            }
        }

        Critter Spawn(Kind kind, Vector3 at, bool floating)
        {
            var body = new GameObject("Pack " + kind).transform;
            body.SetParent(parent, false);
            body.SetPositionAndRotation(at, Quaternion.Euler(0, Random.Range(0, 360f), 0));
            var species = Species(kind);
            float size = Random.Range(.9f, 1.1f);
            var model = PackModels.Spawn(species, body, size);
            var c = new Critter
            {
                kind = kind,
                body = body,
                model = model.transform,
                motion = new PackMotion(model, species),
                flash = kind == Kind.Shark ? SharkFlash(model) : null,
                goal = at,
                timer = Random.Range(1f, 4f),
                phase = Random.Range(0, 10f),
                size = PackModels.Scale(species) * size,
                health = kind == Kind.Shark ? SharkHealth : CrabHealth,
                floating = floating,
            };
            c.motion.Play(kind == Kind.Butterfly ? "FLY" : kind == Kind.Shark ? "SWIM" : kind == Kind.Viper ? "SLEEP" : "IDLE", true, Random.value);
            critters.Add(c);
            // 방장: 상어에 번호를 붙여 참가자에게 알린다.
            if (kind == Kind.Shark && hooks.SharkSpawned != null) c.netId = hooks.SharkSpawned(c);
            return c;
        }

        // 다른 짐승(늑대·사슴·멧돼지)과 같은 흰 깜빡임. 상어는 물속에 있어서 물 아래로도 보이게 한다.
        static HitFlash SharkFlash(GameObject model) => new HitFlash(model, new Color(1, 1, 1, .85f), true);

        // ---- 상어 네트워크 (참가자: 방장이 보낸 상어)

        /// <summary>참가자: 방장이 알려 준 상어를 같은 번호로 만든다. 이미 죽어 떠 있으면 dead.</summary>
        public Critter AddRemoteShark(long id, Vector3 position, Quaternion rotation, bool dead)
        {
            var body = new GameObject("Pack " + Kind.Shark).transform;
            body.SetParent(parent, false);
            body.SetPositionAndRotation(position, rotation);
            var model = PackModels.Spawn(PackSpecies.Shark, body, 1);
            var c = new Critter
            {
                kind = Kind.Shark,
                body = body,
                model = model.transform,
                motion = new PackMotion(model, PackSpecies.Shark),
                flash = SharkFlash(model),
                goal = position,
                size = PackModels.Scale(PackSpecies.Shark),
                health = SharkHealth,
                netId = id,
                remote = true,
                netPos = position,
                netRot = rotation,
                netSet = true,
            };
            critters.Add(c);
            if (dead)
            {
                // 늦게 들어왔을 때 이미 떠 있는 몸: 안내 없이 쓰러진 채로 둔다.
                c.dead = true;
                c.health = 0;
                c.belly = 1;
                c.motion.Play("DIE", true);
            }
            else c.motion.Play("SWIM", true, Random.value);
            return c;
        }

        /// <summary>참가자: 방장 쪽 상어 위치·방향·동작.</summary>
        public void SetSharkPose(Critter c, Vector3 position, Quaternion rotation, byte act)
        {
            if (c == null || c.dead) return;
            c.netPos = position;
            c.netRot = rotation;
            c.netSet = true;
            c.netBleeding = (act & AnimalWound.BleedBit) != 0;
            act = (byte)(act & ~AnimalWound.BleedBit);
            if (act == BiteAct && c.act != BiteAct) c.motion.Play("ATTACK", true);
            c.act = act;
        }

        /// <summary>참가자: 방장이 이 상어가 죽었다고 알렸다.</summary>
        public void KillShark(Critter c)
        {
            if (c == null || c.dead) return;
            c.dead = true;
            c.health = 0;
            c.motion.Play("DIE", true);
            SharkDownNotice(c);
        }

        /// <summary>
        /// 창 찌르기: origin에서 ahead로 reach(m) 안에 산 상어가 있으면 그 상어(없으면 null). 갑판에서 물속을 내려 찌르므로
        /// 높이 차는 따로 보고 수평으로 몸통과 잰다. point: 효과를 낼 자리.
        /// </summary>
        public Critter Stab(Vector3 origin, Vector3 ahead, float reach, out Vector3 point)
        {
            point = origin;
            Critter best = null;
            var ray = new Ray(origin, ahead);
            float nearest = reach;
            foreach (var c in critters)
            {
                if (c.kind != Kind.Shark || c.dead || !c.body || Mathf.Abs(c.body.position.y - origin.y) > 2.4f) continue;
                Vector3 tail = c.body.TransformPoint(0, 0, -SharkTail * c.size), nose = c.body.TransformPoint(0, 0, SharkNose * c.size);
                tail.y = nose.y = origin.y;
                if (!CapsuleHit(ray, tail, nose, SharkRadius * c.size + .2f, nearest, out float at)) continue;
                nearest = at;
                best = c;
                point = ray.GetPoint(at);
                point.y = c.body.position.y + .5f;
            }
            return best;
        }

        // 상어가 잡혔다는 안내는 근처(SharkHunt × 2 안) 사람에게만 띄운다(멀리 있는 방장 화면에 뜨지 않게).
        void SharkDownNotice(Critter c)
        {
            if (prey.Count > 0 && Flat(prey[0].Position - c.body.position).sqrMagnitude > 4 * SharkHunt * SharkHunt) return;
            hooks.Notify("상어를 잡았어요! 떠오르면 다가가서 [E]");
        }

        /// <summary>방장·혼자: 상어가 맞았다(화살 1, 창 2). 죽었으면 true.</summary>
        public bool HurtShark(Critter c, float damage, Vector3 from)
        {
            if (c == null || c.dead || c.remote) return false;
            Hurt(c, damage, from);
            return c.dead;
        }

        /// <summary>이 상어가 아직 장면에 있는지.</summary>
        public bool Has(Critter c) => c != null && critters.Contains(c);

        /// <summary>상어를 장면에서 치운다(고기를 얻었거나 방장이 치움).</summary>
        public void RemoveShark(Critter c)
        {
            int i = critters.IndexOf(c);
            if (i >= 0) Remove(i);
        }

        /// <summary>where인 자리의 죽은 게를 없앤다(흙에 덮였을 때).</summary>
        public void RemoveDeadCrabs(System.Predicate<Vector3> where)
        {
            for (int i = critters.Count - 1; i >= 0; i--)
                if (critters[i].kind == Kind.Crab && critters[i].dead && critters[i].body && where(critters[i].body.position)) Remove(i);
        }

        /// <summary>장면의 상어 전부(살아 있는 것과 떠 있는 죽은 것).</summary>
        public void CollectSharks(List<Critter> into)
        {
            into.Clear();
            foreach (var c in critters)
                if (c.kind == Kind.Shark && c.body) into.Add(c);
        }

        /// <summary>손 닿는 곳(SharkReach)의 죽은 상어. 없으면 null.</summary>
        public Critter NearestDeadShark(Vector3 player)
        {
            var found = Find(player, out _);
            return found != null && found.kind == Kind.Shark ? found : null;
        }

        // 참가자 화면: 방장 위치로 부드럽게 옮기고 동작을 맞춘다. 죽은 상어는 이 PC에서 떠오른다.
        void FollowNet(Critter c, float dt, Vector3 player, bool inSea)
        {
            if (c.dead)
            {
                Dead(c, dt);
                return;
            }
            if (c.netSet)
            {
                // 솟구치는 동안은 빨라서 바짝 따라간다.
                float step = 1 - Mathf.Exp((c.act >= BiteAct ? -16 : -8) * dt);
                c.body.position = (c.body.position - c.netPos).sqrMagnitude > 25 ? c.netPos : Vector3.Lerp(c.body.position, c.netPos, step);
                c.body.rotation = Quaternion.Slerp(c.body.rotation, c.netRot, step);
            }
            if (c.motion.Current == "ATTACK" && !c.motion.Finished) return;
            c.motion.Play(c.act == DashAct || c.act == AimAct ? "DASH" : "SWIM");
            // 방장 상어가 이 PC 생존자를 쫓아오면 여기서도 알린다.
            if (inSea && c.act == DashAct && !sharkWarned && Flat(player - c.body.position).sqrMagnitude < SharkHunt * SharkHunt)
            {
                sharkWarned = true;
                hooks.Notify(prey.Count > 0 && prey[0].Rafting ? "뗏목 옆으로 커다란 그림자가… 가장자리에서 떨어지세요!" : "물속에 커다란 그림자가… 바다에서 나가세요!");
            }
        }

        static PackSpecies Species(Kind kind)
        {
            switch (kind)
            {
                case Kind.Crab: return PackSpecies.Crab;
                case Kind.Frog: return PackSpecies.Frog;
                case Kind.Snail: return PackSpecies.Snail;
                case Kind.Butterfly: return PackSpecies.Butterfly;
                case Kind.Goose: return PackSpecies.Goose;
                case Kind.Viper: return PackSpecies.Viper;
                default: return PackSpecies.Shark;
            }
        }

        // ---- 사냥

        /// <summary>
        /// 화살·창이 ray를 따라 length(m) 안에서 산 게·상어에 맞으면 true. 게는 여기서 피해(damage, 화살 1·창 2)를 주고,
        /// 상어는 shark로 돌려준다(피해는 다른 동물처럼 방장이 판정: IslandField.HitAnimal → HurtShark).
        /// point: 맞은 자리, bone: 화살을 꽂을 곳(모델). 죽으면 그 자리에 쓰러진다.
        /// </summary>
        public bool Strike(Ray ray, float length, int damage, out Vector3 point, out Transform bone, out Critter shark)
        {
            point = Vector3.zero;
            bone = null;
            shark = null;
            Critter best = null;
            float nearest = length;
            foreach (var c in critters)
            {
                if (c.dead || c.kind != Kind.Crab && c.kind != Kind.Shark) continue;
                float at;
                if (c.kind == Kind.Crab)
                {
                    var center = c.body.position + Vector3.up * (.06f * c.size);
                    if (!SphereHit(ray, center, CrabRadius * c.size, nearest, out at)) continue;
                }
                else if (!CapsuleHit(ray, c.body.TransformPoint(0, 0, -SharkTail * c.size), c.body.TransformPoint(0, 0, SharkNose * c.size),
                             SharkRadius * c.size, nearest, out at)) continue;
                nearest = at;
                best = c;
            }
            if (best == null) return false;
            point = ray.GetPoint(nearest);
            bone = best.body;
            if (best.kind == Kind.Shark) shark = best;
            else Hurt(best, damage, ray.direction);
            return true;
        }

        void Hurt(Critter c, float damage, Vector3 from)
        {
            c.health -= damage;
            if (c.health <= 0)
            {
                c.dead = true;
                c.motion.Play("DIE", true);
                if (c.slot >= 0) CrabStock.Take(c.slot);
                if (c.kind == Kind.Shark) SharkDownNotice(c);
                return;
            }
            if (c.kind != Kind.Shark) return;
            // 상어는 맞으면 피를 흘리며 성나서 바로 덤빈다. 솟구치려고 겨누는 중에 맞아도 멈추지 않는다.
            c.bleedLeft = SharkBleedSeconds;
            c.anger = AngerSeconds;
            c.cooldown = Mathf.Min(c.cooldown, AngerTurn);
            c.lungeWait = Mathf.Min(c.lungeWait, AngerLunge);
            // 바다에 덤빌 사람이 없으면(물가에서 쏨) 화살이 온 쪽으로 다가온다. 얕은 곳 앞에서 멈춘다.
            var toward = -Flat(from);
            if (toward.sqrMagnitude > 1e-4f)
            {
                c.goal = c.body.position + toward.normalized * 15;
                c.timer = 6;
            }
        }

        // 죽은 게는 그 자리에 쓰러져 있다. 죽은 상어는 배를 위로 뒤집으며 천천히 수면 가까이 떠오른다.
        void Dead(Critter c, float dt)
        {
            if (c.kind != Kind.Shark) return;
            c.belly = Mathf.MoveTowards(c.belly, 1, dt / SharkRollTime);
            // 팩 상어에는 DIE 클립이 없어서 헤엄 동작이 남는다. 뒤집히는 동안 서서히 멈춘다.
            c.motion.Speed = 1 - c.belly;
            // 모델이 아니라 body를 몸 앞뒤 축으로 돌려서 박힌 화살도 같이 돈다. 앞 방향은 그대로라 매번 다시 구해도 된다.
            var forward = Flat(c.body.forward);
            // 솟구치다 죽었으면 치켜든 머리를 서서히 내린다.
            float pitch = Mathf.MoveTowards(-Mathf.Asin(Mathf.Clamp(c.body.forward.y, -1, 1)) * Mathf.Rad2Deg, 0, 90 * dt);
            if (forward.sqrMagnitude > 1e-4f)
                c.body.rotation = Quaternion.LookRotation(forward) * Quaternion.Euler(pitch, 0, 180 * Mathf.SmoothStep(0, 1, c.belly));
            if (water == null || !water.TryGetWaterColumn(c.body.position, out float surface, out _)) return;
            var p = c.body.position;
            p.y = Mathf.MoveTowards(p.y, surface - SharkFloat, (p.y > surface - SharkFloat ? 2.5f : .5f) * dt);
            c.body.position = p;
        }

        /// <summary>player 손이 닿는 곳의 잡을 거리(게 CatchReach, 죽은 상어 SharkReach) 안 가장 가까운 것.</summary>
        public Catch Nearest(Vector3 player)
        {
            var found = Find(player, out _);
            return found == null ? Catch.None : found.kind == Kind.Shark ? Catch.Shark : found.dead ? Catch.DeadCrab : Catch.Crab;
        }

        /// <summary>Nearest가 고르는 게·상어의 자리(E 대상을 겨루고, 안내용 동그란 E를 그 옆에 띄운다). 없으면 null.</summary>
        public Vector3? NearestPoint(Vector3 player)
        {
            var found = Find(player, out _);
            return found == null ? (Vector3?)null : found.body.position;
        }

        Critter Find(Vector3 player, out int index)
        {
            index = -1;
            var pick = new ProjectCE.Core.InteractPick();
            for (int i = 0; i < critters.Count; i++)
            {
                var c = critters[i];
                float reach;
                if (c.kind == Kind.Crab) reach = CatchReach;
                else if (c.kind == Kind.Shark && c.dead) reach = SharkReach;
                else continue;
                var gap = c.body.position - player;
                if (Mathf.Abs(gap.y) > reach + 1) continue;
                float d = Flat(gap).sqrMagnitude;
                if (d <= reach * reach && pick.Take(c.body.position, d)) index = i;
            }
            return index >= 0 ? critters[index] : null;
        }

        /// <summary>가장 가까운 것을 잡아 없애고 무엇이었는지 돌려준다(Nearest와 같은 것).</summary>
        public Catch Take(Vector3 player)
        {
            var c = Find(player, out int index);
            if (c == null) return Catch.None;
            var what = c.kind == Kind.Shark ? Catch.Shark : c.dead ? Catch.DeadCrab : Catch.Crab;
            // 화살에 죽은 게는 죽을 때 이미 알렸다.
            if (c.slot >= 0 && !c.dead) CrabStock.Take(c.slot);
            Remove(index);
            return what;
        }

        static bool SphereHit(Ray ray, Vector3 center, float radius, float length, out float at)
        {
            at = Vector3.Dot(center - ray.origin, ray.direction);
            if (at < 0 || at > length) return false;
            return (ray.GetPoint(at) - center).sqrMagnitude <= radius * radius;
        }

        // 선분 a~b 둘레 radius 캡슐과 ray가 length 안에서 만나는지(가장 가까운 점 어림, 짧은 화살 한 걸음이면 충분).
        static bool CapsuleHit(Ray ray, Vector3 a, Vector3 b, float radius, float length, out float at)
        {
            at = length;
            var end = ray.GetPoint(length);
            ClosestPoints(ray.origin, end, a, b, out float s, out var onRay, out var onBody);
            if ((onRay - onBody).sqrMagnitude > radius * radius) return false;
            at = s * length;
            return true;
        }

        static void ClosestPoints(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out Vector3 c1, out Vector3 c2)
        {
            var d1 = q1 - p1;
            var d2 = q2 - p2;
            var r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float t;
            if (a < 1e-6f) { s = 0; t = Mathf.Clamp01(f / e); }
            else
            {
                float c = Vector3.Dot(d1, r);
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0;
                t = (b * s + f) / e;
                if (t < 0) { t = 0; s = Mathf.Clamp01(-c / a); }
                else if (t > 1) { t = 1; s = Mathf.Clamp01((b - c) / a); }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
        }

        // ---- 움직임

        bool Sees(Critter c, Vector3 player) => hooks.Aware(c.body.position, .2f, player);

        // 땅 동물(게·개구리·달팽이·거위): 가만히 있다가 가까운 곳으로 걷고, 생존자가 다가오면 반대쪽으로 달아난다.
        void Walk(Critter c, float dt, Vector3 player)
        {
            int k = (int)c.kind;
            var away = Flat(c.body.position - player);
            if (Alarm[k] > 0 && away.sqrMagnitude < Alarm[k] * Alarm[k] && !c.fleeing && Sees(c, player))
            {
                c.fleeing = true;
                c.goal = c.body.position + away.normalized * FleeDistance;
            }
            var gap = Flat(c.goal - c.body.position);
            if (gap.sqrMagnitude < .04f)
            {
                c.fleeing = false;
                c.motion.Play("IDLE");
                if ((c.timer -= dt) > 0) return;
                c.timer = Random.Range(2f, 6f);
                var step = Random.insideUnitCircle * WanderRange;
                // 게는 제 자리에서 멀어지면 돌아온다.
                bool strayed = c.kind == Kind.Crab && Flat(c.body.position - c.home).sqrMagnitude > CrabRoam * CrabRoam;
                c.goal = (strayed ? Vector3.MoveTowards(c.body.position, c.home, WanderRange) : c.body.position) + new Vector3(step.x, 0, step.y) * (strayed ? .3f : 1);
                return;
            }
            float speed = c.fleeing ? RunSpeed[k] : WalkSpeed[k];
            var next = c.body.position + gap.normalized * Mathf.Min(gap.magnitude, speed * dt);
            if (c.floating)
            {
                // 연못 위 거위: 물 밖으로 나가지 않는다.
                if (water == null || !water.TryGetPondColumn(next, out float surface, out _))
                {
                    c.goal = c.body.position;
                    return;
                }
                next.y = surface - .05f;
                c.motion.Play("IDLE");
            }
            else
            {
                var land = hooks.Step(c.body, next);
                if (!land.ok || hooks.Blocked(land.point) || water != null && water.TryGetPondColumn(land.point, out _, out float depth) && depth > .15f)
                {
                    // 막히면 다른 곳을 고른다.
                    c.goal = c.body.position;
                    c.fleeing = false;
                    return;
                }
                next = hooks.Ease(c.body, land.point);
                c.motion.Play(c.fleeing && c.motion.Has("RUN") ? "RUN" : "WALK");
            }
            c.body.position = next;
            // 게는 옆으로 걷는다.
            var face = c.kind == Kind.Crab ? Quaternion.LookRotation(Vector3.Cross(Vector3.up, gap.normalized)) : Quaternion.LookRotation(gap.normalized);
            c.body.rotation = Quaternion.RotateTowards(c.body.rotation, face, 360 * dt);
        }

        // 나비(보류): 둘레 몇 m 안을 오르내리며 날아다닌다.
        void Flutter(Critter c, float dt)
        {
            c.phase += dt;
            var gap = c.goal - c.body.position;
            if (gap.sqrMagnitude < .05f || (c.timer -= dt) < 0)
            {
                c.timer = Random.Range(2f, 5f);
                var step = Random.insideUnitCircle * 3;
                var at = c.body.position + new Vector3(step.x, 0, step.y);
                var land = hooks.Land(at);
                if (land.ok) c.goal = land.point + Vector3.up * Random.Range(.5f, 1.8f);
                return;
            }
            var move = gap.normalized * (WalkSpeed[(int)Kind.Butterfly] * dt);
            move.y += Mathf.Sin(c.phase * 7) * .6f * dt;
            c.body.position += move;
            var flat = Flat(gap);
            if (flat.sqrMagnitude > 1e-4f) c.body.rotation = Quaternion.RotateTowards(c.body.rotation, Quaternion.LookRotation(flat), 270 * dt);
        }

        // 독사(보류): 자다가 생존자가 오면 고개를 들고 쉿, 더 오면 문다. 문 뒤에는 잠깐 쉰다.
        void Viper(Critter c, float dt, Vector3 player)
        {
            c.cooldown -= dt;
            var toPlayer = Flat(player - c.body.position);
            float gap = toPlayer.magnitude;
            if (c.motion.Current == "ATTACK" && !c.motion.Finished) return;
            if (gap > ViperWarn || !Sees(c, player))
            {
                c.motion.Play(gap > ViperWarn * 2 ? "SLEEP" : "IDLE");
                return;
            }
            if (toPlayer.sqrMagnitude > 1e-4f)
                c.body.rotation = Quaternion.RotateTowards(c.body.rotation, Quaternion.LookRotation(toPlayer), 200 * dt);
            if (gap > ViperStrike || c.cooldown > 0)
            {
                c.motion.Play("HISS", c.motion.Current == "HISS" && c.motion.Finished);
                return;
            }
            c.cooldown = ViperRest;
            c.motion.Play("ATTACK", true);
            if (hooks.Bite(c.body.position, toPlayer.normalized * .1f, ViperDamage))
            {
                hooks.Venom();
                hooks.Notify("독사에게 물렸어요! 독이 퍼져요");
            }
        }

        // 상어: 먼바다 깊은 곳을 천천히 돌다가, 그 바다에서 헤엄치는 사람(prey 중 가장 가까운 사람)을 쫓아와 문다.
        // 뗏목을 탄 사람은 따라와 바로 옆을 맴돌다가, 가끔 가장자리에 선 사람에게 솟구쳐 문다(TryLunge, 12-23 사용자). 가운데는 안전하다.
        // 깊이가 SharkDepth의 0.8배보다 얕은 곳으로는 들어가지 않아서 섬 가까이에는 오지 않는다.
        void Shark(Critter c, float dt)
        {
            c.cooldown -= dt;
            c.anger -= dt;
            bool angry = c.anger > 0;
            if (c.bleedLeft > 0)
            {
                float lost = SharkHealth * SharkBleedShare / SharkBleedSeconds * Mathf.Min(dt, c.bleedLeft);
                c.bleedLeft -= dt;
                c.health = Mathf.Max(Mathf.Min(c.health, SharkHealth * SharkBleedMin), c.health - lost);
            }
            else c.health = Mathf.Min(SharkHealth, c.health + SharkHealth * SharkRegenShare * dt);
            if (c.lunge >= 0 && Lunge(c, dt)) return;
            int victim = -1;
            float best = angry ? AngerHunt * AngerHunt : SharkHunt * SharkHunt;
            for (int i = 0; i < prey.Count; i++)
            {
                if (!prey[i].AtSea) continue;
                float gap = Flat(prey[i].Position - c.body.position).sqrMagnitude;
                if (gap >= best) continue;
                best = gap;
                victim = i;
            }
            bool hunting = victim >= 0 && c.cooldown <= 0;
            var player = hunting ? prey[victim].Position : c.body.position;
            var toPlayer = player - c.body.position;
            if (hunting && prey[victim].Slot < 0 && !sharkWarned)
            {
                sharkWarned = true;
                hooks.Notify(prey[victim].Rafting ? "뗏목 옆으로 커다란 그림자가… 가장자리에서 떨어지세요!" : "물속에 커다란 그림자가… 바다에서 나가세요!");
            }
            c.act = c.motion.Current == "ATTACK" && !c.motion.Finished ? BiteAct : hunting || angry || c.cooldown > SharkRest - 2 ? DashAct : SwimAct;
            Vector3 target;
            bool circling = false;
            if (hunting && prey[victim].Rafting)
            {
                // 뗏목 둘레 SharkCircle(m)을 맴돈다. 물에 빠지면 바로 덤빈다.
                var raft = prey[victim].Raft;
                var center = raft ? raft.transform.position : player;
                var toCenter = Flat(center - c.body.position);
                circling = toCenter.magnitude < SharkCircle + 2.5f;
                if (raft && circling && (c.lungeWait -= dt) <= 0 && TryLunge(c, raft)) return;
                var inward = toCenter.normalized;
                target = center - inward * SharkCircle + Vector3.Cross(Vector3.up, inward) * SharkCircle;
            }
            else if (hunting)
            {
                target = player;
                if (toPlayer.magnitude < SharkBiteReach)
                {
                    c.cooldown = SharkRest;
                    c.motion.Play("ATTACK", true);
                    c.act = BiteAct;
                    var push = Flat(toPlayer).normalized * .5f;
                    if (prey[victim].Slot < 0) hooks.Bite(c.body.position, push, SharkDamage);
                    else hooks.PeerBite?.Invoke(prey[victim].Slot, c.body.position, push, SharkDamage);
                    // 물고 나서 반대쪽으로 빠진다.
                    c.goal = c.body.position - Flat(toPlayer).normalized * 15;
                    return;
                }
            }
            else
            {
                if (Flat(c.goal - c.body.position).sqrMagnitude < 4 || (c.timer -= dt) < 0)
                {
                    c.timer = Random.Range(6f, 12f);
                    var step = Random.insideUnitCircle.normalized * Random.Range(8f, 16f);
                    var at = c.body.position + new Vector3(step.x, 0, step.y);
                    if (water != null && DeepSea(at, SharkDepth, out float s)) c.goal = new Vector3(at.x, s - SharkSwimDepth, at.z);
                }
                target = c.goal;
            }
            if (c.motion.Current == "ATTACK" && !c.motion.Finished) return;
            float speed = circling ? SharkCircleSpeed : hunting || angry ? RunSpeed[(int)Kind.Shark] : WalkSpeed[(int)Kind.Shark];
            c.motion.Play(hunting || angry || c.cooldown > SharkRest - 2 ? "DASH" : "SWIM");
            var dir = Flat(target - c.body.position);
            if (dir.sqrMagnitude < 1e-4f) return;
            var next = c.body.position + c.body.forward * (speed * dt);
            // 얕은 곳으로는 들어가지 않는다(섬 가까이 오지 않게). 수면 높이는 그 자리 기준.
            if (water != null && DeepSea(next, SharkDepth * .8f, out float surface))
            {
                next.y = Mathf.MoveTowards(c.body.position.y, hunting ? Mathf.Min(player.y, surface - .6f) : surface - SharkSwimDepth, dt);
                c.body.position = next;
            }
            else c.goal = c.body.position - c.body.forward * 10;
            c.body.rotation = Quaternion.RotateTowards(c.body.rotation, Quaternion.LookRotation(dir.normalized), (hunting || angry ? 90 : 35) * dt);
        }

        // 이 뗏목 가장자리에 선 사람이 상어 쪽에 있으면 솟구치기를 시작한다.
        bool TryLunge(Critter c, FieldRaft raft)
        {
            foreach (var p in prey)
            {
                if (!p.AtSea || p.Raft != raft || raft.EdgeGap(p.Position, out var edge, out var outward) > SharkEdge) continue;
                // 뗏목 밑을 가로지르지 않게 같은 쪽을 지날 때만.
                if (Vector3.Dot(Flat(c.body.position - edge).normalized, outward) < .5f) continue;
                if (water == null || !DeepSea(edge + outward * 2.6f, SharkDepth * .8f, out _)) continue;
                c.lunge = 0;
                c.raft = raft;
                c.lungeEdge = raft.transform.InverseTransformPoint(edge);
                c.lungeOut = raft.transform.InverseTransformDirection(outward);
                c.lungeFrom = c.body.position;
                c.lungeTurn = c.body.rotation;
                c.lungeBit = false;
                c.act = AimAct;
                return true;
            }
            return false;
        }

        // 솟구치기 한 프레임: 가라앉아 겨눔 → 물 밖으로 머리를 내밀며 물기 → 옆으로 돌며 떨어짐. 끝났으면 false.
        // 팩에 이 동작이 없어서 ATTACK 클립에 몸 움직임을 얹는다. 위치·방향이 그대로 참가자에게 가므로 따로 보낼 것은 없다.
        bool Lunge(Critter c, float dt)
        {
            float before = c.lunge;
            c.lunge += dt;
            float t = c.lunge - LungeAim;
            if (!c.raft || t >= LungeRise + LungeHold + LungeFall)
            {
                EndLunge(c);
                return false;
            }
            // 뗏목이 움직여도 그 가장자리를 따라간다.
            var edge = c.raft.transform.TransformPoint(c.lungeEdge);
            var outward = Flat(c.raft.transform.TransformDirection(c.lungeOut)).normalized;
            if (water == null || !water.TryGetWaterColumn(edge + outward * 2.6f, out float surface, out _))
            {
                EndLunge(c);
                return false;
            }
            Vector3 low = edge + outward * 2.6f, top = edge + outward;
            low.y = surface - 1.5f;
            top.y = surface + .1f;
            var face = Quaternion.LookRotation(-outward);
            if (t < 0)
            {
                float k = Mathf.SmoothStep(0, 1, c.lunge / LungeAim);
                c.act = AimAct;
                c.motion.Play("DASH");
                c.body.SetPositionAndRotation(Vector3.Lerp(c.lungeFrom, low, k), Quaternion.Slerp(c.lungeTurn, face, k));
                return true;
            }
            c.act = BiteAct;
            if (before < LungeAim) c.motion.Play("ATTACK", true);
            float rise = 1 - Mathf.Clamp01(t / LungeRise);
            float fall = Mathf.SmoothStep(0, 1, (t - LungeRise - LungeHold) / LungeFall);
            float lift = (1 - rise * rise) * (1 - fall);
            // 떨어지면서 맴돌던 방향으로 돌아서 뗏목 밑으로 파고들지 않게 한다.
            c.body.SetPositionAndRotation(Vector3.Lerp(low, top, lift), face * Quaternion.Euler(0, 80 * fall, 0) * Quaternion.Euler(-LungePitch * lift, 0, 0));
            if (c.lungeBit || t < LungeRise) return true;
            c.lungeBit = true;
            foreach (var p in prey)
            {
                // 겨누는 동안 가운데로 물러났으면 빗나간다.
                if (!p.AtSea || p.Raft != c.raft || c.raft.EdgeGap(p.Position, out _, out _) > SharkEdge || Flat(p.Position - edge).magnitude > 1.3f) continue;
                // 갑판 안쪽으로 조금만 민다(반대편 물에 빠지지 않게).
                var push = -outward * .3f;
                if (p.Slot < 0) hooks.Bite(c.body.position, push, SharkDamage);
                else hooks.PeerBite?.Invoke(p.Slot, c.body.position, push, SharkDamage);
            }
            return true;
        }

        static void EndLunge(Critter c)
        {
            c.lunge = -1;
            c.raft = null;
            c.lungeWait = c.anger > 0 ? Random.Range(AngerWaitMin, AngerWaitMax) : Random.Range(LungeWaitMin, LungeWaitMax);
        }

        // 모든 PC: 맞은 순간 피가 터지고, 출혈 중인 동안 지나간 수면에 피가 번진다.
        void SharkBlood(Critter c, float dt)
        {
            bool bleeding = !c.dead && (c.remote ? c.netBleeding : c.bleedLeft > 0);
            c.dripClock -= dt;
            bool drip = bleeding && c.dripClock <= 0;
            if (!c.bloodBurst && !drip) return;
            bool burst = c.bloodBurst;
            c.bloodBurst = false;
            c.dripClock = SharkDripEvery;
            var at = c.body.position;
            if (water == null || !water.TryGetWaterColumn(at, out float surface, out _)) return;
            hooks.Blood?.Invoke(new Vector3(at.x, surface, at.z), burst);
        }

        // 모든 PC: 주둥이가 수면을 뚫고 나오거나 들어갈 때 물보라를 내고, 솟구치려고 겨누면 가장자리의 이 PC 생존자에게 알린다.
        void SharkSurface(Critter c)
        {
            var nose = c.body.TransformPoint(0, 0, SharkNose * c.size);
            if (water != null && water.TryGetWaterColumn(nose, out float surface, out _))
            {
                bool above = nose.y > surface + (c.breached ? 0 : .15f);
                if (above != c.breached)
                {
                    c.breached = above;
                    hooks.Splash?.Invoke(new Vector3(nose.x, surface, nose.z), above ? 1 : 1.3f);
                }
            }
            if (c.dead || c.act != AimAct)
            {
                c.lungeWarned = false;
                return;
            }
            if (c.lungeWarned || prey.Count == 0) return;
            c.lungeWarned = true;
            var me = prey[0];
            if (me.Raft && me.Raft.EdgeGap(me.Position, out _, out _) <= SharkEdge + .2f && Flat(me.Position - c.body.position).sqrMagnitude < 25)
                hooks.Notify("상어가 솟구치려 해요! 뗏목 가운데로!");
        }

        void Remove(int i, bool tell = true)
        {
            var c = critters[i];
            // 번호가 있는 상어: 방장은 참가자에게서도 치우게 알리고, 모두 번호 목록에서 지운다(IslandField.Forget).
            if (tell && c.netId != 0) hooks.SharkGone?.Invoke(c.netId);
            c.motion.Dispose();
            c.flash?.Dispose();
            if (c.body)
            {
                // 꽂힌 화살은 몸과 같이 없애지 않고 그 자리에 남긴다(회수할 수 있게).
                for (int k = c.body.childCount - 1; k >= 0; k--)
                {
                    var child = c.body.GetChild(k);
                    if (child != c.model) child.SetParent(parent, true);
                }
                Object.Destroy(c.body.gameObject);
            }
            critters.RemoveAt(i);
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0;
            return v;
        }

        public void Dispose()
        {
            for (int i = critters.Count - 1; i >= 0; i--) Remove(i, false);
        }
    }
}
