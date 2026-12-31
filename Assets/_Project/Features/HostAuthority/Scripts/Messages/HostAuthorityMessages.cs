using ProjectCE.Core;
using Mirror;
using UnityEngine;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 판정용 메시지. 팀장님 동기화 메시지(LocalMultiMessages)와 따로 둔다.
    /// 요청(참가자 → 방장)과 결과(방장 → 참가자)를 짝으로 만들고, 요청 번호(RequestId)로 짝을 맞춘다.
    /// 받는 쪽이 등록하지 않은 메시지를 받으면 Mirror가 접속을 끊으므로, 등록은 <see cref="HostAuthorityNetwork"/>가 먼저 한다.
    /// </summary>
    public static class HostAuthorityMessages
    {
        // ---- 가방 (B4) ----

        /// <summary>
        /// 참가자 → 방장: 내 가방 전체. 전환 기간에만 쓴다(가방에 들어오는 일이 아직 참가자 PC에서 일어나서).
        /// AppliedRequest = 내가 마지막으로 적용한 방장 결과의 요청 번호. 방장은 그보다 오래된 보고를 버린다.
        /// </summary>
        public struct BagReport : NetworkMessage
        {
            public int AppliedRequest;
            /// <summary>적용한 저장본 되돌리기(PlayerRestore) 번호. 방장은 이보다 새 번호를 보냈으면 이 보고를 버린다.</summary>
            public int Restored;
            public int[] Types;
            public int[] Counts;
            /// <summary>칸마다 남은 내구도. 닳지 않는 것은 0.</summary>
            public int[] Durabilities;
        }

        // ---- 생존 수치·장비 보고 (B2) ----

        /// <summary>참가자 → 방장: 지금 생존 수치와 입은 장비(1초마다, 장비가 바뀌면 바로). 방장은 좋아질 수 있는 만큼만 믿는다.</summary>
        public struct VitalsReport : NetworkMessage
        {
            public int Restored;
            public PlayerVitals Vitals;
            /// <summary>PlayerEquipment 칸 순서, 빈 칸은 -1.</summary>
            public int[] Worn;
            /// <summary>입은 것의 남은 내구도(Worn과 같은 순서).</summary>
            public int[] WornDurability;
        }

        // ---- 섬 세이브 되돌리기 ----

        /// <summary>
        /// 방장 → 그 사람(방장 자신 포함): 섬 저장본에 남아 있던 내 가방·장비·생존 수치. 받으면 그대로 맞추고,
        /// 이후 보고에 Seq를 실어 보낸다. 섬에 처음 들어왔을 때와 아침으로 되감았을 때 온다.
        /// </summary>
        public struct PlayerRestore : NetworkMessage
        {
            public int Seq;
            public int[] Types;
            public int[] Counts;
            /// <summary>칸마다 남은 내구도. 0이면 새것(옛 저장본)이거나 닳지 않는 것.</summary>
            public int[] Durabilities;
            public int[] Worn;
            public int[] WornDurability;
            public bool HasVitals;
            public PlayerVitals Vitals;
            /// <summary>밝힌 지도(Core MapReveal 형식). 저장본에 없으면 null이고, 그러면 지금 지도를 그대로 둔다.</summary>
            public byte[] Map;
            /// <summary>만들어 본 제작법. 저장본에 없으면 null이고, 그러면 지금 것을 그대로 둔다.</summary>
            public string[] Recipes;
        }

        // ---- 밝힌 지도 (12-11) ----

        /// <summary>참가자 → 방장: 내 밝힌 지도 전체(바뀌었을 때만, 몇 초에 한 번). 방장은 섬 세이브에 쓰려고 기억만 한다.</summary>
        public struct MapReport : NetworkMessage
        {
            public int Restored;
            public byte[] Map;
        }

        // ---- 만들어 본 제작법 (12-15) ----

        /// <summary>참가자 → 방장: 내가 만들어 본 제작법 전체(바뀌었을 때만). 방장은 섬 세이브에 쓰려고 기억만 한다.</summary>
        public struct RecipesReport : NetworkMessage
        {
            public int Restored;
            public string[] Ids;
        }

        // ---- 바닥에 버리기 (B6) ----

        /// <summary>참가자 → 방장: Slot 칸에서 Amount개를 Position에서 Velocity로 던져 버리고 싶다.</summary>
        public struct DropRequest : NetworkMessage
        {
            public int RequestId;
            public int Slot;
            public int Amount;
            public Vector3 Position;
            public Vector3 Velocity;
        }

        /// <summary>
        /// 방장 → 그 참가자: 버리기 결과. 허락이면 참가자는 자기 가방 Slot에서 Amount개를 빼고(물건은 방장이 만들어 모두에게 보냄),
        /// 거절이면 아무것도 바꾸지 않는다. Reason은 <see cref="RejectReasons"/>.
        /// </summary>
        public struct DropResult : NetworkMessage
        {
            public int RequestId;
            public bool Accepted;
            public string Reason;
            public int Slot;
            public int Type;
            public int Amount;
            /// <summary>버린 것의 남은 내구도. 답을 기다리는 사이 같은 도구끼리 자리를 바꿨어도 그 도구를 빼게 한다.</summary>
            public int Durability;
            /// <summary>방장이 바닥에 만든 아이템 번호(GroundItem.NetId). 버린 사람 화면에서 바로 도로 줍지 않게 막을 때 쓴다.</summary>
            public long ItemId;
        }

        // ---- 건축물·시설 회수 (C3·C4) ----

        /// <summary>회수할 것의 종류. 번호(TargetId)는 LocalBuildSync가 붙인 것(모든 PC에서 같음).</summary>
        public enum RemoveKind
        {
            Site = 0,
            Workbench = 1,
            Chest = 2,
            // 3은 사다리였다(#44에서 사다리 회수를 각자 PC로 되돌림). 번호가 겹치지 않게 비워 둔다.
            Board = 4,
            Lookout = 5,
            Raft = 6,
            Campfire = 7,
            // 먹이통(12-29).
            Farm = 8,
        }

        /// <summary>참가자 → 방장: 이걸 회수하고 싶다. 참가자는 결과가 올 때까지 아무것도 지우지 않는다.</summary>
        public struct RemoveRequest : NetworkMessage
        {
            public long TargetId;
            public int Kind;
        }

        /// <summary>
        /// 방장 → 그 참가자: 회수 결과. 허락이면 방장이 자기 섬에서 지웠고(모두에게 철거 소식이 감),
        /// 재료도 방장이 그 사람 앞 바닥에 떨어뜨렸다. Types·Counts는 안내 문구용이라 가방에 넣지 않는다. 상자 안 물건은 방장이 자기 사본을 바닥에 쏟는다.
        /// </summary>
        public struct RemoveResult : NetworkMessage
        {
            public long TargetId;
            public bool Accepted;
            public string Reason;
            public int[] Types;
            public int[] Counts;
        }

        // ---- 제작 (C8) ----

        /// <summary>참가자 → 방장: 이 레시피를 만들기 시작하고 싶다. 재료는 결과가 온 뒤에 뺀다.</summary>
        public struct CraftRequest : NetworkMessage
        {
            public int RequestId;
            public string RecipeId;
            /// <summary>한 번에 만들 횟수(1 이상). 재료와 결과가 이 배수만큼이다.</summary>
            public int Count;
        }

        /// <summary>방장 → 그 참가자: 제작 결과. 허락이면 방장 사본에서 재료를 이미 뺐고, 참가자는 재료를 빼고 만들기 시작한다.</summary>
        public struct CraftResult : NetworkMessage
        {
            public int RequestId;
            public bool Accepted;
            public string Reason;
        }
    }
}
