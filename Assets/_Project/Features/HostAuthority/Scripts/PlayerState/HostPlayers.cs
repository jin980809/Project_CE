using System;
using System.Collections.Generic;
using ProjectCE.Core;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 PC에서만 쓰는 참가자 상태 목록. 접속 번호(Mirror connectionId)로 찾는다.
    /// 섬 세이브의 플레이어 칸은 접속마다 정한 저장 이름(<see cref="SaveKeyOf"/>, 계정 번호에서 만듦)으로 저장한다.
    /// </summary>
    public static class HostPlayers
    {
        private static readonly Dictionary<int, HostPlayer> Players = new Dictionary<int, HostPlayer>();

        /// <summary>가방 칸 수와 쌓이는 개수. 방장 PC의 PlayerInventory 설정을 쓴다(모두 같은 빌드라 같음). 섬이 열릴 때 채운다.</summary>
        public static int SlotCount { get; set; }
        public static Func<ResourceType, int> StackFor { get; set; }

        /// <summary>음식·물 1개를 먹으면 오르는 포만감·수분·체력(Core Food). 생존 수치 검사(B2)에 쓴다. 없으면 음식으로 오르는 것을 인정하지 않는다.</summary>
        public static Func<ResourceType, float> HungerOf { get; set; }
        public static Func<ResourceType, float> ThirstOf { get; set; }
        public static Func<ResourceType, float> HealOf { get; set; }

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

        public static void Remove(int connectionId)
        {
            Players.Remove(connectionId);
            SaveKeys.Remove(connectionId);
        }

        // ---- 섬 세이브 이름 ----
        // 접속 번호는 다시 들어오면 바뀌므로, 저장본에는 계정에서 만든 이름으로 남긴다.

        private static readonly Dictionary<int, string> SaveKeys = new Dictionary<int, string>();

        /// <summary>방장 자신의 저장 이름. 월드는 방장 계정 것이라 늘 같은 사람이다.</summary>
        public const string OwnerKey = "owner";

        /// <summary>참가표로 확인한 계정의 저장 이름. 계정 번호가 없으면(같은 공유기 방 손님) null: 저장하지 않는다.</summary>
        public static string AccountKey(long accountId) => accountId > 0 ? "account:" + accountId : null;

        /// <summary>접속이 받아들여질 때 부른다(LocalAuthenticator). key가 null이면 이 사람은 저장하지 않는다.</summary>
        public static void SetSaveKey(int connectionId, string key)
        {
            if (string.IsNullOrEmpty(key)) SaveKeys.Remove(connectionId);
            else SaveKeys[connectionId] = key;
        }

        public static string SaveKeyOf(int connectionId) => SaveKeys.TryGetValue(connectionId, out var key) ? key : null;

        public static void Clear()
        {
            // 저장 이름(SaveKeys)은 지우지 않는다: 서버를 켠 직후 방장 접속이 먼저 인증되고 나서 Clear가 불릴 수 있다.
            // 접속이 받아들여질 때마다 다시 정하므로(SetSaveKey) 옛 값이 남아도 덮인다.
            Players.Clear();
            SlotCount = 0;
            StackFor = null;
            HungerOf = null;
            ThirstOf = null;
            HealOf = null;
        }
    }
}
