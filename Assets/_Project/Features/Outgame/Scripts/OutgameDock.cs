using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Shared.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실에 들어가면 선착장 씬을 겹쳐 열고, 나오면 닫는다. 선착장이 방 명단·준비·출발·옷을 쓰게 이어 준다(<see cref="IDockRoom"/>).
    ///
    /// 씬을 갈아 끼우지 않고 겹쳐 여는 이유: 방 접속과 섬 미리 계산(IslandMapPreviewPainter)이 아웃게임 씬에 있어서,
    /// 이 씬이 살아 있어야 선착장을 걸어 다니는 동안에도 섬 준비가 이어진다. 가려진 타이틀 배경과 카메라만 꺼 둔다.
    /// 게임을 켜면(로그인 화면부터) 미리 불러와 꺼 둔 채로 숨겨 두고, 방에 들어가는 순간 켠다. 그래서 들어갈 때 기다리지 않는다.
    /// 켜 둔 채 카메라 밖에 두지 않는 이유: 보이지 않아도 바다·나무·조명·카메라가 계속 돌아 타이틀이 느려진다.
    /// 씬 목록에 선착장이 없는 빌드에서는 예전 대기실 화면을 그대로 쓴다.
    /// </summary>
    public sealed class OutgameDock : MonoBehaviour, IDockRoom
    {
        // 방장에게 접속이 늦어지면 나갈 수 있게 버튼을 보이기까지(초).
        private const float LeaveButtonAfter = 3f;
        // 미리 불러와 두었으면 몇 프레임 만에 열린다. 글자가 번쩍이지 않게 이만큼 지난 뒤에만 보인다(초).
        private const float CoverTextAfter = .4f;

        private OutgameFlow _flow;
        private OutgameCameraRig _rig;
        private LobbyCharacters _characters;
        private Camera _plainCamera;
        private AsyncOperation _loading, _unloading;
        private Scene _scene;
        // _visible: 불러온 선착장을 켰는지. 미리 불러와 숨겨 둔 동안은 false.
        private bool _available, _open, _visible, _menu, _wardrobe;
        private float _openedAt, _shownAt;
        private bool _warmed, _timed;
        private IReadOnlyList<DockPerson> _people = Array.Empty<DockPerson>();
        // 액자에 걸 내 지도. _map이 바뀌었을 때만 다시 그린다.
        private WaitingMap _map;
        private Texture2D _mapPicture;
        private bool _mapDrawing;
        // 늦게 와서 방장과 이어지지 않았을 때 혼자 쓰는 공동 상태.
        private DockSoloTeam _solo;

        /// <summary>선착장을 대기실로 쓰는 중(여는 중 포함). false면 예전 대기실 화면을 쓴다.</summary>
        public bool Active => _open;

        /// <summary>출발 장면을 보여 줄 수 있는지(선착장이 화면에 나와 있음).</summary>
        internal bool CanDepart => _open && _visible;

        public bool Departing => _flow.Departing;

        public bool FirstTrip { get; private set; }

        private string TripKey => "dock.left." + _flow.Me?.AccountId;

        /// <summary>걷지 않고 화면 버튼을 쓰는 중. 섬으로 넘어가는 동안도 여기 든다.</summary>
        public bool MenuOpen => _menu || _wardrobe || _flow.Current != OutgameStep.WaitingRoom;

        public bool WardrobeOpen => _wardrobe;

        public bool PauseOpen => _menu && _flow.Current == OutgameStep.WaitingRoom;

        public string Info
        {
            get
            {
                var room = _flow.Room;
                return $"{room.RoomName}\n참가자 {room.Members.Count} / {room.MaxPlayers} · {(room.IsPrivate ? "비공개" : "공개")}";
            }
        }

        public IReadOnlyList<DockPerson> People => _people;

        internal void Bind(OutgameFlow flow)
        {
            _flow = flow;
            _rig = FindFirstObjectByType<OutgameCameraRig>();
            _characters = GetComponent<LobbyCharacters>();
            if (_rig == null) _plainCamera = Camera.main;
            _available = Application.CanStreamedLevelBeLoaded(DockLobby.SceneName);
            flow.Changed += OnFlowChanged;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (_flow != null) _flow.Changed -= OnFlowChanged;
            if (ReferenceEquals(DockLobby.Room, this)) DockLobby.Room = null;
            ClearMap();
        }

        private void OnFlowChanged()
        {
            // 대기실에서 출발한 InGame은 섬이 열릴 때까지 둔다.
            bool want = _flow.Current == OutgameStep.WaitingRoom || (_open && _flow.Current == OutgameStep.InGame);
            if (want && !_open && _available) Open();
            else if (!want && _open) Close();
            if (!_open) return;
            if (FirstTrip && _flow.Current == OutgameStep.InGame)
            {
                FirstTrip = false;
                PlayerPrefs.SetInt(TripKey, 1);
                PlayerPrefs.Save();
            }

            RefreshPeople();
            RefreshMap();
        }

        private void Open()
        {
            _open = true;
            FirstTrip = PlayerPrefs.GetInt(TripKey, 0) == 0;
            _menu = _wardrobe = false;
            _openedAt = Time.realtimeSinceStartup;
            _timed = false;
            _people = Array.Empty<DockPerson>();
            Team = DockTeamView.Unknown;
            _solo = new DockSoloTeam();
            DockLobby.Room = this;
            ShowOutgame(false);
            if (_scene.isLoaded) Reveal();
        }

        private void Close()
        {
            _open = _menu = _wardrobe = false;
            _people = Array.Empty<DockPerson>();
            DockLobby.Room = null;
            ClearMap();
            // 숨기지 않고 닫는다. 걸어 다니던 상태가 남지 않게 깨끗한 것을 다시 불러와 숨겨 둔다(TickScene).
            if (_scene.isLoaded) Unload();
            ShowOutgame(true);
        }

        private void ShowOutgame(bool on)
        {
            if (_rig != null) _rig.Show(on);
            else if (_plainCamera != null) _plainCamera.gameObject.SetActive(on);
            if (_characters != null) _characters.enabled = on;
        }

        private void Update()
        {
            TickScene();
            RefreshTeam();
            if (_timed || !_open || !Ready) return;
            // 느리다고 할 때 씬 때문인지 접속 때문인지 로그로 가린다.
            _timed = true;
            float now = Time.realtimeSinceStartup;
            Debug.Log($"[Outgame] 선착장 열기 {now - _openedAt:0.00}초 (씬 {_shownAt - _openedAt:0.00}초, 방장 명단까지 {now - _shownAt:0.00}초)");
        }

        // 부르는 중에 들어가거나 나가고, 닫는 중에 다시 들어와도 앞의 일이 끝난 뒤에 이어서 한다.
        private void TickScene()
        {
            if (_unloading != null)
            {
                if (!_unloading.isDone) return;
                _unloading = null;
            }

            if (_loading != null)
            {
                // 다 불러오기 전에 방에 들어갔으면 화면이 덜 부드러워도 되니 서둘러 불러온다.
                if (_open) Application.backgroundLoadingPriority = ThreadPriority.High;
                if (!_loading.isDone) return;
                _loading = null;
                Application.backgroundLoadingPriority = ThreadPriority.BelowNormal;
            }

            // 섬으로 넘어갈 때는 다음 씬이 모두 치운다.
            if (!_available || _flow.Current == OutgameStep.InGame) return;
            if (!_scene.isLoaded)
            {
                _loading = SceneManager.LoadSceneAsync(DockLobby.SceneName, LoadSceneMode.Additive);
                return;
            }

            // 씬을 붙이는 프레임과 겹치지 않게 그다음에 한다. 이미 들어갔으면 선착장이 직접 만든다.
            if (_warmed) return;
            _warmed = true;
            if (!_open) DockLobby.Warm?.Invoke();
        }

        // 다 불러온 그 프레임에, 화면에 그려지고 Start가 불리기 전에 온다.
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (mode != LoadSceneMode.Additive || scene.name != DockLobby.SceneName) return;
            _scene = scene;
            _visible = false;
            if (_open)
            {
                Reveal();
                return;
            }

            ShowDock(false);
            // 선착장이 잠깐 켜지며 바꾼 하늘·안개를 타이틀 것으로 되돌리려고 배경을 껐다 켠다.
            ShowOutgame(false);
            ShowOutgame(true);
        }

        private void Reveal()
        {
            // 하늘·안개·주변광은 활성 씬의 설정을 쓴다. 켜기 전에 바꿔야 선착장이 제 씬에 적용한다.
            SceneManager.SetActiveScene(_scene);
            ShowDock(true);
            _visible = true;
            _shownAt = Time.realtimeSinceStartup;
        }

        private void ShowDock(bool on)
        {
            foreach (var root in _scene.GetRootGameObjects()) root.SetActive(on);
        }

        private void Unload()
        {
            // 닫히는 데 몇 프레임 걸려서, 그동안 카메라와 소리가 겹치지 않게 먼저 끈다.
            ShowDock(false);
            _visible = false;
            SceneManager.SetActiveScene(gameObject.scene);
            _unloading = SceneManager.UnloadSceneAsync(_scene);
            _scene = default;
        }

        // 씬이 열렸고 방장이 준 명단에 내가 있다.
        private bool Ready
        {
            get
            {
                if (!_visible) return false;
                foreach (var person in _people)
                    if (person.IsMe) return true;
                return false;
            }
        }

        private void RefreshPeople()
        {
            var members = _flow.Room.Members;
            int me = _flow.Room.MyId;
            var people = new DockPerson[members.Count];
            bool same = people.Length == _people.Count;
            for (int i = 0; i < people.Length; i++)
            {
                var m = members[i];
                bool mine = m.Id == me;
                // 내 옷은 방장을 거쳐 돌아오기를 기다리지 않고 고른 즉시 보인다.
                var p = new DockPerson(m.Id, string.IsNullOrEmpty(m.Nickname) && mine ? "나" : m.Nickname, mine, m.IsHost, m.Ready, mine ? _flow.Wardrobe.Look : m.Look);
                people[i] = p;
                if (!same) continue;
                var old = _people[i];
                same = old.Id == p.Id && old.IsMe == p.IsMe && old.Ready == p.Ready && old.Nickname == p.Nickname && old.Look.Equals(p.Look);
            }

            if (!same) _people = people;
        }

        // 섬으로 넘어가며 대기실 연결을 닫으면 공동 상태도 비워진다. 산 것이 사라지지 않게, 출발 장면까지 받은 마지막 것을 지킨다.
        private void RefreshTeam()
        {
            if (!_open || (_flow.Current != OutgameStep.WaitingRoom && !_flow.Departing)) return;
            Team = _flow.Room.Late ? _solo.View : _flow.Network.Team;
        }

        private async void RefreshMap()
        {
            var map = _flow.Room.Map;
            if (ReferenceEquals(map, _map)) return;
            ClearMap();
            _map = map;
            if (!WaitingMapPicture.CanPaint(map)) return;
            _mapDrawing = true;
            try
            {
                var (pixels, size) = await WaitingMapPicture.PaintAsync(map);
                // 기다리는 동안 방을 나갔거나 다른 지도로 바뀌었으면 버린다.
                if (this != null && ReferenceEquals(map, _map) && pixels != null) _mapPicture = WaitingMapPicture.ToTexture(pixels, size);
            }
            catch (Exception e)
            {
                // 지도는 꾸밈이라 실패해도 대기실은 그대로 쓴다.
                Debug.LogException(e);
            }

            if (ReferenceEquals(map, _map)) _mapDrawing = false;
        }

        private void ClearMap()
        {
            if (_mapPicture != null) Destroy(_mapPicture);
            _mapPicture = null;
            _map = null;
            _mapDrawing = false;
        }

        // ---------------- 선착장이 부르는 것 ----------------

        public Texture MapPicture => _mapPicture;

        public bool MapNew => _map != null && _map.State == WaitingMap.Kind.New;

        public bool MapLoading => _mapDrawing || (_map != null && _map.State == WaitingMap.Kind.Loading);

        public float Prep(DockPerson person)
        {
            if (person.IsMe) return _flow.Room.PrepProgress;
            return _flow.Network.TryGetPose(person.Id, out _, out float prep) ? prep : 0f;
        }

        public bool TryGetPose(int id, out DockPose pose) => _flow.Network.TryGetPose(id, out pose, out _);

        public void SendPose(DockPose pose) => _flow.Network.SendPose(pose, _flow.Room.PrepProgress);

        public DockTeamView Team { get; private set; } = DockTeamView.Unknown;

        public void AskTeam(DockAsk what, int number, LadderAnchor at)
        {
            if (_flow.Room.Late) _solo.Ask(what, number, at);
            else _flow.Network.AskTeam(what, number, at);
        }

        public bool Late => _flow.Room.Late;

        public string BoardLabel
        {
            get
            {
                var room = _flow.Room;
                if (!room.Prepared) return $"섬 준비 중 {Mathf.FloorToInt(room.PrepProgress * 100f)}%";
                if (room.Late) return "섬으로 출발";
                if (!room.IsHost) return room.IsReady ? "준비 취소" : "준비";
                return room.CanStart ? "출발" : "모두 준비하면 출발할 수 있어요";
            }
        }

        public void UseBoard()
        {
            if (_flow.Current != OutgameStep.WaitingRoom) return;
            // 아직 할 수 없으면 두 함수가 알아서 무시한다.
            if (_flow.Room.IsHost) _flow.Room.StartGame();
            else _flow.Room.SetReady(!_flow.Room.IsReady);
        }

        public void OpenWardrobe()
        {
            _menu = false;
            _wardrobe = true;
            _flow.NotifyChanged();
        }

        public void OpenMenu()
        {
            if (!_open || _flow.Current != OutgameStep.WaitingRoom || !Ready) return;
            _wardrobe = false;
            _menu = true;
            _flow.NotifyChanged();
        }

        public void Leave() => _flow.Run(_flow.Room.LeaveAsync);

        public void Quit() => _flow.Quit();

        public void CloseMenu()
        {
            if (!_menu && !_wardrobe) return;
            _menu = _wardrobe = false;
            _flow.NotifyChanged();
        }

        // 선착장이 열릴 때까지 화면을 가린다(예전 대기실이나 빈 화면이 스쳐 보이지 않게).
        private void OnGUI()
        {
            if (!_open || Ready || GameUi.Covered || _flow.Current != OutgameStep.WaitingRoom) return;
            float s = GameUi.Scale;
            if (Event.current.type == EventType.Repaint)
            {
                GameUi.Solid(new Rect(0f, 0f, Screen.width, Screen.height), new Color(.05f, .035f, .025f));
                if (Time.realtimeSinceStartup - _openedAt > CoverTextAfter)
                    GameUi.Text(new Rect(0f, Screen.height * .45f, Screen.width, 40f * s), _visible ? "방장에게 접속하는 중…" : "선착장으로 가는 중…", 20, GameUi.Paper, TextAnchor.MiddleCenter, true);
            }

            if (Time.realtimeSinceStartup - _openedAt > LeaveButtonAfter && !_flow.Busy
                && GameUi.Button(new Rect(Screen.width * .5f - 60f * s, Screen.height * .6f, 120f * s, 36f * s), "나가기"))
            {
                _flow.Run(_flow.Room.LeaveAsync);
            }
        }
    }
}
