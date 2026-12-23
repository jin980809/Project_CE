using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "build.beds": 침대 자리. 누워 있던 것은 저장하지 않는다(불러오면 서 있음).
    /// 멀티: 새로 생긴 침대는 LocalBedSync가 찾아 알린다.
    /// </summary>
    public sealed class BuildBedSaveSection : ISaveSection
    {
        public static readonly BuildBedSaveSection Instance = new BuildBedSaveSection();

        public string Id => "build.beds";

        public int Version => 1;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new BedsSave();
            foreach (var bed in Bed.All)
                if (bed != null)
                    save.Beds.Add(new BedEntry { Uid = BuildIds.Of(bed), P = SaveVectors.Write(bed.transform.position), R = SaveVectors.Write(bed.transform.rotation) });
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var save = data?.ToObject<BedsSave>() ?? new BedsSave();
            // 저장본(없으면 빈 섬)으로 바꾼다. 재료는 돌려주지 않는다(아침 되감기).
            foreach (var bed in new List<Bed>(Bed.All))
                if (bed != null) bed.RemoveSilently();
            foreach (var entry in save.Beds)
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 position) || !SaveVectors.TryRead(entry.R, out Quaternion rotation))
                {
                    Debug.LogWarning($"[Save] build.beds: 침대 #{entry.Uid} 줄이 망가져 놓지 않았습니다.");
                    continue;
                }
                BuildIds.Set(Bed.Build(position, rotation), entry.Uid);
            }
        }

        /// <summary>파일 모양: {"beds":[{"uid":8,"p":[..],"r":[..]}]}</summary>
        private sealed class BedsSave
        {
            [JsonProperty("beds")]
            public List<BedEntry> Beds { get; set; } = new List<BedEntry>();
        }

        private sealed class BedEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }
        }
    }
}
