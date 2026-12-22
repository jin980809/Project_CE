using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 저장 칸 "world.bushes"(12-11): 다 따서 사라진 덤불, 열매를 딴 덤불과 다시 열리기까지 남은 시간(초), 가지를 꺾은 횟수(12-21).
    /// 덤불 자리는 섬 시드로 정해지므로 덤불 이름(위치를 4배 해 반올림한 값)만 적는다.
    /// 되살릴 때는 모든 덤불을 처음 모습으로 돌리고 저장본의 것만 다시 적용한다. 예전 저장본에는 사라진 덤불만 있다.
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

        private readonly List<BushState> _states = new List<BushState>();

        public JToken Capture()
        {
            var save = new BushesSave();
            var field = Object.FindFirstObjectByType<IslandField>();
            if (field != null)
            {
                field.CollectBushStates(_states);
                foreach (var state in _states)
                {
                    var k = new[] { state.Key.x, state.Key.y, state.Key.z };
                    if (state.Cleared) save.Cleared.Add(new BushEntry { K = k, Left = BerryBushes.ClearSeconds });
                    else save.Touched.Add(new BushEntry { K = k, Left = state.BerryLeft, Strips = state.Strips });
                }
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var field = Object.FindFirstObjectByType<IslandField>();
            if (field == null) return;
            _states.Clear();
            var save = data?.ToObject<BushesSave>();
            Read(save?.Cleared, true, field.BerryRegrowSeconds);
            Read(save?.Touched, false, field.BerryRegrowSeconds);
            field.RestoreBushStates(_states);
        }

        private void Read(List<BushEntry> entries, bool cleared, float longest)
        {
            if (entries == null) return;
            foreach (var entry in entries)
            {
                if (entry?.K == null || entry.K.Length != 3 || float.IsNaN(entry.Left) || float.IsInfinity(entry.Left)) continue;
                _states.Add(new BushState
                {
                    Key = new Vector3Int(entry.K[0], entry.K[1], entry.K[2]), Cleared = cleared,
                    BerryLeft = Mathf.Clamp(entry.Left, 0f, longest), Strips = entry.Strips,
                });
            }
        }

        /// <summary>파일 모양: {"cleared":[{"k":[x,y,z],"left":1e7}],"touched":[{"k":[x,y,z],"left":320.5,"strips":2}]}</summary>
        private sealed class BushesSave
        {
            [JsonProperty("cleared")]
            public List<BushEntry> Cleared { get; set; } = new List<BushEntry>();

            [JsonProperty("touched")]
            public List<BushEntry> Touched { get; set; } = new List<BushEntry>();
        }

        private sealed class BushEntry
        {
            [JsonProperty("k")]
            public int[] K { get; set; }

            [JsonProperty("strips")]
            public int Strips { get; set; }

            [JsonProperty("left")]
            public float Left { get; set; }
        }
    }
}
