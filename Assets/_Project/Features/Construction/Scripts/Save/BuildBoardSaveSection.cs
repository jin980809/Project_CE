using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 저장 칸 "build.boards": 통나무 묶음과 문(<see cref="PlacedBoard"/>). 집 설계도로 지은 집도 묶음·문으로 풀려 있어 여기 들어간다.
    /// 묶음끼리 받치는 관계는 적지 않는다: 다 놓은 뒤 받침 판정(BoardSupport)이 지을 때와 같게 다시 계산한다(판 땅이 먼저 되살아나므로).
    /// 그래도 칸 모양은 다른 건축물과 같게 저장 번호(uid)를 둔다. 나중 스냅 건축에서 이 위에 무언가 얹힐 수 있게.
    /// </summary>
    public sealed class BuildBoardSaveSection : ISaveSection
    {
        public static readonly BuildBoardSaveSection Instance = new BuildBoardSaveSection();

        public string Id => "build.boards";

        // 2: 문 높이 3m → 2m(12-23).
        public int Version => 2;

        // 1판까지의 문은 3m라 가운데가 이만큼 높게 적혀 있다. 그대로 두면 문이 바닥에서 뜬다.
        private const float OldDoorRise = (3f - PlacedBoard.DoorLength) * .5f;

        public int Order => SaveOrder.Build;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void RegisterOnLoad() => SaveRegistry.Register(Instance);

        public JToken Capture()
        {
            var save = new BoardsSave();
            foreach (var board in PlacedBoard.All)
            {
                if (board == null || !board.gameObject.activeInHierarchy) continue;
                save.Boards.Add(new BoardEntry
                {
                    Uid = BuildIds.Of(board),
                    P = SaveVectors.Write(board.transform.position),
                    R = SaveVectors.Write(board.transform.rotation),
                    Door = board.IsDoor,
                    Fit = board.Fit,
                    DoorState = board.IsDoor ? board.Door.State : 0,
                });
            }
            return JToken.FromObject(save);
        }

        public void Restore(JToken data, int version)
        {
            // 저장본(없으면 빈 섬)으로 바꾼다. 재료는 돌려주지 않는다(Demolish는 돌려줄 목록만 알려 준다).
            foreach (var board in new List<PlacedBoard>(PlacedBoard.All))
                if (board != null && board.gameObject.activeInHierarchy) board.Demolish();

            foreach (var entry in data?.ToObject<BoardsSave>()?.Boards ?? new List<BoardEntry>())
            {
                if (!SaveVectors.TryRead(entry.P, out Vector3 position) || !SaveVectors.TryRead(entry.R, out Quaternion rotation))
                {
                    Debug.LogWarning($"[Save] build.boards: #{entry.Uid} 줄이 망가져 놓지 않았습니다.");
                    continue;
                }
                if (entry.Door && version < 2) position += Vector3.down * OldDoorRise;
                var board = PlacedBoard.Build(position, rotation, entry.Door, SaveVectors.Finite(entry.Fit) ? Mathf.Clamp(entry.Fit, 0f, 3f) : 0f);
                if (board.IsDoor && entry.DoorState != 0) board.Door.SnapState(entry.DoorState > 0 ? 1 : -1);
                BuildIds.Set(board, entry.Uid);
            }
        }

        /// <summary>파일 모양: {"boards":[{"uid":4,"p":[..],"r":[..]}, {"uid":5,"p":[..],"r":[..],"door":true,"doorState":0}]}</summary>
        private sealed class BoardsSave
        {
            [JsonProperty("boards")]
            public List<BoardEntry> Boards { get; set; } = new List<BoardEntry>();
        }

        private sealed class BoardEntry
        {
            [JsonProperty("uid")]
            public long Uid { get; set; }

            [JsonProperty("p")]
            public float[] P { get; set; }

            [JsonProperty("r")]
            public float[] R { get; set; }

            [JsonProperty("door", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public bool Door { get; set; }

            /// <summary>두 경사 사이에 맞춘 판의 길이(m). 다른 부품에는 적지 않는다.</summary>
            [JsonProperty("fit", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public float Fit { get; set; }

            /// <summary>0 닫힘, 1·-1 열림(여는 쪽).</summary>
            [JsonProperty("doorState", DefaultValueHandling = DefaultValueHandling.Ignore)]
            public int DoorState { get; set; }
        }
    }
}
