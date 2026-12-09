using System;
using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 PC에서만 쓰는 참가자 상태 목록. 접속 번호(Mirror connectionId)로 찾는다.
    /// 계정 번호로 바꾸는 건 참가표 확인(A1)이 생긴 뒤. 세이브의 플레이어 칸은 계정 번호로 저장해야 하기 때문.
    /// </summary>
    public static class HostPlayers
    {
        private static readonly Dictionary<int, HostPlayer> Players = new Dictionary<int, HostPlayer>();

        /// <summary>가방 칸 수와 쌓이는 개수. 방장 PC의 PlayerInventory 설정을 쓴다(모두 같은 빌드라 같음). 섬이 열릴 때 채운다.</summary>
        public static int SlotCount { get; set; }
        public static Func<ResourceType, int> StackFor { get; set; }

        public static IReadOnlyCollection<HostPlayer> All => Players.Values;

        public static bool TryGet(int connectionId, out HostPlayer player) => Players.TryGetValue(connectionId, out player);

        /// <summary>없으면 만든다. 가방 규칙을 아직 모르면(섬이 열리기 전) null.</summary>
        public static HostPlayer GetOrCreate(int connectionId)
        {
            if (Players.TryGetValue(connectionId, out var player)) return player;
            if (SlotCount < 1 || StackFor == null) return null;
            player = new HostPlayer(connectionId, SlotCount, StackFor);
            Players[connectionId] = player;
            return player;
        }

        public static void Remove(int connectionId) => Players.Remove(connectionId);

        public static void Clear()
        {
            Players.Clear();
            SlotCount = 0;
            StackFor = null;
        }
    }
}
