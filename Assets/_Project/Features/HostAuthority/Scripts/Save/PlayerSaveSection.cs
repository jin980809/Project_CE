using System;
using System.Collections.Generic;
using Mirror;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.HostAuthority.HostAuthorityMessages;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 저장 칸 "players": 섬에 들어왔던 사람마다 가방·입은 장비·생존 수치.
    ///
    /// - 이름은 계정에서 만든다(<see cref="HostPlayers.SaveKeyOf"/>): 방장은 "owner", 참가자는 "account:번호".
    ///   같은 공유기 방 손님(계정 없음)은 저장하지 않는다.
    /// - 값은 방장이 들고 있는 사본(가방 사본·믿는 생존 수치)에서 읽는다. 방장 자신도 같은 길로 보고하므로 똑같이 읽는다.
    /// - 나간 사람은 나갈 때의 마지막 상태를 기억해 두었다가(<see cref="Keep"/>) 저장한다. 다시 들어오면 되돌려 준다.
    /// - 되살리기(섬을 열 때, 아침으로 되감을 때): 저장본을 기억하고, 지금 섬에 있는 사람에게는 바로 보낸다.
    ///   아직 안 들어온 사람은 들어와서 첫 가방 보고가 오면(<see cref="OnJoined"/>) 보낸다.
    /// - 종류는 이름(Wood 등)으로 저장한다. ResourceType 중간에 새 종류가 끼어도 번호가 밀리지 않게.
    /// </summary>
    public sealed class PlayerSaveSection : ISaveSection
    {
        public static readonly PlayerSaveSection Instance = new PlayerSaveSection();

        public string Id => "players";

        public int Version => 1;

        public int Order => SaveOrder.Players;

        // 저장본에서 읽었거나, 나간 사람의 마지막 상태. 저장 이름 → 상태.
        private static readonly Dictionary<string, SavedPlayer> Kept = new Dictionary<string, SavedPlayer>(StringComparer.Ordinal);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad()
        {
            Kept.Clear();
            SaveRegistry.Register(Instance);
            SavedIslandMaps.Register(FindMap);
        }

        // 섬을 열기 전(대기실)에 저장본에서 한 사람의 지도만 꺼낸다. 되살리기 기억(Kept)은 건드리지 않는다.
        private static SavedIslandMap FindMap(WorldSaveData save, long accountId)
        {
            bool owner = accountId == SavedIslandMaps.Owner;
            string key = owner ? HostPlayers.OwnerKey : HostPlayers.AccountKey(accountId);
            SavedPlayer saved = null;
            if (key != null && save.Sections.TryGetValue(Instance.Id, out var section))
                section?.Data?.ToObject<PlayersSave>()?.Players?.TryGetValue(key, out saved);
            // 저장본이 있으면 주인은 섬에 들어간 적이 있다.
            if (saved == null) return new SavedIslandMap(owner, null);

            byte[] map = null;
            if (!string.IsNullOrEmpty(saved.Map))
            {
                try { map = Convert.FromBase64String(saved.Map); }
                catch (FormatException) { Debug.LogWarning("[PlayerSaveSection] 밝힌 지도가 깨져 있어 건너뜀"); }
            }
            return new SavedIslandMap(true, map);
        }

        /// <summary>새 방을 열면 부른다(방장 서버가 켜질 때). 이전 섬의 사람들을 잊는다.</summary>
        internal static void Forget() => Kept.Clear();

        /// <summary>나간 사람의 마지막 상태를 기억한다(다음 저장에 남고, 다시 들어오면 되돌려 준다).</summary>
        internal static void Keep(HostPlayer player)
        {
            string key = HostPlayers.SaveKeyOf(player.ConnectionId);
            if (key == null || !player.BagKnown) return;
            Kept[key] = FromLive(player);
        }

        /// <summary>섬에 막 들어온 사람의 첫 가방 보고를 받았다. 저장본에 그 사람이 있으면 되돌려 보낸다.</summary>
        internal static void OnJoined(NetworkConnectionToClient conn, HostPlayer player)
        {
            string key = HostPlayers.SaveKeyOf(conn.connectionId);
            if (key == null) return;
            // 나갔다가 곧바로 다시 들어오면 나간 접속의 사본이 아직 남아 있다(1초마다 정리). 그 마지막 상태를 먼저 기억한다.
            foreach (var other in HostPlayers.All)
                if (other != player && !NetworkServer.connections.ContainsKey(other.ConnectionId) && HostPlayers.SaveKeyOf(other.ConnectionId) == key)
                    Keep(other);
            if (Kept.TryGetValue(key, out var saved)) Send(conn, player, saved);
        }

        public JToken Capture()
        {
            var save = new PlayersSave();
            foreach (var pair in Kept) save.Players[pair.Key] = pair.Value;
            // 지금 섬에 있는 사람은 지금 상태로 덮는다.
            foreach (var player in HostPlayers.All)
            {
                string key = HostPlayers.SaveKeyOf(player.ConnectionId);
                if (key == null || !player.BagKnown) continue;
                save.Players[key] = FromLive(player);
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            // 먼저 다 읽는다. 읽다가 실패하면(예외) 지금 기억은 그대로 남는다.
            var players = data?.ToObject<PlayersSave>()?.Players ?? new Dictionary<string, SavedPlayer>();
            Kept.Clear();
            foreach (var pair in players)
                if (!string.IsNullOrEmpty(pair.Key) && pair.Value != null) Kept[pair.Key] = pair.Value;

            // 지금 섬에 있는 사람(아침 되감기, 또는 방장이 이미 보고한 경우)에게는 바로 보낸다.
            if (!NetworkServer.active) return;
            foreach (var player in new List<HostPlayer>(HostPlayers.All))
            {
                string key = HostPlayers.SaveKeyOf(player.ConnectionId);
                if (key == null || !player.BagKnown || !Kept.TryGetValue(key, out var saved)) continue;
                if (NetworkServer.connections.TryGetValue(player.ConnectionId, out var conn)) Send(conn, player, saved);
            }
        }

        // 저장한 뒤 기획 표에서 겹침이 줄었으면(12-22 사다리 5 → 1) 넘치는 만큼 빈 칸으로 나눈다.
        // 그대로 두면 방장 가방 사본이 통째로 거절한다. 빈 칸이 없으면 넘치는 것은 발밑에 떨어뜨린다(12-28 사용자).
        private static void SplitOverStacks(NetworkConnectionToClient conn, HostPlayer player, int[] types, int[] counts)
        {
            const float DropSeconds = 300f;
            for (int i = 0; i < counts.Length; i++)
            {
                if (counts[i] <= 0) continue;
                int stack = player.Bag.StackFor((ResourceType)types[i]);
                int over = counts[i] - stack;
                if (over <= 0) continue;
                counts[i] = stack;
                for (int free = 0; free < counts.Length && over > 0; free++)
                {
                    if (counts[free] > 0) continue;
                    types[free] = types[i];
                    counts[free] = Math.Min(stack, over);
                    over -= counts[free];
                }
                if (over <= 0) continue;
                var at = HostAuthorityServer.PositionOf(conn);
                if (at.HasValue) GroundItem.SpawnStacks((ResourceType)types[i], over, at.Value + Vector3.up, DropSeconds);
                else Debug.LogWarning($"[Save] 겹침이 줄어 {(ResourceType)types[i]} {over}개를 넣을 칸이 없음");
            }
        }

        private static void Send(NetworkConnectionToClient conn, HostPlayer player, SavedPlayer saved)
        {
            int slots = player.Bag.SlotCount;
            var types = new int[slots];
            var counts = new int[slots];
            var durabilities = new int[slots];
            // 나가 있는 동안, 또는 이 가방을 적은 뒤 밤이 지났으면 날고기·날생선은 상해 있다.
            bool overnight = saved.Day.HasValue && saved.Day.Value < WorldClock.Day;
            foreach (var item in saved.Bag ?? new List<SavedItem>())
            {
                if (item == null || item.Slot < 0 || item.Slot >= slots || item.Count <= 0) continue;
                if (!TryParse(item.Type, out var type)) continue;
                types[item.Slot] = (int)(overnight ? Spoilage.After(type) : type);
                counts[item.Slot] = item.Count;
                durabilities[item.Slot] = Math.Max(0, item.Durability ?? 0);
            }
            SplitOverStacks(conn, player, types, counts);

            int[] worn = null;
            if (saved.Worn != null)
            {
                worn = new int[saved.Worn.Count];
                for (int i = 0; i < worn.Length; i++) worn[i] = TryParse(saved.Worn[i], out var type) ? (int)type : -1;
            }

            PlayerVitals? vitals = saved.Vitals?.ToVitals();
            if (vitals.HasValue && !vitals.Value.IsFinite) vitals = null;

            byte[] map = null;
            if (!string.IsNullOrEmpty(saved.Map))
            {
                try { map = Convert.FromBase64String(saved.Map); }
                catch (FormatException) { Debug.LogWarning("[PlayerSaveSection] 밝힌 지도가 깨져 있어 건너뜀"); }
            }

            var wornDurability = worn != null ? saved.WornDurability?.ToArray() : null;
            player.Worn = worn;
            player.WornDurability = wornDurability;
            if (map != null) player.Map = map;
            var recipes = saved.Recipes?.ToArray();
            if (recipes != null) player.Recipes = recipes;
            int seq = player.Restored(types, counts, vitals, Time.unscaledTime, durabilities);
            player.BagDay = WorldClock.Day;
            conn.Send(new Msg.PlayerRestore
            {
                Seq = seq,
                Types = types,
                Counts = counts,
                Durabilities = durabilities,
                Worn = worn,
                WornDurability = wornDurability,
                HasVitals = vitals.HasValue,
                Vitals = vitals ?? default,
                Map = map,
                Recipes = recipes,
            });
            Debug.Log($"[Save] {HostPlayers.SaveKeyOf(conn.connectionId)}에게 섬 저장본의 가방·수치를 보냄 (접속 {conn.connectionId})");
        }

        private static SavedPlayer FromLive(HostPlayer player)
        {
            var saved = new SavedPlayer { Day = player.BagDay > 0 ? player.BagDay : (int?)null };
            for (int i = 0; i < player.Bag.SlotCount; i++)
            {
                if (player.Bag.IsEmpty(i)) continue;
                saved.Bag.Add(new SavedItem
                {
                    Slot = i, Type = player.Bag.TypeAt(i).ToString(), Count = player.Bag.CountAt(i),
                    Durability = player.Bag.DurabilityAt(i) > 0 ? player.Bag.DurabilityAt(i) : (int?)null,
                });
            }
            if (player.Worn != null)
            {
                saved.Worn = new List<string>();
                foreach (int type in player.Worn) saved.Worn.Add(type >= 0 && Enum.IsDefined(typeof(ResourceType), type) ? ((ResourceType)type).ToString() : null);
                if (player.WornDurability != null) saved.WornDurability = new List<int>(player.WornDurability);
            }
            if (player.Vitals.Known) saved.Vitals = SavedVitals.From(player.Vitals.Value);
            if (player.Map != null) saved.Map = Convert.ToBase64String(player.Map);
            if (player.Recipes != null) saved.Recipes = new List<string>(player.Recipes);
            return saved;
        }

        // 이름만 받는다. "3" 같은 숫자 글자나 없어진 이름은 건너뛴다.
        private static bool TryParse(string name, out ResourceType type)
        {
            type = default;
            if (string.IsNullOrEmpty(name) || char.IsDigit(name[0]) || name[0] == '-') return false;
            if (!Enum.TryParse(name, out type) || !Enum.IsDefined(typeof(ResourceType), type))
            {
                Debug.LogWarning($"[PlayerSaveSection] 모르는 아이템 종류라 건너뜀: {name}");
                return false;
            }
            return !ResourceTypeNames.Removed(type);
        }

        /// <summary>파일 모양: {"players":{"owner":{"bag":[{"slot":0,"type":"Wood","count":3}],"worn":[null,...],"vitals":{...}}}}</summary>
        private sealed class PlayersSave
        {
            [JsonProperty("players")]
            public Dictionary<string, SavedPlayer> Players { get; set; } = new Dictionary<string, SavedPlayer>(StringComparer.Ordinal);
        }

        private sealed class SavedPlayer
        {
            [JsonProperty("bag")]
            public List<SavedItem> Bag { get; set; } = new List<SavedItem>();

            /// <summary>가방을 적은 날(며칠째). 12-28 전 저장본에는 없다(그때 것은 상하지 않은 것으로 본다).</summary>
            [JsonProperty("day", NullValueHandling = NullValueHandling.Ignore)]
            public int? Day { get; set; }

            [JsonProperty("worn", NullValueHandling = NullValueHandling.Ignore)]
            public List<string> Worn { get; set; }

            /// <summary>입은 것의 남은 내구도(worn과 같은 순서). 12-14 전 저장본에는 없다(새것).</summary>
            [JsonProperty("wornDurability", NullValueHandling = NullValueHandling.Ignore)]
            public List<int> WornDurability { get; set; }

            [JsonProperty("vitals", NullValueHandling = NullValueHandling.Ignore)]
            public SavedVitals Vitals { get; set; }

            /// <summary>밝힌 지도(Core MapReveal 형식, base64). 12-11 전 저장본에는 없다.</summary>
            [JsonProperty("map", NullValueHandling = NullValueHandling.Ignore)]
            public string Map { get; set; }

            /// <summary>만들어 본 제작법 id. 12-15 전 저장본에는 없다.</summary>
            [JsonProperty("recipes", NullValueHandling = NullValueHandling.Ignore)]
            public List<string> Recipes { get; set; }
        }

        private sealed class SavedItem
        {
            [JsonProperty("slot")]
            public int Slot { get; set; }

            [JsonProperty("type")]
            public string Type { get; set; }

            [JsonProperty("count")]
            public int Count { get; set; }

            /// <summary>남은 내구도. 닳지 않는 것과 12-14 전 저장본에는 없다(null = 새것).</summary>
            [JsonProperty("durability", NullValueHandling = NullValueHandling.Ignore)]
            public int? Durability { get; set; }
        }

        private sealed class SavedVitals
        {
            [JsonProperty("health")] public float Health { get; set; }
            [JsonProperty("stamina")] public float Stamina { get; set; }
            [JsonProperty("hunger")] public float Hunger { get; set; }
            [JsonProperty("thirst")] public float Thirst { get; set; }
            [JsonProperty("temperature")] public float Temperature { get; set; }
            [JsonProperty("bleeding")] public float Bleeding { get; set; }
            [JsonProperty("venom")] public float Venom { get; set; }
            [JsonProperty("foodPoisoning")] public float FoodPoisoning { get; set; }
            [JsonProperty("stiff")] public float Stiff { get; set; }
            // 12-22 전 저장본에는 없다(0 = 안 걸림).
            [JsonProperty("fracture")] public float Fracture { get; set; }
            [JsonProperty("fatigue")] public float Fatigue { get; set; }
            [JsonProperty("awake")] public float Awake { get; set; }

            public static SavedVitals From(PlayerVitals v) => new SavedVitals
            {
                Health = v.Health, Stamina = v.Stamina, Hunger = v.Hunger, Thirst = v.Thirst, Temperature = v.Temperature,
                Bleeding = v.Bleeding, Venom = v.Venom, FoodPoisoning = v.FoodPoisoning, Stiff = v.Stiff,
                Fracture = v.Fracture, Fatigue = v.Fatigue, Awake = v.Awake,
            };

            public PlayerVitals ToVitals() => new PlayerVitals
            {
                Health = Health, Stamina = Stamina, Hunger = Hunger, Thirst = Thirst, Temperature = Temperature,
                Bleeding = Bleeding, Venom = Venom, FoodPoisoning = FoodPoisoning, Stiff = Stiff,
                Fracture = Fracture, Fatigue = Fatigue, Awake = Awake,
            };
        }
    }
}
