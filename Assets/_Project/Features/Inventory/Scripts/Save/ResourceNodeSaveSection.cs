using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 저장 칸 "world.nodes": 캐서 사라진 채집물과 다시 나타날 때까지 남은 시간.
    /// 채집물 자체는 seed로 다시 만들어지므로, 지금 사라져 있는 것만 담는다.
    /// 버전 2(12-15): 쓰러진 통나무의 남은 토막·쓰러진 쪽, 캐다 만 바위·베다 만 나무(아직 서 있음)의 남은 횟수·찍은 쪽도 담는다. 버전 1은 그대로 열린다.
    ///
    /// 채집물 번호는 위치(10cm 반올림)로 만든다. 같은 seed·같은 생성기 버전이면 판이 바뀌어도 같은 번호가 나온다.
    /// (생성기 버전이 다른 저장본을 열지 않는 이유. LocalWorldSync의 네트워크 번호와 같은 계산)
    /// </summary>
    public sealed class ResourceNodeSaveSection : ISaveSection
    {
        public static readonly ResourceNodeSaveSection Instance = new ResourceNodeSaveSection();

        public string Id => "world.nodes";

        public int Version => 2;

        public int Order => SaveOrder.World;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new NodesSave();
            foreach (var pair in Index())
            {
                var node = pair.Value;
                if (!node.Changed) continue;
                save.Depleted.Add(new DepletedNode
                {
                    Id = pair.Key,
                    Remaining = node.RespawnRemaining,
                    Standing = node.Available,
                    Pieces = node.Pieces > 0 ? node.Pieces : 0,
                    Yaw = node.StateYaw,
                });
            }

            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            var depleted = new Dictionary<int, DepletedNode>();
            if (data != null)
            {
                foreach (var node in data.ToObject<NodesSave>()?.Depleted ?? new List<DepletedNode>())
                {
                    depleted[node.Id] = node;
                }
            }

            foreach (var pair in Index())
            {
                var node = pair.Value;
                if (depleted.TryGetValue(pair.Key, out var saved))
                {
                    if (saved.Standing) node.ApplyRemoteState(true, saved.Pieces, saved.Yaw);
                    else node.ApplyRemoteState(false, saved.Pieces, saved.Yaw, Mathf.Max(0f, saved.Remaining));
                }
                else if (!node.Available)
                {
                    // 저장본에서는 있던 채집물(아침 되감기). 남은 시간 0으로 두면 다음 프레임에 다시 나타난다.
                    node.ApplyRemoteHarvest(0f);
                }
                else if (node.Changed)
                {
                    // 저장본에서는 손대지 않은 바위·나무: 찍은 횟수를 되돌린다.
                    node.ApplyRemoteState(true, -1, 0f);
                }
            }
        }

        // 같은 번호가 나오면(거의 없음) 생긴 순서대로 1씩 더한다. 생긴 순서도 같은 seed면 같다.
        private static Dictionary<int, ResourceNode> Index()
        {
            var nodes = new Dictionary<int, ResourceNode>();
            foreach (var node in ResourceNode.All)
            {
                if (node == null) continue;
                var p = node.transform.position;
                int id = unchecked(Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.z * 10f) * 19349663 ^ Mathf.RoundToInt(p.y * 10f) * 83492791);
                while (nodes.ContainsKey(id)) id = unchecked(id + 1);
                nodes[id] = node;
            }

            return nodes;
        }

        /// <summary>파일 모양: {"depleted":[{"id":123,"remaining":4.5,"pieces":2,"yaw":90}]}</summary>
        private sealed class NodesSave
        {
            [JsonProperty("depleted")]
            public List<DepletedNode> Depleted { get; set; } = new List<DepletedNode>();
        }

        private sealed class DepletedNode
        {
            [JsonProperty("id")]
            public int Id { get; set; }

            /// <summary>다시 나타날 때까지 남은 초.</summary>
            [JsonProperty("remaining")]
            public float Remaining { get; set; }

            /// <summary>아직 서 있음(캐다 만 바위·베다 만 나무). 없으면 사라진 것.</summary>
            [JsonProperty("standing", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Standing { get; set; }

            /// <summary>쓰러진 통나무의 남은 토막 / 캐다 만 바위의 남은 돌 / 베다 만 나무의 남은 횟수. 0 = 없음.</summary>
            [JsonProperty("pieces", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public int Pieces { get; set; }

            /// <summary>나무가 쓰러진 쪽. 서 있으면 처음 찍은 쪽(°).</summary>
            [JsonProperty("yaw", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public float Yaw { get; set; }
        }
    }
}
