using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Mirror;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 판정 메시지 처리기를 네트워크가 켜질 때마다 등록한다.
    ///
    /// 왜 이렇게: Mirror는 서버·클라이언트를 끌 때 처리기를 모두 지우고, 등록 안 된 메시지를 받으면 접속을 끊는다.
    /// NetworkManager(팀장님 LocalNetworkManager)를 고치지 않으려고, 매 프레임 켜짐을 보고 켜진 첫 프레임에 등록한다.
    /// 참가자는 접속·인증에 여러 프레임이 걸리므로 방장 등록이 먼저 끝난다.
    /// </summary>
    public sealed class HostAuthorityNetwork : MonoBehaviour
    {
        // 나간 참가자 정리와 가방 규칙 찾기 간격(초). 매 프레임 할 필요 없는 일.
        private const float HousekeepInterval = 1f;

        private static HostAuthorityNetwork _instance;
        private bool _serverUp;
        private bool _clientUp;
        private float _housekeepAt;
        private readonly List<int> _gone = new List<int>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Create()
        {
            if (_instance != null) return;
            var go = new GameObject(nameof(HostAuthorityNetwork)) { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<HostAuthorityNetwork>();
        }

        // 도메인 리로드를 끈 에디터에서도 이전 플레이 상태가 남지 않게.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
            HostPlayers.Clear();
            HostVitalsServer.Clear();
            HostAuthorityClient.Detach();
            HostAuthorityClient.OnStopped();
        }

        private void Update()
        {
            // 껐다 켠 것을 못 본 경우(같은 프레임 사이에 끄고 다시 켬. 예: 아웃게임 대기실 → 섬 방)도 잡는다.
            // Mirror가 끌 때 처리기를 지웠으므로, 내 처리기가 없어졌으면 다시 켜진 것으로 본다.
            if (_serverUp && NetworkServer.active && !HasHandler(ServerHandlers, BagReportId))
            {
                HostPlayers.Clear();
                HostVitalsServer.Clear();
                PlayerSaveSection.Forget();
                HostAuthorityServer.ClearPositions();
                HostAuthorityServer.Register();
            }
            if (_clientUp && NetworkClient.active && !HasHandler(ClientHandlers, DropResultId))
            {
                HostAuthorityClient.OnStopped();
                HostAuthorityClient.EnsureRegistered();
            }

            if (NetworkServer.active != _serverUp)
            {
                _serverUp = NetworkServer.active;
                HostAuthorityServer.ClearPositions();
                HostVitalsServer.Clear();
                if (_serverUp)
                {
                    PlayerSaveSection.Forget();
                    HostAuthorityServer.Register();
                }
                else
                {
                    // 방을 닫아도 종료 저장이 뒤따를 수 있으니, 있던 사람들의 마지막 상태를 남겨 둔다.
                    foreach (var player in HostPlayers.All) PlayerSaveSection.Keep(player);
                    HostPlayers.Clear();
                }
            }
            if (NetworkClient.active != _clientUp)
            {
                _clientUp = NetworkClient.active;
                if (_clientUp) HostAuthorityClient.EnsureRegistered();
                else HostAuthorityClient.OnStopped();
            }

            if ((_serverUp || _clientUp) && Time.unscaledTime >= _housekeepAt)
            {
                _housekeepAt = Time.unscaledTime + HousekeepInterval;
                if (_serverUp)
                {
                    FindBagRules();
                    HostVitalsServer.FindRules();
                    DropLeftPlayers();
                }
                if (NetworkClient.isConnected) AttachLocalBag();
            }
            if (_serverUp) HostAuthorityServer.TickPositions(Time.unscaledDeltaTime);
            HostAuthorityClient.Tick();
        }

        // Mirror의 처리기 목록(internal). 못 읽으면(Mirror 버전이 바뀜) null이고, 그때는 켜짐·꺼짐 변화로만 등록한다.
        private static readonly FieldInfo ServerHandlers = typeof(NetworkServer).GetField("handlers", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo ClientHandlers = typeof(NetworkClient).GetField("handlers", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // 매 프레임 확인하므로 메시지 번호를 미리 상자에 담아 둔다(할당 없음).
        private static readonly object BagReportId = NetworkMessageId<HostAuthorityMessages.BagReport>.Id;
        private static readonly object DropResultId = NetworkMessageId<HostAuthorityMessages.DropResult>.Id;

        private static bool HasHandler(FieldInfo field, object id) =>
            field == null || !(field.GetValue(null) is IDictionary handlers) || handlers.Contains(id);

        // 접속 중 섬이 열리면 내 가방을 붙인다. 섬에서 가방(PlayerInventory)은 내 생존자에게만 있다.
        // 혼자 플레이(접속 안 함)에는 붙이지 않아 원래대로 직접 버린다.
        private static void AttachLocalBag()
        {
            if (HostAuthorityClient.Bag != null) return;
            var bag = FindFirstObjectByType<PlayerInventory>();
            if (bag != null) HostAuthorityClient.Attach(bag);
        }

        // 가방 칸 수·쌓이는 개수는 방장 PC의 가방 설정을 따른다(같은 빌드라 모두 같음). 섬 씬이 열려야 가방이 있다.
        private static void FindBagRules()
        {
            if (HostPlayers.SlotCount > 0) return;
            var bag = FindFirstObjectByType<PlayerInventory>();
            if (bag == null) return;
            HostPlayers.SlotCount = bag.SlotCount;
            HostPlayers.StackFor = bag.StackFor;
        }

        // 나간 사람은 마지막 상태를 섬 저장본용으로 남기고(PlayerSaveSection.Keep) 사본을 지운다. 다시 들어오면 되돌려 준다.
        private void DropLeftPlayers()
        {
            _gone.Clear();
            foreach (var player in HostPlayers.All)
            {
                if (NetworkServer.connections.ContainsKey(player.ConnectionId)) continue;
                PlayerSaveSection.Keep(player);
                _gone.Add(player.ConnectionId);
            }
            foreach (int id in _gone) HostPlayers.Remove(id);
        }
    }
}
