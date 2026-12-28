using System.Collections.Generic;
using Mirror;
using ProjectCE.Features.Escape;
using UnityEngine;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 연료통 들기·내려놓기·기장 급유 동기화(12-09). 방장이 판정한다.
    /// - 연료통 번호는 섬 생성 순서라 같은 시드면 모든 PC에서 같다(EscapeSites).
    /// - 들기: 먼저 부탁한 한 사람만 든다. 내려놓기·붓기: 들고 있는 사람만 할 수 있다. 붓기는 방장이 받은 순서대로 정한다(처음 준 통).
    /// - 남이 든 통은 그 사람 아바타의 오른손에 매달아 보인다.
    /// - 든 채로 나가면 방장이 그 사람이 마지막으로 있던 자리에 내려놓는다.
    /// - 떠나기(12-10 엔딩): 방장만 고르고 결과를 모두에게 알린다. 성공이면 각자 방에서 나와 로비로 간다.
    /// 저장은 하지 않는다(12-09 결정).
    /// </summary>
    // 남의 손에 통을 매다는 일은 아바타 자세를 다 만든 뒤(모든 LateUpdate 뒤)에 한다.
    [DefaultExecutionOrder(32000)]
    public sealed class LocalEscapeSync : MonoBehaviour, IEscapeFuelNet
    {
        private const byte PickUp = 0, PutDown = 1, Pour = 2;
        private const float OrphanCheckInterval = 1f;
        // 탈출 성공 뒤 방장은 참가자들이 먼저 나가도록 조금 기다렸다 방을 닫는다("방장이 방을 닫았어요" 안내가 뜨지 않게).
        private const float HostLeaveDelay = 1.5f;

        public static LocalEscapeSync Instance { get; private set; }

        // 스냅샷에서 "처음 자리에 그대로 있는 통" 표시(실제 자리 번호는 0 이상, 아무도 안 들면 -1).
        private const int HomeSlot = -2;

        // 남의 아바타 손(자리 번호 → 아바타·오른손).
        private readonly Dictionary<int, NetworkSurvivor> _avatars = new Dictionary<int, NetworkSurvivor>();
        private readonly Dictionary<NetworkSurvivor, Animator> _animators = new Dictionary<NetworkSurvivor, Animator>();
        private readonly Dictionary<NetworkSurvivor, float> _nextHandFind = new Dictionary<NetworkSurvivor, float>();
        // 방장만 씀: 자리별 마지막 위치(든 채로 나간 사람의 통을 내려놓을 곳).
        private readonly Dictionary<int, Vector3> _lastSeen = new Dictionary<int, Vector3>();
        private readonly HashSet<int> _present = new HashSet<int>();
        private float _nextOrphanCheck;

        private void Awake()
        {
            Instance = this;
            EscapeFuel.LocalSlot = LocalSession.Slot;
            EscapeFuel.Net = this;
            EscapeFuel.Restored += OnRestored;
        }

        private void OnDestroy()
        {
            EscapeFuel.Restored -= OnRestored;
            if (ReferenceEquals(EscapeFuel.Net, this)) EscapeFuel.Net = null;
            EscapeFuel.LocalSlot = 0;
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!NetworkServer.active) return;
            foreach (var avatar in NetworkSurvivor.All)
                if (avatar != null) _lastSeen[avatar.Slot] = avatar.transform.position;
            if (Time.unscaledTime >= _nextOrphanCheck)
            {
                _nextOrphanCheck = Time.unscaledTime + OrphanCheckInterval;
                DropOrphans();
            }
        }

        private void LateUpdate()
        {
            // 남이 든 통을 그 사람 손에 매단다(아바타 애니메이션 뒤).
            foreach (var can in FuelCan.All)
            {
                if (can == null || can.State != FuelCanState.Carried || can.CarrierSlot == EscapeFuel.LocalSlot) continue;
                var avatar = FindAvatar(can.CarrierSlot);
                if (avatar == null) continue;
                can.HoldAt(AnimatorOf(avatar), avatar.transform);
            }
        }

        private NetworkSurvivor FindAvatar(int slot)
        {
            if (_avatars.TryGetValue(slot, out var cached) && cached != null) return cached;
            foreach (var avatar in NetworkSurvivor.All)
            {
                if (avatar == null || avatar.Slot != slot || avatar.isLocalPlayer) continue;
                _avatars[slot] = avatar;
                return avatar;
            }
            return null;
        }

        // 아바타 모델은 접속 뒤에 만들어지므로 못 찾았으면 가끔 다시 찾는다.
        private Animator AnimatorOf(NetworkSurvivor avatar)
        {
            if (_animators.TryGetValue(avatar, out var animator) && animator != null) return animator;
            if (_nextHandFind.TryGetValue(avatar, out float next) && Time.time < next) return null;
            _nextHandFind[avatar] = Time.time + 1f;
            animator = avatar.GetComponentInChildren<Animator>();
            _animators[avatar] = animator;
            return animator;
        }

        // ---- IEscapeFuelNet: 내 부탁 → 방장 ----

        public void RequestPickUp(int index) => Send(new Msg.FuelCanRequest { Index = index, Action = PickUp });
        public void RequestPutDown(int index, Vector3 ground, float yaw, long deckId) =>
            Send(new Msg.FuelCanRequest { Index = index, Action = PutDown, Ground = ground, Yaw = yaw, Deck = deckId });
        public void RequestPour(int index) => Send(new Msg.FuelCanRequest { Index = index, Action = Pour });

        public bool IsHost => NetworkServer.active;

        public void BroadcastDepart(bool success)
        {
            if (!NetworkServer.active) return;
            NetworkServer.SendToReady(new Msg.EscapeDeparted { Success = success });
        }

        public void LeaveToLobby()
        {
            var manager = LocalNetworkManager.Instance;
            if (manager == null) return;
            if (NetworkServer.active)
            {
                NetworkServer.SendToReady(new Msg.EscapeClosing());
                manager.StartCoroutine(LeaveLater(manager));
            }
            else manager.Leave();
        }

        private static System.Collections.IEnumerator LeaveLater(LocalNetworkManager manager)
        {
            yield return new WaitForSecondsRealtime(HostLeaveDelay);
            if (manager != null) manager.Leave();
        }

        private static void Send(Msg.FuelCanRequest request)
        {
            if (NetworkClient.isConnected) NetworkClient.Send(request);
        }

        // ---- 방장 ----

        // 든 사람이 방에 없으면 마지막 자리에 내려놓는다.
        private void DropOrphans()
        {
            _present.Clear();
            foreach (var avatar in NetworkSurvivor.All)
                if (avatar != null) _present.Add(avatar.Slot);
            foreach (var can in FuelCan.All)
            {
                if (can == null || can.State != FuelCanState.Carried || _present.Contains(can.CarrierSlot)) continue;
                var at = _lastSeen.TryGetValue(can.CarrierSlot, out var p) ? p : can.Bottom;
                EscapeFuel.ApplyRest(can.Index, EscapeFuel.Settle(at), can.transform.eulerAngles.y);
                Broadcast(can, 0f);
            }
        }

        private static void Broadcast(FuelCan can, float yaw) => NetworkServer.SendToReady(UpdateOf(can, yaw));

        private static void Resend(NetworkConnectionToClient conn, FuelCan can)
        {
            // 방장 자신은 늘 방장 상태를 보고 있다.
            if (!(conn is LocalConnectionToClient)) conn.Send(UpdateOf(can, can.transform.eulerAngles.y));
        }

        private static void DenyFar(NetworkConnectionToClient conn) => LocalWorldSync.Deny(conn, Msg.DenyReason.FuelTooFar);

        private static Msg.FuelCanUpdate UpdateOf(FuelCan can, float yaw)
        {
            return new Msg.FuelCanUpdate
            {
                Index = can.Index,
                State = (byte)can.State,
                Slot = can.CarrierSlot,
                Ground = GroundOf(can),
                Yaw = can.State == FuelCanState.Resting ? YawOf(can) : yaw,
                Deck = DeckOf(can),
            };
        }

        // 뗏목에 실린 통은 뗏목 기준 자리로 보낸다(뗏목은 PC마다 조금 늦게 따라가므로).
        private static long DeckOf(FuelCan can) => can.State == FuelCanState.Resting && can.Deck != null ? can.Deck.DeckId : 0;

        private static Vector3 GroundOf(FuelCan can) => DeckOf(can) != 0 ? can.Deck.Deck.InverseTransformPoint(can.Bottom) : can.Bottom;

        private static float YawOf(FuelCan can) => can.transform.eulerAngles.y - (DeckOf(can) != 0 ? can.Deck.Deck.eulerAngles.y : 0f);

        /// <summary>방장: 막 들어온 참가자에게 옮겨진 통과 처음 준 통을 보낸다.</summary>
        public void SendSnapshot(NetworkConnectionToClient conn) => conn.Send(Snapshot(false));

        // 방장: 저장본으로 되살렸다(아침 되감기 등). 이미 들어온 사람도 모든 통을 다시 맞춘다(처음 자리로 돌아간 통 포함).
        private void OnRestored()
        {
            if (NetworkServer.active) NetworkServer.SendToReady(Snapshot(true));
        }

        private static Msg.FuelSnapshot Snapshot(bool all)
        {
            var indices = new List<int>();
            var states = new List<byte>();
            var slots = new List<int>();
            var grounds = new List<Vector3>();
            var yaws = new List<float>();
            var decks = new List<long>();
            foreach (var can in FuelCan.All)
            {
                if (can == null || (!all && !can.Moved)) continue;
                indices.Add(can.Index);
                states.Add((byte)can.State);
                // 옮겨진 적 없는 통은 자리 대신 HomeSlot을 보내 받는 쪽도 처음 자리·모양 그대로 둔다.
                slots.Add(can.Moved ? can.CarrierSlot : HomeSlot);
                grounds.Add(GroundOf(can));
                yaws.Add(YawOf(can));
                decks.Add(DeckOf(can));
            }
            return new Msg.FuelSnapshot
            {
                Indices = indices.ToArray(), States = states.ToArray(), Slots = slots.ToArray(),
                Grounds = grounds.ToArray(), Yaws = yaws.ToArray(), Decks = decks.ToArray(), First = EscapeFuel.FirstCan,
            };
        }

        // ================= 메시지 처리기 =================

        public static void RegisterServerHandlers()
        {
            NetworkServer.ReplaceHandler<Msg.FuelCanRequest>(OnServerRequest);
        }

        public static void RegisterClientHandlers()
        {
            NetworkClient.ReplaceHandler<Msg.FuelCanUpdate>(OnUpdate);
            NetworkClient.ReplaceHandler<Msg.FuelSnapshot>(OnSnapshot);
            NetworkClient.ReplaceHandler<Msg.EscapeDeparted>(OnDeparted);
            NetworkClient.ReplaceHandler<Msg.EscapeClosing>(OnClosing);
        }

        // 방장은 판정하면서 바로 적용하고 모두에게 보낸다(방장 화면은 OnUpdate에서 다시 적용하지 않음).
        private static void OnServerRequest(NetworkConnectionToClient conn, Msg.FuelCanRequest msg)
        {
            if (Instance == null) return;
            var can = EscapeFuel.Find(msg.Index);
            if (can == null) return;
            int slot = LocalWorldSync.SlotOf(conn);
            // 방장 판정: 들 때는 통에, 내려놓을 때는 그 자리에, 부을 때는 기장에게 손이 닿는지.
            // 멀면 거절을 알린다(부탁한 사람 화면은 방장 소식이 올 때까지 그대로라 되돌릴 것이 없음).
            // 통 상태가 서로 다르면 방장 상태를 그 사람에게 다시 보내 맞춘다.
            switch (msg.Action)
            {
                case PickUp:
                    if (can.State != FuelCanState.Resting) { Resend(conn, can); return; } // 이미 누가 듦
                    if (!HostAuthority.HostAuthorityServer.AllowFuelCan(conn, can.Bottom, "연료통 들기")) { DenyFar(conn); return; }
                    EscapeFuel.ApplyPickUp(can.Index, slot);
                    break;
                case PutDown:
                    if (can.State != FuelCanState.Carried || can.CarrierSlot != slot) { Resend(conn, can); return; }
                    var deck = ProjectCE.Core.MovingDecks.Find(msg.Deck);
                    // 방금 없어진 뗏목이면 자리를 알 수 없으므로 그 사람 발밑에 놓는다.
                    if (msg.Deck != 0 && deck == null)
                    {
                        msg.Deck = 0;
                        msg.Ground = EscapeFuel.Settle(Instance._lastSeen.TryGetValue(slot, out var seen) ? seen : can.Bottom);
                    }
                    var world = deck != null ? deck.Deck.TransformPoint(msg.Ground) : msg.Ground;
                    if (!HostAuthority.HostAuthorityServer.AllowFuelCan(conn, world, "연료통 내려놓기")) { DenyFar(conn); return; }
                    EscapeFuel.ApplyRest(can.Index, msg.Ground, msg.Yaw, msg.Deck);
                    NetworkServer.SendToReady(new Msg.FuelCanUpdate
                    {
                        Index = can.Index, State = (byte)FuelCanState.Resting, Slot = -1, Ground = msg.Ground, Yaw = msg.Yaw, Deck = msg.Deck,
                    });
                    return;
                case Pour:
                    if (can.State != FuelCanState.Carried || can.CarrierSlot != slot) { Resend(conn, can); return; }
                    if (ProjectCE.Core.EscapeSites.HasCaptain && !HostAuthority.HostAuthorityServer.AllowFuelCan(conn, ProjectCE.Core.EscapeSites.CaptainPosition, "연료 붓기")) { DenyFar(conn); return; }
                    EscapeFuel.ApplyPour(can.Index, slot);
                    NetworkServer.SendToReady(new Msg.FuelCanUpdate
                    {
                        Index = can.Index, State = (byte)FuelCanState.Used, Slot = slot,
                    });
                    return;
                default:
                    return;
            }
            Broadcast(can, msg.Yaw);
        }

        private static void OnUpdate(Msg.FuelCanUpdate msg)
        {
            if (NetworkServer.active || Instance == null) return;
            switch ((FuelCanState)msg.State)
            {
                case FuelCanState.Carried:
                    EscapeFuel.ApplyPickUp(msg.Index, msg.Slot);
                    break;
                case FuelCanState.Resting:
                    EscapeFuel.ApplyRest(msg.Index, msg.Ground, msg.Yaw, msg.Deck);
                    break;
                case FuelCanState.Used:
                    EscapeFuel.ApplyPour(msg.Index, msg.Slot);
                    break;
            }
        }

        // 방장 화면은 EscapeFuel.RequestDepart에서 이미 적용했다.
        private static void OnDeparted(Msg.EscapeDeparted msg)
        {
            if (NetworkServer.active || Instance == null) return;
            EscapeFuel.ApplyDepart(msg.Success);
        }

        private static void OnClosing(Msg.EscapeClosing msg)
        {
            if (NetworkServer.active || Instance == null) return;
            EscapeEnding.LeaveNow();
        }

        private static void OnSnapshot(Msg.FuelSnapshot msg)
        {
            if (NetworkServer.active || Instance == null) return;
            EscapeFuel.ApplyFirstCan(msg.First);
            if (msg.Indices == null) return;
            for (int i = 0; i < msg.Indices.Length; i++)
            {
                var can = EscapeFuel.Find(msg.Indices[i]);
                if (can == null) continue;
                switch ((FuelCanState)msg.States[i])
                {
                    case FuelCanState.Carried:
                        EscapeFuel.ApplyPickUp(msg.Indices[i], msg.Slots[i]);
                        break;
                    case FuelCanState.Resting:
                        if (msg.Slots[i] == HomeSlot) EscapeFuel.ApplyHome(msg.Indices[i]);
                        else EscapeFuel.ApplyRest(msg.Indices[i], msg.Grounds[i], msg.Yaws[i], msg.Decks[i]);
                        break;
                    case FuelCanState.Used:
                        // 이미 쓰인 통: 기장이 다시 말하지 않게 상태만 바꾼다.
                        EscapeFuel.ApplyUsedSilently(msg.Indices[i]);
                        break;
                }
            }
        }
    }
}
