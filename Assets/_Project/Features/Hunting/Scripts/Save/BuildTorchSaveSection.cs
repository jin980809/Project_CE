using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 저장 칸 "build.torches": 땅에 세운 횃불(<see cref="PlacedTorch"/>). 자리·회전·남은 시간.
    /// 되살릴 때 지금 것을 돌려주지 않고 치우고 다시 세운다. 멀티 알림은 LocalTorchSync가 한다.
    /// </summary>
    public sealed class BuildTorchSaveSection : ISaveSection
    {
        public static readonly BuildTorchSaveSection Instance = new BuildTorchSaveSection();

        public string Id => "build.torches";

        public int Version => 1;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new TorchesSave();
            foreach (var torch in PlacedTorch.All)
                if (torch != null)
                    save.Torches.Add(new TorchEntry
                    {
                        Uid = BuildIds.Of(torch),
                        P = SaveVectors.Write(torch.transform.position),
                        R = SaveVectors.Write(torch.transform.rotation),
                        Left = torch.Left,
                    });
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            foreach (var torch in new List<PlacedTorch>(PlacedTorch.All))
                if (torch != null) torch.Remove();

            foreach (var entry in data?.ToObject<TorchesSave>()?.Torches ?? new List<TorchEntry>())
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 position) || !SaveVectors.TryRead(entry.R, out Quaternion rotation)
                    || !SaveVectors.Finite(entry.Left) || entry.Left <= 0)
                {
                    Debug.LogWarning($"[Save] build.torches: #{entry.Uid} 줄이 망가져 세우지 않았습니다.");
                    continue;
                }
                BuildIds.Set(PlacedTorch.Build(position, rotation, entry.Left), entry.Uid);
            }
        }

        /// <summary>파일 모양: {"torches":[{"uid":9,"p":[..],"r":[..],"left":240}]}</summary>
        private sealed class TorchesSave
        {
            [JsonProperty("torches")]
            public List<TorchEntry> Torches { get; set; } = new List<TorchEntry>();
        }

        private sealed class TorchEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }

            [JsonProperty("left")]
            public float Left { get; set; }
        }
    }
}
