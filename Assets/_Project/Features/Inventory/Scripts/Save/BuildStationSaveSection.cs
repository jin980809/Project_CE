using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "build.stations": 증류기(자리 + 안의 것)와 모닥불에 올려 둔 음식·냄비. 칸마다 돌아간 시간도 담아 이어서 익는다.
    /// 모닥불 자체(자리·연료)는 "build.fires"가 먼저 되살린다(Id 순서). 여기서는 같은 자리의 모닥불을 찾아 음식만 올린다.
    /// 물건 종류는 이름("SeaWater")으로 적는다(<see cref="GroundItemSaveSection"/>과 같은 까닭).
    /// 멀티: 증류기는 LocalStationSync가 새로 생긴 것을 찾아 알리고, 아침으로 되돌린 뒤의 칸 내용은 MorningRollback이 보낸다.
    /// </summary>
    public sealed class BuildStationSaveSection : ISaveSection
    {
        public static readonly BuildStationSaveSection Instance = new BuildStationSaveSection();

        // 같은 모닥불로 보는 거리(m).
        private const float SameSpot = 1f;

        public string Id => "build.stations";

        // 2: 모닥불 냄비(pot) 추가. 1로 저장한 섬은 냄비 없이 되살린다.
        public int Version => 2;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new StationsSave();
            foreach (var distiller in Distiller.All)
                if (distiller != null && distiller.Station != null)
                    save.Distillers.Add(new DistillerEntry
                    {
                        Uid = BuildIds.Of(distiller), P = SaveVectors.Write(distiller.transform.position),
                        R = SaveVectors.Write(distiller.transform.rotation), Slots = ReadSlots(distiller.Station),
                    });

            foreach (var station in ProcessStation.All)
            {
                if (station == null || station.Kind != ProcessStation.NetKind.Campfire) continue;
                var slots = ReadSlots(station);
                var pot = ReadPot(station.Pot);
                if (slots.Count > 0 || pot != null) save.Fires.Add(new StationEntry { P = SaveVectors.Write(station.Position), Slots = slots, Pot = pot });
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var save = data?.ToObject<StationsSave>() ?? new StationsSave();

            // 저장본(없으면 빈 섬)으로 바꾼다. 안의 것은 돌려주지도 쏟지도 않는다(아침 되감기).
            foreach (var distiller in new List<Distiller>(Distiller.All))
                if (distiller != null) distiller.RemoveSilently();

            foreach (var entry in save.Distillers)
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 position) || !SaveVectors.TryRead(entry.R, out Quaternion rotation))
                {
                    Debug.LogWarning($"[Save] build.stations: 증류기 #{entry.Uid} 줄이 망가져 놓지 않았습니다.");
                    continue;
                }
                var distiller = Distiller.Build(position, rotation);
                BuildIds.Set(distiller, entry.Uid);
                WriteSlots(distiller.Station, entry.Slots);
            }

            var filled = new HashSet<ProcessStation>();
            foreach (var entry in save.Fires)
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 at)) continue;
                var station = NearestFire(at, filled);
                if (station == null)
                {
                    Debug.LogWarning($"[Save] build.stations: {at}에서 모닥불을 찾지 못해 올려 둔 음식을 되살리지 못했습니다.");
                    continue;
                }
                filled.Add(station);
                WriteSlots(station, entry.Slots);
                WritePot(station.Pot, entry.Pot);
            }

            // 저장본에서 비어 있던 모닥불은 지금 올라간 음식을 치운다. 남겨 두면 되돌아온 가방과 겹쳐 음식이 두 배가 된다.
            foreach (var station in ProcessStation.All)
                if (station != null && station.Kind == ProcessStation.NetKind.Campfire && !filled.Contains(station))
                {
                    WriteSlots(station, null);
                    WritePot(station.Pot, null);
                }
        }

        // 달지 않은 냄비는 저장하지 않는다(null).
        private static PotEntry ReadPot(CookingPot pot)
        {
            if (pot == null || pot.Now == CookingPot.Phase.None) return null;
            var state = pot.Read();
            var entry = new PotEntry { Side = state.Installed ? (int?)null : state.Side, Elapsed = state.Elapsed, Left = state.Left, Kind = state.Kind == ResourceType.StonePot ? null : state.Kind.ToString() };
            foreach (int item in state.Items) entry.Items.Add(item >= 0 ? ((ResourceType)item).ToString() : null);
            return entry;
        }

        // 올린 것의 종류. 프라이팬이 생기기 전 저장본은 양철 냄비인지(tin)만 적었다.
        private static ResourceType PotKind(PotEntry entry)
        {
            if (entry == null) return ResourceType.StonePot;
            if (!string.IsNullOrEmpty(entry.Kind) && Enum.TryParse(entry.Kind, out ResourceType kind)) return kind;
            return entry.Tin ? ResourceType.TinPot : ResourceType.StonePot;
        }

        private static void WritePot(CookingPot pot, PotEntry entry)
        {
            if (pot == null) return;
            var items = new int[CookingPot.SlotCount];
            for (int i = 0; i < items.Length; i++)
            {
                items[i] = -1;
                string name = entry?.Items != null && i < entry.Items.Count ? entry.Items[i] : null;
                if (string.IsNullOrEmpty(name)) continue;
                if (Enum.TryParse(name, out ResourceType type)) items[i] = (int)type;
                else Debug.LogWarning($"[Save] build.stations: 냄비의 {i}칸({name})을 읽지 못해 비웁니다.");
            }
            pot.Apply(new CookingPot.State
            {
                Installed = entry != null && !entry.Side.HasValue, Side = entry?.Side ?? -1, Items = items, Elapsed = entry?.Elapsed ?? 0f, Left = entry?.Left ?? 0, Kind = PotKind(entry),
            });
        }

        private static List<SlotEntry> ReadSlots(ProcessStation station)
        {
            var slots = new List<SlotEntry>();
            for (int i = 0; i < station.SlotCount; i++)
            {
                var slot = station.GetSlot(i);
                if (!slot.Empty) slots.Add(new SlotEntry { Slot = i, Type = slot.Type.ToString(), Count = slot.Count, Elapsed = slot.Elapsed });
            }
            return slots;
        }

        private static void WriteSlots(ProcessStation station, List<SlotEntry> slots)
        {
            for (int i = 0; i < station.SlotCount; i++) station.SetSlot(i, default, 0, 0f, slots == null && i == station.SlotCount - 1);
            if (slots == null) return;
            foreach (var entry in slots)
            {
                if (entry.Slot < 0 || entry.Slot >= station.SlotCount || entry.Count <= 0
                    || !Enum.TryParse(entry.Type, out ResourceType type) || !station.CanTake(type))
                {
                    Debug.LogWarning($"[Save] build.stations: {station.Title}의 {entry.Slot}칸({entry.Type} {entry.Count})을 읽지 못해 비웁니다.");
                    continue;
                }
                station.SetSlot(entry.Slot, type, entry.Count, SaveVectors.Finite(entry.Elapsed) ? entry.Elapsed : 0f);
            }
        }

        private static ProcessStation NearestFire(Vector3 at, HashSet<ProcessStation> taken)
        {
            ProcessStation best = null;
            float bestGap = SameSpot;
            foreach (var station in ProcessStation.All)
            {
                if (station == null || station.Kind != ProcessStation.NetKind.Campfire || taken.Contains(station)) continue;
                var gap = station.Position - at;
                gap.y = 0f;
                if (gap.magnitude > bestGap) continue;
                bestGap = gap.magnitude;
                best = station;
            }
            return best;
        }

        /// <summary>파일 모양: {"distillers":[{"uid":8,"p":[..],"r":[..],"slots":[{"slot":0,"type":"SeaWater","count":1,"elapsed":12.5}]}], "fires":[{"p":[..],"slots":[..],"pot":{"items":["PondWater","Meat",null,null,null],"elapsed":20,"left":2}}]}</summary>
        private sealed class StationsSave
        {
            [JsonProperty("distillers")]
            public List<DistillerEntry> Distillers { get; set; } = new List<DistillerEntry>();

            /// <summary>음식이 올라갔거나 냄비를 단 모닥불만.</summary>
            [JsonProperty("fires")]
            public List<StationEntry> Fires { get; set; } = new List<StationEntry>();
        }

        private class StationEntry
        {
            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("slots")]
            public List<SlotEntry> Slots { get; set; } = new List<SlotEntry>();

            /// <summary>모닥불에 단 냄비. 안 달았으면 없음.</summary>
            [JsonProperty("pot", NullValueHandling = NullValueHandling.Ignore)]
            public PotEntry Pot { get; set; }
        }

        private sealed class PotEntry
        {
            /// <summary>칸 순서(물, 재료 셋, 소금)대로 물건 이름. 빈 칸은 null.</summary>
            [JsonProperty("items")]
            public List<string> Items { get; set; } = new List<string>();

            [JsonProperty("elapsed")]
            public float Elapsed { get; set; }

            /// <summary>불 옆에 내려놓은 쪽(<see cref="CookingPot.Side"/>). 불 위에 걸려 있으면 없음.</summary>
            [JsonProperty("side", NullValueHandling = NullValueHandling.Ignore)]
            public int? Side { get; set; }

            /// <summary>냄비 종류의 이름. 돌 냄비면 적지 않는다.</summary>
            [JsonProperty("kind", NullValueHandling = NullValueHandling.Ignore)]
            public string Kind { get; set; }

            /// <summary>옛 저장본의 양철 냄비 표시. 읽기만 한다.</summary>
            [JsonProperty("tin", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Tin { get; set; }

            /// <summary>남은 그릇 수.</summary>
            [JsonProperty("left")]
            public int Left { get; set; }
        }

        private sealed class DistillerEntry : StationEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }
        }

        private sealed class SlotEntry
        {
            [JsonProperty("slot")]
            public int Slot { get; set; }

            [JsonProperty("type")]
            public string Type { get; set; }

            [JsonProperty("count")]
            public int Count { get; set; }

            /// <summary>칸이 돌아간 시간(초). 다 된 뒤에 탄 정도도 이 값으로 정해진다.</summary>
            [JsonProperty("elapsed")]
            public float Elapsed { get; set; }
        }
    }
}
