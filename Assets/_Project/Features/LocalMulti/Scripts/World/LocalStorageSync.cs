using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 보관 상자 안의 물건을 방장 기준으로 맞춘다(상자 자체의 설치·철거는 LocalBuildSync).
    ///
    /// 넣기: 가방에서 먼저 빼서 방장에게 보낸다 → 방장이 넣을 수 있는 만큼 넣고, 못 들어간 것은 돌려보낸다.
    /// 꺼내기: 방장에게 부탁한다 → 방장이 그 칸에 남은 만큼 빼서 부탁한 사람에게 보낸다.
    /// 방장은 바뀔 때마다 상자 내용 전부를 모두에게 보낸다. 방장도 같은 길(자기 자신에게 보내기)로 넣고 빼서 순서가 하나로 정해진다.
    /// 그래서 두 사람이 같은 물건을 동시에 꺼내면 먼저 도착한 쪽만 가져가고, 물건이 늘거나 사라지지 않는다.
    /// </summary>
    public sealed class LocalStorageSync : MonoBehaviour, IStorageNet
    {
        private void Awake()
        {
            StorageChest.Net = this;
            WorldMorning.Came += SpoilChests;
        }

        // 방장: 아침에 상자 안의 날고기·날생선이 상한다. 바뀐 상자만 모두에게 다시 보낸다.
        private static void SpoilChests()
        {
            if (!NetworkServer.active) return;
            foreach (var chest in StorageChest.All)
                if (chest != null && chest.Spoil() && chest.NetId != 0) NetworkServer.SendToReady(ContentsMessage(chest));
        }

        private void OnDestroy()
        {
            WorldMorning.Came -= SpoilChests;
            if (ReferenceEquals(StorageChest.Net, this)) StorageChest.Net = null;
        }

        public void RequestPut(StorageChest chest, ResourceType type, int amount, int durability)
        {
            // 아직 다른 PC에 알리기 전(놓은 지 0.2초 안)이거나 연결이 끊겼으면 넣지 않고 돌려준다.
            if (chest == null || chest.NetId == 0 || !NetworkClient.isConnected)
            {
                StorageChest.GiveToLocal(type, amount, durability);
                return;
            }
            // 방장이 "방금 가방에서 빠졌는지" 볼 수 있게 부탁 바로 앞에 가방을 보고한다(같은 순서로 도착).
            HostAuthority.HostAuthorityClient.FlushReport();
            NetworkClient.Send(new Msg.ChestPut { Id = chest.NetId, Type = (int)type, Amount = amount, Durability = durability });
        }

        public void RequestTake(StorageChest chest, int slot, ResourceType type, int amount)
        {
            if (chest == null || chest.NetId == 0 || !NetworkClient.isConnected) return;
            NetworkClient.Send(new Msg.ChestTake { Id = chest.NetId, Slot = slot, Type = (int)type, Amount = amount });
        }

        public static Msg.ChestContents ContentsMessage(StorageChest chest)
        {
            var types = new int[StorageChest.SlotCount];
            var counts = new int[StorageChest.SlotCount];
            var durabilities = new int[StorageChest.SlotCount];
            chest.GetContents(types, counts, durabilities);
            return new Msg.ChestContents { Id = chest.NetId, Types = types, Counts = counts, Durabilities = durabilities };
        }

        private static StorageChest Find(long id) => LocalBuildSync.Instance != null ? LocalBuildSync.Instance.FindChest(id) : null;

        // ================= 방장 =================

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.ChestPut>(OnServerPut);
            NetworkServer.ReplaceHandler<Msg.ChestTake>(OnServerTake);
        }

        private static void OnServerPut(NetworkConnectionToClient conn, Msg.ChestPut msg)
        {
            var chest = Find(msg.Id);
            // 넣는 물건이 방금 그 사람 가방에서 빠졌는지(없는 물건을 넣어 복사하는 조작 대비). 지금은 기록만 한다: 정상 플레이에서 이 로그가 안 찍히는 걸 본 뒤 막는다.
            HostAuthority.HostAuthorityServer.AllowSpend(conn, (ResourceType)msg.Type, msg.Amount, "상자 넣기");
            // 방장 판정(C6): 상자에 손이 닿는지. 멀면 하나도 넣지 않고 전부 돌려보낸다.
            bool near = chest != null && HostAuthority.HostAuthorityServer.InReach(conn, chest.transform.position, HostAuthority.ReachRule.Chest, "상자 넣기");
            int put = near && msg.Amount > 0 ? chest.Put((ResourceType)msg.Type, msg.Amount, msg.Durability) : 0;
            if (put > 0) NetworkServer.SendToReady(ContentsMessage(chest));
            if (put < msg.Amount)
            {
                HostAuthority.HostAuthorityServer.Granted(conn, (ResourceType)msg.Type, msg.Amount - put, msg.Durability);
                conn.Send(new Msg.ChestReturn { Type = msg.Type, Amount = msg.Amount - put, Durability = msg.Durability });
            }
        }

        private static void OnServerTake(NetworkConnectionToClient conn, Msg.ChestTake msg)
        {
            var chest = Find(msg.Id);
            if (chest == null || msg.Amount <= 0) return;
            if (!HostAuthority.HostAuthorityServer.InReach(conn, chest.transform.position, HostAuthority.ReachRule.Chest, "상자 꺼내기")) return;
            int taken = chest.Take(msg.Slot, (ResourceType)msg.Type, msg.Amount, out int durability);
            if (taken <= 0) return;
            NetworkServer.SendToReady(ContentsMessage(chest));
            HostAuthority.HostAuthorityServer.Granted(conn, (ResourceType)msg.Type, taken, durability);
            conn.Send(new Msg.ChestReturn { Type = msg.Type, Amount = taken, Durability = durability });
        }

        // ================= 모두 =================

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.ChestContents>(msg =>
            {
                // 방장 상자는 이미 바뀌어 있다.
                if (NetworkServer.active) return;
                Find(msg.Id)?.SetContents(msg.Types, msg.Counts, msg.Durabilities);
            });
            // 방장도 자기 몫은 이 메시지로 받는다.
            NetworkClient.ReplaceHandler<Msg.ChestReturn>(msg => StorageChest.GiveToLocal((ResourceType)msg.Type, msg.Amount, msg.Durability));
        }
    }
}
