using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "build.facilities": 작업대와 보관 상자(+ 안의 물건). 서로 기대지 않으므로 하나씩 따로.
    /// 상자 안 물건 종류는 이름("Wood")으로 적는다(<see cref="GroundItemSaveSection"/>과 같은 까닭).
    /// 되살릴 때 지금 것을 재료·물건 없이 치우고 다시 놓는다. 멀티 알림은 LocalBuildSync가 한다(상자 내용 포함).
    /// </summary>
    public sealed class BuildFacilitySaveSection : ISaveSection
    {
        public static readonly BuildFacilitySaveSection Instance = new BuildFacilitySaveSection();

        public string Id => "build.facilities";

        public int Version => 1;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new FacilitiesSave();
            foreach (var bench in Workbench.All)
                if (bench != null && bench.gameObject.activeInHierarchy)
                    save.Benches.Add(new PlaceEntry { Uid = BuildIds.Of(bench), P = SaveVectors.Write(bench.transform.position), R = SaveVectors.Write(bench.transform.rotation) });

            var types = new int[StorageChest.SlotCount];
            var counts = new int[StorageChest.SlotCount];
            var durabilities = new int[StorageChest.SlotCount];
            foreach (var chest in StorageChest.All)
            {
                if (chest == null || !chest.gameObject.activeInHierarchy) continue;
                var entry = new ChestEntry { Uid = BuildIds.Of(chest), P = SaveVectors.Write(chest.transform.position), R = SaveVectors.Write(chest.transform.rotation) };
                chest.GetContents(types, counts, durabilities);
                for (int i = 0; i < StorageChest.SlotCount; i++)
                    if (counts[i] > 0) entry.Slots.Add(new SlotEntry { Slot = i, Type = ((ResourceType)types[i]).ToString(), Count = counts[i],
                        Durability = durabilities[i] > 0 ? durabilities[i] : (int?)null });
                save.Chests.Add(entry);
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var save = data?.ToObject<FacilitiesSave>() ?? new FacilitiesSave();

            // 저장본(없으면 빈 섬)으로 바꾼다. 재료·상자 물건은 돌려주지도 쏟지도 않는다(아침 되감기).
            foreach (var bench in new List<Workbench>(Workbench.All))
                if (bench != null && bench.gameObject.activeInHierarchy) bench.Demolish();
            foreach (var chest in new List<StorageChest>(StorageChest.All))
                if (chest != null && chest.gameObject.activeInHierarchy) chest.RemoveSilently();

            foreach (var entry in save.Benches)
            {
                if (!Read(entry, "작업대", out var position, out var rotation)) continue;
                BuildIds.Set(Workbench.Build(position, rotation), entry.Uid);
            }

            foreach (var entry in save.Chests)
            {
                if (!Read(entry, "보관 상자", out var position, out var rotation)) continue;
                var chest = StorageChest.Build(position, rotation);
                var types = new int[StorageChest.SlotCount];
                var counts = new int[StorageChest.SlotCount];
                var durabilities = new int[StorageChest.SlotCount];
                // 시트에서 칸 수가 줄어 자리가 없어진 물건은 아래에서 빈 칸으로 옮긴다.
                var moved = new List<(ResourceType Type, SlotEntry Slot)>();
                foreach (var slot in entry.Slots)
                {
                    if (slot.Slot < 0 || slot.Count <= 0
                        || !Enum.TryParse(slot.Type, out ResourceType type) || !Enum.IsDefined(typeof(ResourceType), type))
                    {
                        Debug.LogWarning($"[Save] build.facilities: 상자 #{entry.Uid}의 {slot.Slot}칸({slot.Type} {slot.Count})을 읽지 못해 비웁니다.");
                        continue;
                    }
                    if (ResourceTypeNames.Removed(type)) continue;
                    if (slot.Slot >= types.Length)
                    {
                        moved.Add((type, slot));
                        continue;
                    }
                    types[slot.Slot] = (int)type;
                    counts[slot.Slot] = slot.Count;
                    durabilities[slot.Slot] = slot.Durability ?? 0;
                }
                foreach (var (type, slot) in moved)
                {
                    int free = Array.IndexOf(counts, 0);
                    if (free < 0)
                    {
                        Debug.LogWarning($"[Save] build.facilities: 상자 #{entry.Uid}의 칸이 줄어 {slot.Type} {slot.Count}개를 넣을 칸이 없습니다.");
                        continue;
                    }
                    types[free] = (int)type;
                    counts[free] = slot.Count;
                    durabilities[free] = slot.Durability ?? 0;
                }
                chest.SetContents(types, counts, durabilities);
                BuildIds.Set(chest, entry.Uid);
            }
        }

        private static bool Read(PlaceEntry entry, string name, out Vector3 position, out Quaternion rotation)
        {
            rotation = Quaternion.identity;
            if (SaveVectors.TryRead(entry.P, out position) && SaveVectors.TryRead(entry.R, out rotation)) return true;
            Debug.LogWarning($"[Save] build.facilities: {name} #{entry.Uid} 줄이 망가져 놓지 않았습니다.");
            return false;
        }

        /// <summary>파일 모양: {"benches":[{"uid":6,"p":[..],"r":[..]}], "chests":[{"uid":7,"p":[..],"r":[..],"slots":[{"slot":0,"type":"Wood","count":12}]}]}</summary>
        private sealed class FacilitiesSave
        {
            [JsonProperty("benches")]
            public List<PlaceEntry> Benches { get; set; } = new List<PlaceEntry>();

            [JsonProperty("chests")]
            public List<ChestEntry> Chests { get; set; } = new List<ChestEntry>();
        }

        private class PlaceEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }
        }

        private sealed class ChestEntry : PlaceEntry
        {
            [JsonProperty("slots")]
            public List<SlotEntry> Slots { get; set; } = new List<SlotEntry>();
        }

        private sealed class SlotEntry
        {
            [JsonProperty("slot")]
            public int Slot { get; set; }

            [JsonProperty("type")]
            public string Type { get; set; }

            [JsonProperty("count")]
            public int Count { get; set; }

            /// <summary>남은 내구도. 닳지 않는 것과 옛 저장본에는 없다(null = 새것).</summary>
            [JsonProperty("durability", NullValueHandling = NullValueHandling.Ignore)]
            public int? Durability { get; set; }
        }
    }
}
