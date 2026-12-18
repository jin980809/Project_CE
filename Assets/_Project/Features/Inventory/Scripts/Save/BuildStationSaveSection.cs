using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "build.stations": 증류기(자리 + 안의 것)와 모닥불에 올려 둔 음식. 칸마다 돌아간 시간도 담아 이어서 익는다.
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

        public int Version => 1;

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
                if (slots.Count > 0) save.Fires.Add(new StationEntry { P = SaveVectors.Write(station.Position), Slots = slots });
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
            }

            // 저장본에서 비어 있던 모닥불은 지금 올라간 음식을 치운다. 남겨 두면 되돌아온 가방과 겹쳐 음식이 두 배가 된다.
            foreach (var station in ProcessStation.All)
                if (station != null && station.Kind == ProcessStation.NetKind.Campfire && !filled.Contains(station)) WriteSlots(station, null);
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

        /// <summary>파일 모양: {"distillers":[{"uid":8,"p":[..],"r":[..],"slots":[{"slot":0,"type":"SeaWater","count":1,"elapsed":12.5}]}], "fires":[{"p":[..],"slots":[..]}]}</summary>
        private sealed class StationsSave
        {
            [JsonProperty("distillers")]
            public List<DistillerEntry> Distillers { get; set; } = new List<DistillerEntry>();

            /// <summary>음식이 올라간 모닥불만.</summary>
            [JsonProperty("fires")]
            public List<StationEntry> Fires { get; set; } = new List<StationEntry>();
        }

        private class StationEntry
        {
            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("slots")]
            public List<SlotEntry> Slots { get; set; } = new List<SlotEntry>();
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
