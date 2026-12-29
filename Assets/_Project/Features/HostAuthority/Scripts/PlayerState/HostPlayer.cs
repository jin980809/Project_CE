using System;
using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장이 들고 있는 참가자 한 명의 상태. 가방(B4), 입은 장비, 생존 수치(B2, <see cref="Vitals"/>).
    ///
    /// 전환 기간 메모: 줍기·제작·물 뜨기 같은 "가방에 들어오는 일"이 아직 참가자 PC에서 일어난다.
    /// 그래서 당분간은 참가자가 가방이 바뀔 때마다 통째로 보고하고(<see cref="AcceptReport"/>), 방장은 그걸 사본으로 받는다.
    ///
    /// 들어온 것 장부: 방장이 허락해서 준 것(줍기·상자에서 꺼내기 등)을 <see cref="Grant"/>로 적어 두고,
    /// 보고에서 늘어난 만큼을 장부와 맞춰 본다. 장부로 설명이 안 되는 증가 = 방장이 모르는 길로 들어온 것(아직 안 바꾼 기능 또는 조작).
    /// 장부 없이 설명되는 바꾸기: 빈 그릇이 줄고 같은 수만큼 물이 늘면 물 뜨기로 보고, 그릇에 든 물이 줄고 같은 수만큼 빈 그릇이 늘면 마시기로 본다.
    /// 가방에서 음식·물이 빠지면 생존 수치(<see cref="Vitals"/>)가 그만큼 좋아져도 되는 것으로 적는다.
    /// 창·화살·시설 세트가 빠지면 잠시 기억해 두고, 돌아오면(회수·설치 취소) 정상으로 본다(<see cref="ReturnRule"/>).
    /// 지금은 관찰만 한다(받아들이고 기록). 들어오는 길을 다 장부에 올린 뒤 막는다.
    /// </summary>
    public sealed class HostPlayer
    {
        /// <summary>장부에 적은 것이 보고에 나타나기를 기다리는 시간(초). 넘으면 지운다(가방이 차서 못 받은 것 등).</summary>
        public const float CreditSeconds = 15f;

        private struct Credit
        {
            public ResourceType Type;
            public int Amount;
            public float Until;
            // 남은 내구도. 0이면 새것이거나 닳지 않는 것.
            public int Durability;
        }

        private readonly List<Credit> _credits = new List<Credit>();
        // 빠졌다가 돌아올 수 있는 것(ReturnRule). 가방으로 돌아오든 바닥 아이템으로 나오든 한 번만 쓴다.
        private readonly List<Credit> _away = new List<Credit>();
        private readonly Dictionary<ResourceType, int> _before = new Dictionary<ResourceType, int>();
        private readonly Dictionary<ResourceType, int> _after = new Dictionary<ResourceType, int>();

        public HostPlayer(int connectionId, int slotCount, Func<ResourceType, int> stackFor)
        {
            ConnectionId = connectionId;
            Bag = new HostBag(slotCount, stackFor);
        }

        public int ConnectionId { get; }
        public HostBag Bag { get; }

        /// <summary>방장이 믿는 생존 수치(B2).</summary>
        public TrustedVitals Vitals { get; } = new TrustedVitals();

        /// <summary>입은 장비(PlayerEquipment 칸 순서, 빈 칸은 -1). 수치 보고와 같이 온다. 아직 보고가 없으면 null.</summary>
        public int[] Worn { get; set; }

        /// <summary>입은 장비의 남은 내구도(Worn과 같은 순서, 빈 칸은 0). 아직 보고가 없으면 null.</summary>
        public int[] WornDurability { get; set; }

        /// <summary>그 사람이 밝힌 지도(Core MapReveal 형식). 보고가 오면 바뀐다. 아직 없으면 null.</summary>
        public byte[] Map { get; set; }

        /// <summary>그 사람이 만들어 본 제작법 id. 보고가 오면 바뀐다. 아직 없으면 null.</summary>
        public string[] Recipes { get; set; }

        /// <summary>
        /// 방장이 저장본의 가방·수치를 보낸 횟수. 참가자는 적용한 뒤 이 번호를 보고에 실어 보낸다.
        /// 적용하기 전에 보낸 보고(옛 가방)로 사본이 되돌아가지 않게, 이 번호보다 작은 보고는 버린다.
        /// </summary>
        public int RestoreSeq { get; private set; }

        /// <summary>저장본의 가방·수치를 이 사람에게 보냈다. 사본도 그 상태로 맞춘다. 보낼 번호를 돌려준다.</summary>
        public int Restored(int[] types, int[] counts, PlayerVitals? vitals, float now, int[] durabilities = null)
        {
            if (Bag.Load(types, counts, durabilities)) BagKnown = true;
            if (vitals.HasValue) Vitals.Set(vitals.Value, now);
            _credits.Clear();
            _spent.Clear();
            return ++RestoreSeq;
        }

        /// <summary>참가자에게서 가방 보고를 한 번이라도 받았다. 그 전에는 가방 판정을 모두 거절한다.</summary>
        public bool BagKnown { get; private set; }

        /// <summary>가방 사본이 며칠째의 것인지(Core WorldClock.Day). 아침이 지나기 전의 사본이면 되돌려 줄 때 날음식을 상하게 한다. 0이면 모름.</summary>
        public int BagDay { get; set; }

        /// <summary>방장이 마지막으로 답한 요청 번호. 참가자는 결과를 적용한 뒤 이 번호를 보고에 실어 보낸다.</summary>
        public int LastAnswered { get; private set; }

        /// <summary>새 요청 번호를 받았을 때 부른다. 같은 번호를 두 번 처리하지 않게 한다(재전송·조작). 처음 보는 번호면 true.</summary>
        public bool TryBegin(int requestId)
        {
            if (requestId <= LastAnswered) return false;
            LastAnswered = requestId;
            return true;
        }

        /// <summary>방장이 이 사람에게 준 것을 장부에 적는다(줍기 허락, 상자에서 꺼내 줌 등).</summary>
        public void Grant(ResourceType type, int amount, float now) => Grant(type, amount, now, CreditSeconds);

        /// <summary>쓰던 도구를 줄 때(바닥에서 줍기, 상자에서 꺼내기, 벗은 옷). durability 0은 새것.</summary>
        public void GrantUsed(ResourceType type, int amount, float now, int durability)
        {
            if (amount <= 0) return;
            _credits.Add(new Credit { Type = type, Amount = amount, Until = now + CreditSeconds, Durability = durability });
        }

        /// <summary>오래 걸려 들어오는 것(제작 결과 등)은 기다리는 시간을 따로 준다.</summary>
        public void Grant(ResourceType type, int amount, float now, float seconds)
        {
            if (amount <= 0) return;
            _credits.Add(new Credit { Type = type, Amount = amount, Until = now + Math.Max(0f, seconds) });
        }

        // ---- 동물 공격 간격 (B7) ----

        private readonly Dictionary<long, float> _lastHit = new Dictionary<long, float>();

        /// <summary>이 사람이 그 동물을 마지막으로 맞힌 뒤 지난 시간(초). 처음이면 무한대.</summary>
        public float SinceHit(long animalId, float now) =>
            _lastHit.TryGetValue(animalId, out float at) ? now - at : float.PositiveInfinity;

        /// <summary>허락한 공격을 적는다. 오래된 기록은 가끔 지운다(동물 번호는 계속 늘어나므로).</summary>
        public void NoteHit(long animalId, float now)
        {
            if (_lastHit.Count > 64)
            {
                var old = new List<long>();
                foreach (var pair in _lastHit)
                    if (now - pair.Value > 10f) old.Add(pair.Key);
                foreach (long id in old) _lastHit.Remove(id);
            }
            _lastHit[animalId] = now;
        }

        // ---- 낚싯대로 잡은 간격 ----

        private float _lastRodCatch = float.NegativeInfinity;

        /// <summary>낚싯대로 마지막으로 잡은 뒤 지난 시간(초). 처음이면 무한대.</summary>
        public float SinceRodCatch(float now) => now - _lastRodCatch;

        public void NoteRodCatch(float now) => _lastRodCatch = now;

        // ---- 바닥에 생기는 것 (C1 채집) ----
        // 참가자 PC가 바닥 아이템을 만들면(채집물이 튀어나옴, 가방이 차서 발밑에 떨굼 등) 방장에게 알려 온다.
        // 방장이 허락한 채집은 "생겨도 됨"으로, 거절한 채집은 "생기면 안 됨"으로 적어 두고 맞춰 본다.

        public enum SpawnVerdict
        {
            /// <summary>방장이 허락한 채집에서 나온 것.</summary>
            Explained,
            /// <summary>방장이 거절한 채집에서 나온 것. 만들지 않는다.</summary>
            Blocked,
            /// <summary>모르는 길(가방이 차서 떨굼, 제작 취소 등 아직 장부에 없는 길, 또는 조작). 지금은 기록만.</summary>
            Unknown,
        }

        private readonly List<Credit> _spawnAllowed = new List<Credit>();
        private readonly List<Credit> _spawnBlocked = new List<Credit>();

        /// <summary>바닥에 생길 것을 장부에 적는다. allowed=false면 생기면 안 되는 것.</summary>
        public void ExpectSpawn(ResourceType type, int amount, float now, bool allowed)
        {
            if (amount <= 0) return;
            (allowed ? _spawnAllowed : _spawnBlocked).Add(new Credit { Type = type, Amount = amount, Until = now + SpawnSeconds });
        }

        /// <summary>참가자가 바닥에 만든 것을 장부와 맞춘다. 막는 장부를 먼저 본다.</summary>
        public SpawnVerdict CheckSpawn(ResourceType type, int amount, float now)
        {
            if (Use(_spawnBlocked, type, amount, now)) return SpawnVerdict.Blocked;
            // 설치를 그만뒀는데 가방이 차서 시설 세트가 발밑에 떨어진 것도 정상.
            return Use(_spawnAllowed, type, amount, now) || Use(_away, type, amount, now) ? SpawnVerdict.Explained : SpawnVerdict.Unknown;
        }

        /// <summary>채집하고 재료가 바닥에 튀어나오기까지 기다리는 시간(초). 같은 프레임에 오지만 접속이 느릴 때를 둔다.</summary>
        public const float SpawnSeconds = 5f;

        // type을 amount만큼 덮는 장부가 있으면 그만큼 지우고 true. (채집은 1개씩 여러 번 생긴다)
        private static bool Use(List<Credit> list, ResourceType type, int amount, float now)
        {
            list.RemoveAll(c => c.Until < now || c.Amount <= 0);
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Type != type || list[i].Amount < amount) continue;
                var credit = list[i];
                credit.Amount -= amount;
                list[i] = credit;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 참가자의 가방 보고를 받는다. 방장이 답한 결과를 아직 적용하지 않은 보고(appliedRequest &lt; LastAnswered)는 버린다.
        /// 예: 철 3개 버리기를 허락해 사본에서 뺐는데, 참가자가 빼기 전에 보낸 보고로 다시 3개가 생기면 또 버릴 수 있다(복사).
        /// 받아들였으면 true. 장부로 설명이 안 되는 증가는 unexplained에 (종류, 개수)로 담는다(첫 보고는 기준이라 보지 않음).
        /// </summary>
        /// <param name="durabilities">칸마다 남은 내구도(0: 새것이거나 닳지 않음).</param>
        /// <param name="repaired">남은 내구도가 이유 없이 늘어난 도구를 (종류, 있을 수 있던 값, 보고한 값)으로 담는다. 수리가 없으므로 정상 플레이에서는 비어 있다.</param>
        public bool AcceptReport(int appliedRequest, int[] types, int[] counts, float now = 0f, List<(ResourceType Type, int Amount)> unexplained = null,
            int[] durabilities = null, List<(ResourceType Type, int Was, int Now)> repaired = null)
        {
            if (appliedRequest < LastAnswered) return false;
            bool first = !BagKnown;
            Totals(_before);
            CollectUsed(_usedBefore);
            if (!Bag.Load(types, counts, durabilities)) return false;
            BagKnown = true;
            if (first) return true;
            // 장부를 쓰고 지우기 전에 내구도를 먼저 맞춰 본다.
            if (repaired != null) FindRepaired(now, repaired);
            Explain(now, unexplained);
            return true;
        }

        // ---- 내구도 (12-14) ----
        // 도구는 닳기만 한다. 보고한 도구를 많이 남은 순서로 세워, 방금까지 있던 것과 장부에 적힌 것 중 그만큼 남은 것이 있는지 본다.

        private readonly Dictionary<ResourceType, List<int>> _usedBefore = new Dictionary<ResourceType, List<int>>();
        private readonly Dictionary<ResourceType, List<int>> _usedAfter = new Dictionary<ResourceType, List<int>>();

        // 0(새것)은 가장 많이 남은 것으로 친다.
        private static int Rank(int durability) => durability <= 0 ? int.MaxValue : durability;

        private void CollectUsed(Dictionary<ResourceType, List<int>> into)
        {
            into.Clear();
            for (int i = 0; i < Bag.SlotCount; i++)
            {
                if (Bag.IsEmpty(i) || Bag.DurabilityAt(i) <= 0) continue;
                if (!into.TryGetValue(Bag.TypeAt(i), out var list)) into[Bag.TypeAt(i)] = list = new List<int>();
                list.Add(Bag.DurabilityAt(i));
            }
        }

        private void FindRepaired(float now, List<(ResourceType Type, int Was, int Now)> repaired)
        {
            CollectUsed(_usedAfter);
            foreach (var pair in _usedAfter)
            {
                var pool = new List<int>();
                if (_usedBefore.TryGetValue(pair.Key, out var before)) pool.AddRange(before);
                AddCredits(pool, _credits, pair.Key, now);
                AddCredits(pool, _away, pair.Key, now);
                pool.Sort((a, b) => Rank(b).CompareTo(Rank(a)));
                pair.Value.Sort((a, b) => b.CompareTo(a));
                // 개수가 늘어난 것은 Explain이 따로 본다.
                for (int i = 0; i < pair.Value.Count && i < pool.Count; i++)
                    if (pair.Value[i] > Rank(pool[i])) repaired.Add((pair.Key, pool[i], pair.Value[i]));
            }
        }

        private static void AddCredits(List<int> pool, List<Credit> credits, ResourceType type, float now)
        {
            foreach (var credit in credits)
                if (credit.Type == type && credit.Until >= now)
                    for (int i = 0; i < credit.Amount; i++) pool.Add(credit.Durability);
        }

        /// <summary>가방에 있거나 방금(SpentSeconds 안) 빠졌는지. 마지막 화살을 쏘며 부서진 활처럼, 맞힌 소식이 올 때는 이미 없는 무기를 위해 둔다.</summary>
        public bool HasOrJustHad(ResourceType type, float now)
        {
            if (Bag.Count(type) > 0) return true;
            foreach (var spent in _spent)
                if (spent.Type == type && spent.Amount > 0 && spent.Until >= now) return true;
            return false;
        }

        // ---- 방금 가방에서 빠진 것 (모닥불에 올리기 등) ----
        // 참가자 PC가 재료를 먼저 빼고 부탁하는 기능은, 부탁 바로 전에 가방을 보고한다(같은 순서로 도착).
        // 방장은 보고에서 줄어든 만큼을 잠시 적어 두고, 부탁이 오면 그만큼 빠졌는지 본다(없는 재료로 부탁하는 조작 대비).

        private readonly List<Credit> _spent = new List<Credit>();

        /// <summary>줄어든 것을 적어 두는 시간(초).</summary>
        public const float SpentSeconds = 5f;

        /// <summary>최근 보고에서 type이 amount만큼 줄었으면 그 기록을 쓰고 true.</summary>
        public bool UseSpent(ResourceType type, int amount, float now) => Use(_spent, type, amount, now);

        // 늘어난 종류마다 장부에서 지운다. 장부보다 많이 늘었으면 그 차이가 설명 안 되는 증가.
        private void Explain(float now, List<(ResourceType Type, int Amount)> unexplained)
        {
            _credits.RemoveAll(c => c.Until < now);
            _away.RemoveAll(c => c.Until < now || c.Amount <= 0);
            Totals(_after);
            foreach (var pair in _before)
            {
                _after.TryGetValue(pair.Key, out int left);
                if (left < pair.Value) _spent.Add(new Credit { Type = pair.Key, Amount = pair.Value - left, Until = now + SpentSeconds });
                // 빠진 창은 많이 남은 것으로 적는다(어느 창이 빠졌는지까지는 따지지 않음).
                if (left < pair.Value && ReturnRule.Returns(pair.Key))
                    _away.Add(new Credit { Type = pair.Key, Amount = pair.Value - left, Until = now + ReturnRule.Seconds, Durability = MostLeft(pair.Key) });
            }
            int bowlsSpent = Lost(ResourceType.Bowl), shellsSpent = Lost(ResourceType.CoconutShell);
            // 코코넛 껍데기에 든 물도 그릇처럼 마시면 껍데기로 바뀐다(12-21).
            int shellDrunk = Lost(ResourceType.ShellSeaWater) + Lost(ResourceType.ShellPondWater) + Lost(ResourceType.ShellBoiledWater)
                + Lost(ResourceType.ShellPureWater) + Lost(ResourceType.ShellMedicalSaline);
            // 마시기·상처 씻기: 그릇에 든 물 1잔이 같은 보고 안에서 빈 그릇 1개로 바뀐다.
            int drunk = Lost(ResourceType.SeaWater) + Lost(ResourceType.PondWater) + Lost(ResourceType.BoiledWater) + Lost(ResourceType.PureWater)
                + Lost(ResourceType.MedicalSaline);
            // 아침: 날고기·날생선이 같은 보고 안에서 같은 개수의 상한 음식으로 바뀐다(Core Spoilage). 먹은 것으로 치지 않는다.
            _before.TryGetValue(ResourceType.SpoiledFood, out int spoiledWas);
            _after.TryGetValue(ResourceType.SpoiledFood, out int spoiledNow);
            int spoiled = Math.Min(Math.Max(0, spoiledNow - spoiledWas), Lost(ResourceType.Meat) + Lost(ResourceType.SmallMeat) + Lost(ResourceType.Fish));
            int notEaten = spoiled;
            foreach (var pair in _before)
            {
                _after.TryGetValue(pair.Key, out int left);
                int lost = pair.Value - left;
                if (lost <= 0) continue;
                if (pair.Key == ResourceType.Meat || pair.Key == ResourceType.SmallMeat || pair.Key == ResourceType.Fish)
                {
                    int use = Math.Min(lost, notEaten);
                    lost -= use;
                    notEaten -= use;
                    if (lost <= 0) continue;
                }
                float hunger = HostPlayers.HungerOf?.Invoke(pair.Key) ?? 0f;
                float thirst = HostPlayers.ThirstOf?.Invoke(pair.Key) ?? 0f;
                if (hunger > 0 || thirst > 0) Vitals.AddFood(hunger * lost, thirst * lost, now);
                if (pair.Key == ResourceType.Bandage || WaterVessels.Water(pair.Key) == ResourceType.MedicalSaline) Vitals.AddCure(now);
                if (pair.Key == ResourceType.Splint) Vitals.AddSplint(now);
            }
            foreach (var pair in _after)
            {
                _before.TryGetValue(pair.Key, out int was);
                int gained = pair.Value - was;
                if (gained <= 0) continue;
                if (pair.Key == ResourceType.SpoiledFood) gained -= spoiled;
                // 물 뜨기: 빈 그릇 1개가 같은 보고 안에서 물 1잔으로 바뀐다(참가자 PC에서 한 프레임에 일어남).
                if (pair.Key == ResourceType.SeaWater || pair.Key == ResourceType.PondWater)
                {
                    int use = Math.Min(gained, bowlsSpent);
                    gained -= use;
                    bowlsSpent -= use;
                }
                if (pair.Key == ResourceType.ShellSeaWater || pair.Key == ResourceType.ShellPondWater)
                {
                    int use = Math.Min(gained, shellsSpent);
                    gained -= use;
                    shellsSpent -= use;
                }
                if (pair.Key == ResourceType.CoconutShell)
                {
                    int use = Math.Min(gained, shellDrunk);
                    gained -= use;
                    shellDrunk -= use;
                }
                if (pair.Key == ResourceType.Bowl)
                {
                    int use = Math.Min(gained, drunk);
                    gained -= use;
                    drunk -= use;
                }
                for (int i = 0; i < _credits.Count && gained > 0; i++)
                {
                    if (_credits[i].Type != pair.Key) continue;
                    var credit = _credits[i];
                    int use = Math.Min(gained, credit.Amount);
                    credit.Amount -= use;
                    gained -= use;
                    _credits[i] = credit;
                }
                for (int i = 0; i < _away.Count && gained > 0; i++)
                {
                    if (_away[i].Type != pair.Key) continue;
                    var away = _away[i];
                    int use = Math.Min(gained, away.Amount);
                    away.Amount -= use;
                    gained -= use;
                    _away[i] = away;
                }
                if (gained > 0) unexplained?.Add((pair.Key, gained));
            }
            _credits.RemoveAll(c => c.Amount <= 0);
        }

        // 이번 보고 전에 가졌던 것 중 가장 많이 남은 내구도. 닳지 않는 것이면 0.
        private int MostLeft(ResourceType type)
        {
            int most = 0;
            if (_usedBefore.TryGetValue(type, out var list))
                foreach (int durability in list) most = Math.Max(most, durability);
            return most;
        }

        // 이번 보고에서 줄어든 개수.
        private int Lost(ResourceType type)
        {
            _before.TryGetValue(type, out int was);
            _after.TryGetValue(type, out int now);
            return Math.Max(0, was - now);
        }

        private void Totals(Dictionary<ResourceType, int> into)
        {
            into.Clear();
            for (int i = 0; i < Bag.SlotCount; i++)
            {
                if (Bag.IsEmpty(i)) continue;
                var type = Bag.TypeAt(i);
                into.TryGetValue(type, out int n);
                into[type] = n + Bag.CountAt(i);
            }
        }
    }
}
