using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 저장 칸 "build.ladders": 세운 사다리(<see cref="FieldLadder"/>). 발 자리·회전·길이·기울기·꼭대기에서 올라서는 자리.
    /// 사다리가 기댄 벽은 적지 않는다: 꼭대기 자리(landing)를 그대로 되살리므로 벽이 먼저 없어도 같은 모양이 된다.
    /// 되살릴 때 지금 사다리를 재료 없이 치우고 다시 세운다. 멀티 알림은 LocalBuildSync가 한다.
    /// </summary>
    public sealed class BuildLadderSaveSection : ISaveSection
    {
        public static readonly BuildLadderSaveSection Instance = new BuildLadderSaveSection();

        public string Id => "build.ladders";

        public int Version => 1;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new LaddersSave();
            foreach (var ladder in FieldLadder.All)
            {
                if (ladder == null || !ladder.gameObject.activeInHierarchy) continue;
                save.Ladders.Add(new LadderEntry
                {
                    Uid = BuildIds.Of(ladder),
                    P = SaveVectors.Write(ladder.transform.position),
                    R = SaveVectors.Write(ladder.transform.rotation),
                    Length = ladder.Length,
                    Lean = ladder.Lean,
                    Lookout = ladder.IsLookout,
                    Landing = SaveVectors.Write(ladder.Landing),
                });
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            foreach (var ladder in new List<FieldLadder>(FieldLadder.All))
                if (ladder != null && ladder.gameObject.activeInHierarchy) ladder.Demolish();

            foreach (var entry in data?.ToObject<LaddersSave>()?.Ladders ?? new List<LadderEntry>())
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 foot) || !SaveVectors.TryRead(entry.R, out Quaternion rotation)
                    || !SaveVectors.TryRead(entry.Landing, out Vector3 landing)
                    || !SaveVectors.Finite(entry.Length) || entry.Length <= 0 || !SaveVectors.Finite(entry.Lean))
                {
                    Debug.LogWarning($"[Save] build.ladders: #{entry.Uid} 줄이 망가져 세우지 않았습니다.");
                    continue;
                }
                BuildIds.Set(FieldLadder.Build(foot, rotation, entry.Length, entry.Lean, landing, entry.Lookout), entry.Uid);
            }
        }

        /// <summary>파일 모양: {"ladders":[{"uid":8,"p":[..],"r":[..],"length":4,"lean":12,"landing":[..]}]}</summary>
        private sealed class LaddersSave
        {
            [JsonProperty("ladders")]
            public List<LadderEntry> Ladders { get; set; } = new List<LadderEntry>();
        }

        private sealed class LadderEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }

            [JsonProperty("length")]
            public float Length { get; set; }

            [JsonProperty("lean")]
            public float Lean { get; set; }

            [JsonProperty("lookout", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Lookout { get; set; }

            [JsonProperty("landing")]
            public float[] Landing { get; set; }
        }
    }
}
