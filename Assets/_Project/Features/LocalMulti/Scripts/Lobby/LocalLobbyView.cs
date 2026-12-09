using System.Collections.Generic;
using System.Net;
using Mirror;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Msg = ProjectCE.Features.LocalMulti.LocalMultiMessages;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 로컬 멀티 로비 화면(uGUI). 첫 화면에 [방 만들기] [방 찾기], 아래에 닉네임 입력칸.
    /// - 방 만들기: 바로 방을 열고 섬 씬으로 넘어가 섬을 만든다. 방 이름은 "닉네임의 섬".
    /// - 방 찾기: 같은 공유기의 열린 방 목록(자동 갱신). 줄마다 [참가]. 안 보이면 아래 IP 직접 입력으로 참가.
    ///
    /// 화면 오브젝트는 빌더(ProjectCE > LocalMulti > Build Local Multi Scenes)가 만들고 여기 연결한다.
    /// 네트워크 일은 <see cref="LocalNetworkManager"/>에 맡기고 이 파일은 그리기와 버튼만 한다.
    /// </summary>
    public sealed class LocalLobbyView : MonoBehaviour
    {
        [Header("첫 화면")]
        [SerializeField] private GameObject _mainPanel;
        [SerializeField] private Button _createButton;
        [SerializeField] private Button _findButton;
        [SerializeField] private InputField _nicknameInput;
        [Tooltip("개발 빌드·에디터에서만 보이는 시드 입력칸. 비우면 검증된 시드 목록에서 고른다.")]
        [SerializeField] private GameObject _seedRow;
        [SerializeField] private InputField _seedInput;

        [Header("방 찾기")]
        [SerializeField] private GameObject _findPanel;
        [SerializeField] private RectTransform _roomList;
        [SerializeField] private LocalRoomRow _rowTemplate;
        [SerializeField] private Text _emptyText;
        [SerializeField] private InputField _addressInput;
        [SerializeField] private Button _addressJoinButton;
        [SerializeField] private Button _backButton;

        [Header("공통")]
        [SerializeField] private Text _messageText;
        [SerializeField] private GameObject _loadingOverlay;
        [SerializeField] private Text _loadingText;

        [Tooltip("이 시간(초) 동안 답이 없는 방은 목록에서 뺀다. 방 찾기는 3초마다 묻는다.")]
        [SerializeField, Min(3f)] private float _roomTimeout = 7f;

        private sealed class FoundRoom
        {
            public Msg.RoomInfo Info;
            public string Address;
            public float LastSeen;
        }

        private readonly Dictionary<long, FoundRoom> _rooms = new Dictionary<long, FoundRoom>();
        private readonly List<LocalRoomRow> _rows = new List<LocalRoomRow>();
        private LocalNetworkManager _network;
        private bool _searching, _listDirty, _waiting;
        private float _nextPrune;

        private void Awake()
        {
            EnsureEventSystem();
            // 섬에서 돌아오면 커서가 잠겨 있을 수 있다.
            PlayerFocus.CursorNeeded = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (_rowTemplate != null) _rowTemplate.gameObject.SetActive(false);
            _createButton.onClick.AddListener(OnCreate);
            _findButton.onClick.AddListener(() => ShowFind(true));
            _backButton.onClick.AddListener(() => ShowFind(false));
            _addressJoinButton.onClick.AddListener(OnJoinAddress);
            _nicknameInput.text = LocalSession.Nickname;
            _nicknameInput.onEndEdit.AddListener(SaveNickname);
            if (_seedRow != null) _seedRow.SetActive(Debug.isDebugBuild);
        }

        private void Start()
        {
            // 씬에 있던 NetworkManager가 아니라 살아남은 것을 쓴다(섬에서 돌아오면 씬의 것은 Mirror가 지움).
            _network = LocalNetworkManager.Instance;
            if (_network == null)
            {
                ShowMessage("LocalNetworkManager가 없습니다. 빌더로 로비 씬을 다시 만들어 주세요.");
                _createButton.interactable = _findButton.interactable = false;
                return;
            }
            _network.Discovery.RoomFound += OnRoomFound;
            ShowFind(false);
            SetLoading(null);
            ShowMessage(LocalSession.LastMessage);
            LocalSession.LastMessage = null;
        }

        private void OnDestroy()
        {
            if (_network != null && _network.Discovery != null)
            {
                _network.Discovery.RoomFound -= OnRoomFound;
                if (_searching) _network.Discovery.StopSearching();
            }
        }

        private void Update()
        {
            // 참가 시도가 끝났는데(실패) 아직 로비에 있으면 안내를 띄운다. 성공하면 섬 씬으로 넘어가 이 화면이 사라진다.
            if (_waiting && _network != null && !_network.Joining && !NetworkClient.active && !NetworkServer.active)
            {
                _waiting = false;
                SetLoading(null);
                ShowMessage(LocalSession.LastMessage ?? "방에 접속하지 못했어요.");
                LocalSession.LastMessage = null;
                if (_findPanel.activeSelf) StartSearching();
            }

            if (_searching && Time.unscaledTime >= _nextPrune)
            {
                _nextPrune = Time.unscaledTime + 1f;
                PruneRooms();
            }
            if (_listDirty) RedrawRooms();
        }

        // ---- 첫 화면 ----

        private void SaveNickname(string value)
        {
            var clean = LocalSession.CleanNickname(value);
            if (clean.Length == 0)
            {
                _nicknameInput.text = LocalSession.Nickname;
                ShowMessage("닉네임은 2~16자로 정해 주세요.");
                return;
            }
            LocalSession.Nickname = clean;
            _nicknameInput.text = clean;
        }

        private void OnCreate()
        {
            if (_waiting) return;
            SaveNickname(_nicknameInput.text);
            ulong seed = 0;
            if (_seedRow != null && _seedRow.activeSelf && !string.IsNullOrWhiteSpace(_seedInput.text) && !ulong.TryParse(_seedInput.text.Trim(), out seed))
            {
                ShowMessage("시드는 숫자로 넣어 주세요. 비우면 자동으로 골라요.");
                return;
            }
            ShowMessage(null);
            SetLoading("섬을 만드는 중…");
            LocalSession.SetLobby(0, null); // 같은 공유기 방: 참가표 없이 받는다
            if (!_network.HostRoom(LocalSession.Nickname + "의 섬", seed))
            {
                SetLoading(null);
                ShowMessage(LocalSession.LastMessage);
                LocalSession.LastMessage = null;
            }
        }

        // ---- 방 찾기 ----

        private void ShowFind(bool find)
        {
            if (find) SaveNickname(_nicknameInput.text);
            _mainPanel.SetActive(!find);
            _findPanel.SetActive(find);
            ShowMessage(null);
            if (find) StartSearching();
            else StopSearching();
        }

        private void StartSearching()
        {
            _rooms.Clear();
            _listDirty = true;
            _searching = true;
            _network.Discovery.StartSearching();
        }

        private void StopSearching()
        {
            if (!_searching) return;
            _searching = false;
            _network.Discovery.StopSearching();
        }

        private void OnRoomFound(Msg.RoomInfo info, IPEndPoint endpoint)
        {
            if (!_searching || info.ServerId == 0) return;
            // 같은 방이 여러 네트워크 어댑터·127.0.0.1로 두 번 답할 수 있어 ServerId로 묶는다. 다른 PC 주소를 127.0.0.1보다 우선하지 않고 처음 주소를 쓴다.
            if (!_rooms.TryGetValue(info.ServerId, out var room))
            {
                room = new FoundRoom { Address = endpoint.Address.ToString() };
                _rooms[info.ServerId] = room;
            }
            room.Info = info;
            room.LastSeen = Time.unscaledTime;
            _listDirty = true;
        }

        private void PruneRooms()
        {
            var stale = new List<long>();
            foreach (var pair in _rooms)
                if (Time.unscaledTime - pair.Value.LastSeen > _roomTimeout) stale.Add(pair.Key);
            foreach (var id in stale) _rooms.Remove(id);
            if (stale.Count > 0) _listDirty = true;
        }

        private void RedrawRooms()
        {
            _listDirty = false;
            int index = 0;
            foreach (var room in _rooms.Values)
            {
                if (index >= _rows.Count)
                {
                    var row = Instantiate(_rowTemplate, _roomList);
                    _rows.Add(row);
                }
                var r = _rows[index++];
                r.gameObject.SetActive(true);
                var info = room.Info;
                string address = room.Address;
                ushort port = info.Port;
                r.Show(string.IsNullOrEmpty(info.RoomName) ? "이름 없는 섬" : info.RoomName,
                    "방장 " + info.HostNickname + "  ·  " + info.Players + "/" + info.MaxPlayers + "명  ·  진행 중",
                    () => Join(address, port));
                r.SetInteractable(!_waiting);
            }
            for (int i = index; i < _rows.Count; i++) _rows[i].gameObject.SetActive(false);
            if (_emptyText != null) _emptyText.gameObject.SetActive(_rooms.Count == 0);
        }

        private void OnJoinAddress()
        {
            var text = (_addressInput.text ?? "").Trim();
            if (text.Length == 0)
            {
                ShowMessage("방장 PC의 IP를 넣어 주세요. 예: 192.168.0.12");
                return;
            }
            ushort port = LocalSession.GamePort;
            int colon = text.LastIndexOf(':');
            if (colon > 0 && ushort.TryParse(text.Substring(colon + 1), out var typed))
            {
                port = typed;
                text = text.Substring(0, colon);
            }
            Join(text, port);
        }

        private void Join(string address, ushort port)
        {
            if (_waiting) return;
            StopSearching();
            ShowMessage(null);
            SetLoading("접속하는 중…");
            _waiting = true;
            _listDirty = true;
            LocalSession.SetLobby(0, null);
            _network.JoinRoom(address, port);
        }

        // ---- 공통 ----

        private void SetLoading(string text)
        {
            if (_loadingOverlay != null) _loadingOverlay.SetActive(!string.IsNullOrEmpty(text));
            if (_loadingText != null) _loadingText.text = text ?? "";
        }

        private void ShowMessage(string text)
        {
            if (_messageText == null) return;
            _messageText.text = text ?? "";
            _messageText.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        // uGUI 버튼을 누르려면 EventSystem이 있어야 한다. 이 프로젝트는 새 Input System을 쓰므로 그 입력 모듈을 붙인다.
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<InputSystemUIInputModule>();
        }
    }
}
