using Mirror;
using ProjectCE.Core;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 연료통 기믹 상태(Core <see cref="GimmickStates"/>)를 방장 기준으로 맞춘다(12-16).
    /// 동물은 방장 PC에서만 움직이므로 박치기·우두머리 같은 기믹 결과(확률 포함)는 방장만 정하고, 참가자는 받기만 한다.
    /// 참가자가 보내는 것은 독 열매에 중독됐다는 소식과 게를 잡았다는 소식뿐이다. 늦게 들어온 사람에게는 지금 값을 연출 없이(Live = false) 한꺼번에 보낸다.
    /// </summary>
    public sealed class LocalGimmickSync : MonoBehaviour
    {
        public static LocalGimmickSync Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            GimmickStates.IsAuthority = IsAuthority;
            GimmickStates.Send = Broadcast;
            BerryLore.Ask = () => { if (NetworkClient.isConnected) NetworkClient.Send(new Msg.PoisonBerryLearned()); };
            CrabStock.Ask = slot => { if (NetworkClient.isConnected) NetworkClient.Send(new Msg.CrabTaken { Slot = (byte)slot }); };
        }

        private void OnDestroy()
        {
            if (Instance != this) return;
            Instance = null;
            GimmickStates.IsAuthority = null;
            GimmickStates.Send = null;
            BerryLore.Ask = null;
            CrabStock.Ask = null;
        }

        // 접속이 끊겨 혼자 남았으면(방장이 튕겨 기다리는 중 포함) 결과를 정하지 않는다. 방장이거나 아예 연결 전(혼자)이면 정한다.
        private static bool IsAuthority() => NetworkServer.active || !NetworkClient.active;

        private static void Broadcast(string key, int value)
        {
            if (!NetworkServer.active) return;
            MorningRollback.SendToGuests(new Msg.GimmickState { Key = key, Value = value, Live = true });
        }

        /// <summary>방장: 늦게 들어온 사람에게 지금 기믹 상태를 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn)
        {
            foreach (var pair in GimmickStates.All)
                conn.Send(new Msg.GimmickState { Key = pair.Key, Value = pair.Value, Live = false });
        }

        public static void RegisterServerHandlers()
        {
            // 참가자가 기믹 상태를 보낼 일은 없다. 모르는 메시지로 끊기지 않게만 받아서 버린다.
            NetworkServer.ReplaceHandler<Msg.GimmickState>((conn, msg) => { });
            NetworkServer.ReplaceHandler<Msg.PoisonBerryLearned>((conn, msg) => BerryLore.Learn());
            NetworkServer.ReplaceHandler<Msg.CrabTaken>((conn, msg) => CrabStock.Take(msg.Slot));
        }

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.GimmickState>(msg =>
            {
                // 방장 자신은 이미 정한 값을 가지고 있다.
                if (NetworkServer.active) return;
                GimmickStates.Apply(msg.Key, msg.Value, msg.Live);
            });
        }
    }
}
