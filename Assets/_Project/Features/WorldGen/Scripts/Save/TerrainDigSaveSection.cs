using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 저장 칸 "world.digs": 삽으로 판 자리와 흙을 쌓은 자리(x, z)를 한 순서대로. v2(12-22)부터 쌓은 자리에는 "fill"이 붙는다.
    /// 판 높이는 그때 땅에 따라 정해지므로 결과(높이맵) 대신 자리만 담고, 되살릴 때 seed로 만든 땅에 같은 순서로 다시 판다.
    /// 건물·바닥 아이템보다 먼저 되살린다(<see cref="SaveOrder.Terrain"/>).
    /// </summary>
    public sealed class TerrainDigSaveSection : ISaveSection
    {
        public static readonly TerrainDigSaveSection Instance = new TerrainDigSaveSection();

        public string Id => "world.digs";

        public int Version => 2;

        public int Order => SaveOrder.Terrain;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad()
        {
            IslandTerrainDigger.PendingRestore = null;
            SaveRegistry.Register(Instance);
        }

        public JToken Capture()
        {
            var save = new DigsSave();
            var digger = IslandTerrainDigger.Instance;
            if (digger != null)
                foreach (var dig in digger.Digs)
                    save.Digs.Add(new DigEntry { X = dig.x, Z = dig.y, Fill = dig.Fill });
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var digs = new List<DigSpot>();
            if (data != null)
                foreach (var entry in data.ToObject<DigsSave>()?.Digs ?? new List<DigEntry>())
                    digs.Add(new DigSpot(entry.X, entry.Z, entry.Fill));

            // 저장본에 없으면(data == null) 판 땅이 없는 처음 상태로 둔다.
            var digger = IslandTerrainDigger.Instance;
            if (digger != null) digger.ReplaceAll(digs);
            else IslandTerrainDigger.PendingRestore = digs;
        }

        /// <summary>파일 모양: {"digs":[{"x":12.3,"z":-45.6}, {"x":1,"z":2,"fill":true}, ...]}</summary>
        private sealed class DigsSave
        {
            [JsonProperty("digs")]
            public List<DigEntry> Digs { get; set; } = new List<DigEntry>();
        }

        private sealed class DigEntry
        {
            [JsonProperty("x")]
            public float X { get; set; }

            [JsonProperty("z")]
            public float Z { get; set; }

            // 판 자리(false)는 적지 않는다. v1 저장본에는 없으므로 모두 판 자리로 읽힌다.
            [JsonProperty("fill", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Fill { get; set; }
        }
    }
}
