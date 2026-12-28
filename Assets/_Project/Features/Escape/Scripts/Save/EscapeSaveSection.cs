using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 저장 칸 "escape.fuel": 탈출 진행도. 기장에게 처음 준 통의 번호와 옮겨진 연료통의 상태.
    /// 수리 단계·기장 자리·탈출 가능은 "기장에게 넣은 통 개수"로 다시 계산되므로 따로 적지 않는다(<see cref="EscapeFuel.Stage"/>).
    /// - 옮겨지지 않은 통은 적지 않는다: 같은 seed면 섬 생성이 같은 자리에 놓는다(번호 Index도 같음).
    /// - 누가 들고 있던 통은 그 자리 아래 땅에 내려놓은 것으로 되살린다(되살릴 때 들고 있을 사람이 없으므로).
    /// 되살리기: 모든 통을 처음 자리로 돌린 뒤 저장된 통만 맞춘다(아침 되감기에서도 같은 결과).
    /// 멀티 참가자에게는 <see cref="EscapeFuel.Restored"/>로 LocalMulti가 다시 알린다.
    /// </summary>
    public sealed class EscapeSaveSection : ISaveSection
    {
        public static readonly EscapeSaveSection Instance = new EscapeSaveSection();

        // 들고 있던 통을 내려놓을 땅을 찾는 거리(m). 손 높이에서 아래로.
        private const float GroundProbeUp = 1f, GroundProbeDown = 6f;

        public string Id => "escape.fuel";

        public int Version => 1;

        public int Order => SaveOrder.Escape;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new EscapeSave { First = EscapeFuel.FirstCan };
            foreach (var can in FuelCan.All)
            {
                if (can == null || !can.Moved) continue;
                var bottom = can.Bottom;
                save.Cans.Add(new CanEntry
                {
                    Index = can.Index,
                    Used = can.State == FuelCanState.Used,
                    Carried = can.State == FuelCanState.Carried,
                    Ground = new[] { bottom.x, bottom.y, bottom.z },
                    Yaw = can.transform.eulerAngles.y,
                });
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var save = data?.ToObject<EscapeSave>() ?? new EscapeSave();
            if (FuelCan.All.Count == 0)
            {
                // 연료통이 없는 섬(테스트 씬 등). 되살릴 것이 없다.
                if (save.Cans.Count > 0) Debug.LogWarning("[Save] escape.fuel: 섬에 연료통이 없어 통 상태를 되살리지 못했습니다.");
            }

            foreach (var can in new List<FuelCan>(FuelCan.All))
                if (can != null) can.ResetHome();

            foreach (var entry in save.Cans)
            {
                var can = EscapeFuel.Find(entry.Index);
                if (can == null)
                {
                    Debug.LogWarning($"[Save] escape.fuel: {entry.Index}번 연료통이 섬에 없습니다(섬 생성이 바뀌었나요?).");
                    continue;
                }
                if (entry.Used)
                {
                    EscapeFuel.ApplyUsedSilently(entry.Index);
                    continue;
                }
                if (entry.Ground == null || entry.Ground.Length != 3 || !Finite(entry.Ground[0]) || !Finite(entry.Ground[1]) || !Finite(entry.Ground[2]) || !Finite(entry.Yaw))
                {
                    Debug.LogWarning($"[Save] escape.fuel: {entry.Index}번 연료통 자리가 망가져 처음 자리에 둡니다.");
                    continue;
                }
                var ground = new Vector3(entry.Ground[0], entry.Ground[1], entry.Ground[2]);
                if (entry.Carried) ground = EscapeFuel.Settle(GroundBelow(ground));
                EscapeFuel.ApplyRest(entry.Index, ground, entry.Yaw);
            }

            EscapeFuel.ApplyFirstCan(save.First ?? OldFirstCan());
            EscapeFuel.RaiseRestored();
        }

        // 12-28 전 저장본에는 처음 준 통이 없다. 그때는 시작 해안 통만 셌으므로 넣은 통 중 그것을, 없으면 넣은 통 아무거나로 본다.
        private static int OldFirstCan()
        {
            int first = -1;
            foreach (var can in FuelCan.All)
            {
                if (can == null || can.State != FuelCanState.Used) continue;
                if (can.Site == FuelSite.Start) return can.Index;
                if (first < 0) first = can.Index;
            }
            return first;
        }

        // 손 높이의 점 아래 땅(건물 바닥 포함). 못 찾으면 그 점.
        private static Vector3 GroundBelow(Vector3 at)
        {
            var from = at + Vector3.up * GroundProbeUp;
            return Physics.Raycast(from, Vector3.down, out var hit, GroundProbeUp + GroundProbeDown, ~0, QueryTriggerInteraction.Ignore) ? hit.point : at;
        }

        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        /// <summary>파일 모양: {"first":0,"cans":[{"index":0,"used":true},{"index":2,"ground":[x,y,z],"yaw":90}]}</summary>
        private sealed class EscapeSave
        {
            [JsonProperty("first")]
            public int? First { get; set; }

            [JsonProperty("cans")]
            public List<CanEntry> Cans { get; set; } = new List<CanEntry>();
        }

        private sealed class CanEntry
        {
            [JsonProperty("index")]
            public int Index { get; set; }

            [JsonProperty("used", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Used { get; set; }

            [JsonProperty("carried", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Carried { get; set; }

            [JsonProperty("ground")]
            public float[] Ground { get; set; }

            [JsonProperty("yaw")]
            public float Yaw { get; set; }
        }
    }
}
