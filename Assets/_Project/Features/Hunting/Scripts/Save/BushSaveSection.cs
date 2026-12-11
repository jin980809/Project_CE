using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 저장 칸 "world.bushes"(12-11): 열매·가지·잎을 다 따서 사라진 덤불과 다시 자라기까지 남은 시간(초).
    /// 덤불 자리는 섬 시드로 정해지므로 덤불 이름(위치를 4배 해 반올림한 값)만 적는다.
    /// 되살릴 때는 지금 사라진 덤불을 모두 다시 자라게 하고 저장본의 것만 다시 사라지게 한다.
    /// 늦게 들어온 참가자에게는 LocalWildlifeSync 스냅숏이 따로 보낸다.
    /// </summary>
    public sealed class BushSaveSection : ISaveSection
    {
        public static readonly BushSaveSection Instance = new BushSaveSection();

        public string Id => "world.bushes";

        public int Version => 1;

        public int Order => SaveOrder.World;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        private readonly List<Vector3Int> _keys = new List<Vector3Int>();
        private readonly List<float> _lefts = new List<float>();

        public JToken Capture()
        {
            var save = new BushesSave();
            var field = Object.FindFirstObjectByType<IslandField>();
            if (field != null)
            {
                field.CollectClearedBushes(_keys, _lefts);
                for (int i = 0; i < _keys.Count; i++)
                    save.Cleared.Add(new BushEntry { K = new[] { _keys[i].x, _keys[i].y, _keys[i].z }, Left = _lefts[i] });
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var field = Object.FindFirstObjectByType<IslandField>();
            if (field == null) return;
            _keys.Clear();
            _lefts.Clear();
            foreach (var entry in data?.ToObject<BushesSave>()?.Cleared ?? new List<BushEntry>())
            {
                if (entry?.K == null || entry.K.Length != 3 || float.IsNaN(entry.Left) || float.IsInfinity(entry.Left)) continue;
                _keys.Add(new Vector3Int(entry.K[0], entry.K[1], entry.K[2]));
                _lefts.Add(Mathf.Clamp(entry.Left, 1f, BerryBushes.ClearSeconds));
            }
            field.RestoreClearedBushes(_keys, _lefts);
        }

        /// <summary>파일 모양: {"cleared":[{"k":[x,y,z],"left":320.5}]}</summary>
        private sealed class BushesSave
        {
            [JsonProperty("cleared")]
            public List<BushEntry> Cleared { get; set; } = new List<BushEntry>();
        }

        private sealed class BushEntry
        {
            [JsonProperty("k")]
            public int[] K { get; set; }

            [JsonProperty("left")]
            public float Left { get; set; }
        }
    }
}
