using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "build.stations": 정제기(자리 + 안의 것)와 모닥불에 올려 둔 음식, 불 옆에 놓인 요리. 칸마다 돌아간 시간도 담아 이어서 익는다.
    /// 모닥불 자체(자리·연료)는 "build.fires"가 먼저 되살린다(Id 순서). 여기서는 같은 자리의 모닥불을 찾아 음식만 올린다.
    /// 물건 종류는 이름("SeaWater")으로 적는다(<see cref="GroundItemSaveSection"/>과 같은 까닭).
    /// 멀티: 정제기는 LocalStationSync가 새로 생긴 것을 찾아 알리고, 아침으로 되돌린 뒤의 칸 내용은 MorningRollback이 보낸다.
    /// </summary>
    public sealed class BuildStationSaveSection : ISaveSection
    {
        public static readonly BuildStationSaveSection Instance = new BuildStationSaveSection();

        // 같은 모닥불로 보는 거리(m).
        private const float SameSpot = 1f;

        public string Id => "build.stations";

        // 2: 모닥불에 건 냄비(pot), 3: 냄비 대신 불 옆에 놓인 요리들(meals). 2의 냄비는 바닥에 돌려주고, 다 된 요리는 불 옆에 놓는다(RestoreOldPot).
        // 4: 정제기 칸이 셋(물·빈 그릇·소금)으로 늘었다. 그 전 저장본은 UpgradeStill로 옮긴다.
        // 5: 정제기에 물을 그릇째 넣지 않고 붓는다. 그 전 저장본에 들어 있던 그릇은 바닥에 돌려준다(PourOut).
        public int Version => 5;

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
                var meals = ReadMeals(station.Meals);
                if (slots.Count > 0 || meals != null) save.Fires.Add(new StationEntry { P = SaveVectors.Write(station.Position), Slots = slots, Meals = meals });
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
                    Debug.LogWarning($"[Save] build.stations: 정제기 #{entry.Uid} 줄이 망가져 놓지 않았습니다.");
                    continue;
                }
                var distiller = Distiller.Build(position, rotation);
                BuildIds.Set(distiller, entry.Uid);
                var slots = version < 4 ? UpgradeStill(entry.Slots) : entry.Slots;
                WriteSlots(distiller.Station, version < 5 ? PourOut(distiller.Station, slots) : slots);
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
                WriteMeals(station.Meals, entry.Meals);
                if (entry.Pot != null) RestoreOldPot(station, entry.Pot);
            }

            // 저장본에서 비어 있던 모닥불은 지금 올라간 음식을 치운다. 남겨 두면 되돌아온 가방과 겹쳐 음식이 두 배가 된다.
            foreach (var station in ProcessStation.All)
                if (station != null && station.Kind == ProcessStation.NetKind.Campfire && !filled.Contains(station))
                {
                    WriteSlots(station, null);
                    WriteMeals(station.Meals, null);
                }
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
                    || !Enum.TryParse(entry.Type, out ResourceType type) || !station.Fits(entry.Slot, type))
                {
                    Debug.LogWarning($"[Save] build.stations: {station.Title}의 {entry.Slot}칸({entry.Type} {entry.Count})을 읽지 못해 비웁니다.");
                    continue;
                }
                station.SetSlot(entry.Slot, type, entry.Count, SaveVectors.Finite(entry.Elapsed) ? entry.Elapsed : 0f);
            }
        }

        // 예전 정제기는 물 하나만 넣었고 정제수가 그 그릇에 담겨 나왔다. 다 된 것은 정제수·소금 칸으로, 아직인 것은 위 칸 물로 옮긴다.
        private static List<SlotEntry> UpgradeStill(List<SlotEntry> old)
        {
            var slots = new List<SlotEntry>();
            if (old == null) return slots;
            foreach (var entry in old)
            {
                if (entry.Count <= 0 || !Enum.TryParse(entry.Type, out ResourceType type)) continue;
                if (entry.Elapsed < Distiller.DistillSeconds)
                {
                    slots.Add(new SlotEntry { Slot = ProcessStation.StillWater, Type = entry.Type, Count = 1 });
                    continue;
                }
                slots.Add(new SlotEntry { Slot = ProcessStation.StillPure, Type = WaterVessels.Fill(WaterVessels.Empty(type), ResourceType.PureWater).ToString(), Count = 1 });
                if (WaterVessels.Water(type) == ResourceType.SeaWater)
                    slots.Add(new SlotEntry { Slot = ProcessStation.StillSalt, Type = ResourceType.Salt.ToString(), Count = 1 });
            }
            return slots;
        }

        // 그릇째 들어 있던 물(v4)을 부은 것으로 바꾸고, 그릇은 바닥에 돌려준다.
        private static List<SlotEntry> PourOut(ProcessStation station, List<SlotEntry> old)
        {
            var slots = new List<SlotEntry>();
            var vessels = new List<ResourceType>();
            if (old == null) return slots;
            foreach (var entry in old)
            {
                if (entry.Count <= 0 || !Enum.TryParse(entry.Type, out ResourceType type)) continue;
                if (entry.Slot == ProcessStation.StillSalt)
                {
                    slots.Add(entry);
                    continue;
                }
                vessels.Add(WaterVessels.IsEmptyVessel(type) ? type : WaterVessels.Empty(type));
                if (WaterVessels.IsEmptyVessel(type)) continue;
                slots.Add(new SlotEntry { Slot = entry.Slot, Type = WaterVessels.Water(type).ToString(), Count = 1, Elapsed = entry.Elapsed });
            }
            if (vessels.Count > 0) station.StartCoroutine(DropLater(station.Position, vessels));
            return slots;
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

        // 놓인 요리가 없으면 저장하지 않는다(null).
        private static List<MealEntry> ReadMeals(MealSpots meals)
        {
            if (meals == null || !meals.Any) return null;
            var entries = new List<MealEntry>();
            for (int side = 0; side < MealSpots.Sides; side++)
            {
                var meal = meals.At(side);
                if (meal == null) continue;
                var entry = new MealEntry { Side = side, Pan = meal.Tool == SignatureDishes.Tool.Pan, Stars = meal.Stars, Left = meal.Left };
                for (int i = 0; i < Meal.SlotCount; i++) entry.Items.Add(meal.Item(i)?.ToString());
                entries.Add(entry);
            }
            return entries;
        }

        private static void WriteMeals(MealSpots meals, List<MealEntry> entries)
        {
            if (meals == null) return;
            meals.Clear();
            if (entries == null) return;
            foreach (var entry in entries)
            {
                var meal = Meal.Make(ReadItems(entry.Items), entry.Pan ? SignatureDishes.Tool.Pan : SignatureDishes.Tool.Pot, entry.Stars)?.WithLeft(entry.Left);
                if (!meals.Place(entry.Side, meal)) Debug.LogWarning($"[Save] build.stations: {entry.Side}번 자리의 요리를 읽지 못해 비웁니다.");
            }
        }

        private static ResourceType?[] ReadItems(List<string> names)
        {
            var items = new ResourceType?[Meal.SlotCount];
            for (int i = 0; names != null && i < items.Length && i < names.Count; i++)
                if (!string.IsNullOrEmpty(names[i]) && Enum.TryParse(names[i], out ResourceType type)) items[i] = type;
            return items;
        }

        // 냄비를 불에 걸던 때(v2)의 저장본. 다 된 요리는 불 옆에 놓고, 냄비와 아직 덜 익은 재료는 바닥에 돌려준다.
        private static void RestoreOldPot(ProcessStation station, PotEntry entry)
        {
            const float oldPotSeconds = 60f, oldPanSeconds = 40f;
            var kind = !string.IsNullOrEmpty(entry.Kind) && Enum.TryParse(entry.Kind, out ResourceType named) ? named : entry.Tin ? ResourceType.TinPot : ResourceType.StonePot;
            bool pan = kind == ResourceType.FryingPan;
            var items = ReadItems(entry.Items);
            var back = new List<ResourceType> { kind };
            var meal = entry.Elapsed >= (pan ? oldPanSeconds : oldPotSeconds) - .1f && entry.Left > 0
                ? Meal.Make(items, pan ? SignatureDishes.Tool.Pan : SignatureDishes.Tool.Pot, 1)?.WithLeft(entry.Left) : null;
            if (meal == null || !station.Meals.Place(entry.Side ?? 0, meal))
                foreach (var item in items)
                    if (item.HasValue) back.Add(item.Value);
            station.StartCoroutine(DropLater(station.Position, back));
        }

        // 바닥 아이템 저장 칸(World)이 이 뒤에 바닥을 새로 채우므로, 되살리기가 다 끝난 다음 프레임에 떨어뜨린다.
        private static IEnumerator DropLater(Vector3 at, List<ResourceType> items)
        {
            yield return null;
            for (int i = 0; i < items.Count; i++)
            {
                var way = Quaternion.Euler(0f, i * 70f, 0f) * Vector3.forward;
                GroundItem.Spawn(items[i], 1, at + way * .7f + Vector3.up * .5f, way + Vector3.up);
            }
        }

        /// <summary>파일 모양: {"distillers":[{"uid":8,"p":[..],"r":[..],"slots":[{"slot":0,"type":"SeaWater","count":1,"elapsed":12.5}]}], "fires":[{"p":[..],"slots":[..],"meals":[{"side":2,"stars":3,"left":2,"items":["PondWater","RabbitMeat","Berry",null,"Salt"]}]}]}</summary>
        private sealed class StationsSave
        {
            [JsonProperty("distillers")]
            public List<DistillerEntry> Distillers { get; set; } = new List<DistillerEntry>();

            /// <summary>음식이 올라갔거나 옆에 요리가 놓인 모닥불만.</summary>
            [JsonProperty("fires")]
            public List<StationEntry> Fires { get; set; } = new List<StationEntry>();
        }

        private class StationEntry
        {
            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("slots")]
            public List<SlotEntry> Slots { get; set; } = new List<SlotEntry>();

            /// <summary>불 옆에 놓인 요리. 없으면 적지 않는다.</summary>
            [JsonProperty("meals", NullValueHandling = NullValueHandling.Ignore)]
            public List<MealEntry> Meals { get; set; }

            /// <summary>v2의 모닥불에 단 냄비. 읽기만 한다.</summary>
            [JsonProperty("pot", NullValueHandling = NullValueHandling.Ignore)]
            public PotEntry Pot { get; set; }
        }

        private sealed class MealEntry
        {
            [JsonProperty("side")]
            public int Side { get; set; }

            [JsonProperty("pan", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Pan { get; set; }

            [JsonProperty("stars")]
            public int Stars { get; set; }

            /// <summary>남은 그릇 수.</summary>
            [JsonProperty("left")]
            public int Left { get; set; }

            /// <summary>칸 순서(물, 재료 셋, 소금)대로 물건 이름. 빈 칸은 null.</summary>
            [JsonProperty("items")]
            public List<string> Items { get; set; } = new List<string>();
        }

        private sealed class PotEntry
        {
            /// <summary>칸 순서(물, 재료 셋, 소금)대로 물건 이름. 빈 칸은 null.</summary>
            [JsonProperty("items")]
            public List<string> Items { get; set; } = new List<string>();

            [JsonProperty("elapsed")]
            public float Elapsed { get; set; }

            /// <summary>불 옆에 내려놓은 쪽. 불 위에 걸려 있으면 없음.</summary>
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
