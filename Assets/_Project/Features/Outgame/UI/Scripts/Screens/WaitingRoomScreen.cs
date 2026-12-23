using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실(와이어프레임 5p): 방 이름, 참가자 n / 6, 공개/비공개 표시, 자리 6칸(SeatRow), 내가 밝힌 지도(WaitingRoomMap),
    /// 옷 고르기(WardrobePanel), 나가기, 아래 안내 문구, 오른쪽 아래 버튼(방장: 출발 / 참가자: 준비 ↔ 준비완료).
    /// 공개/비공개는 표시만 한다(방을 열 때만 정함). 출발하면 "섬으로 넘어가는 중"을 보여 준다(InGame 단계도 이 화면).
    /// </summary>
    public sealed class WaitingRoomScreen : OutgameScreen
    {
        // 준비 버튼은 나무판 그림(빌더)을 쓰므로 색은 그림에 곱하는 밝기다: 준비완료는 그대로(주황 판), 준비 전은 어둡게.
        private static readonly Color Strong = Color.white;
        private static readonly Color Weak = new Color(.8f, .8f, .8f, 1f);

        [SerializeField] private Text _title;
        [SerializeField] private Text _count;
        [SerializeField] private Text _access;
        [SerializeField] private SeatView[] _seats;
        [SerializeField] private Text _hint;
        [SerializeField] private Button _leave;
        [SerializeField] private Button _start;
        [SerializeField] private Button _ready;
        [SerializeField] private GameObject _launching;
        [SerializeField] private WaitingRoomMap _map;
        [SerializeField] private Button _wardrobeButton;
        [SerializeField] private WardrobePanel _wardrobe;

        public override OutgameStep Step => OutgameStep.WaitingRoom;

        public override bool Shows(OutgameStep step) => step == OutgameStep.WaitingRoom || step == OutgameStep.InGame;

        protected override void OnBind()
        {
            _seats = SeatRow.Fill(_seats);
            Click(_start, () => Flow.Room.StartGame());
            Click(_ready, () => Flow.Room.SetReady(!Flow.Room.IsReady));
            Click(_leave, () => Flow.Run(Flow.Room.LeaveAsync));
            if (_wardrobe != null)
            {
                _wardrobe.Bind(Flow);
                Click(_wardrobeButton, ToggleWardrobe);
            }
        }

        private void ToggleWardrobe()
        {
            if (Flow.Dock.Active)
            {
                Flow.Dock.OpenWardrobe();
            }
            else
            {
                _wardrobe.Toggle();
            }
        }

        // 선착장에서 창의 "닫기"를 누르면 다시 걷게 한다. 창은 스스로 꺼지기만 하므로 꺼진 것을 보고 알린다.
        private void Update()
        {
            if (Flow != null && Flow.Dock.Active && Flow.Dock.WardrobeOpen && (_wardrobe == null || !_wardrobe.gameObject.activeSelf))
            {
                Flow.Dock.CloseMenu();
            }
        }

        // 선착장(걸어 다니는 대기실)에서는 자리 칸을 쓰지 않고, 나머지는 메뉴(Esc)를 열었을 때만 보인다.
        private void ShowForDock(bool dock, bool menu)
        {
            foreach (var seat in _seats ?? System.Array.Empty<SeatView>())
            {
                SetActive(seat, !dock);
            }

            SetActive(_map, menu);
            SetActive(_title, menu);
            SetActive(_access != null ? _access.transform.parent.gameObject : null, menu);
            SetActive(_hint, menu);
            SetActive(_leave, menu);
            // 방 이름 뒤의 나무 간판. 씬에 따로 연결돼 있지 않아 이름으로 찾는다.
            var header = _title != null ? _title.transform.parent.Find("Header") : null;
            SetActive(header != null ? header.gameObject : null, menu);
        }

        // 다른 방에 들어왔을 때 지난번에 열어 둔 창이 남지 않게 한다.
        public override void OnShow()
        {
            if (_wardrobe != null)
            {
                _wardrobe.Open(false);
            }
        }

        public override void Refresh()
        {
            var room = Flow.Room;
            var launching = Flow.Current == OutgameStep.InGame;
            var members = room.Members;
            var dock = Flow.Dock.Active;
            var menu = !dock || (Flow.Dock.MenuOpen && !Flow.Dock.WardrobeOpen);
            ShowForDock(dock, menu);

            SetText(_title, room.RoomName);
            SetText(_count, $"참가자 {members.Count} / {room.MaxPlayers}");
            SetText(_access, room.IsPrivate ? "비공개" : "공개");
            if (_map != null)
            {
                _map.Show(room.Map);
            }

            if (_seats != null)
            {
                var me = Flow.Me?.Nickname;
                for (var i = 0; i < _seats.Length; i++)
                {
                    var seat = _seats[i];
                    if (seat == null)
                    {
                        continue;
                    }

                    if (i < members.Count)
                    {
                        seat.Set(members[i], members[i].Nickname == me);
                        if (members[i].Nickname == me && _wardrobe != null)
                        {
                            // 선착장에서는 내 캐릭터가 늘 왼쪽에 보인다(첫 자리와 같음).
                            _wardrobe.KeepClearOf(dock ? 0 : i);
                        }
                    }
                    else
                    {
                        seat.SetEmpty();
                    }
                }
            }

            // 12-22 피드백: 버튼을 보면 아는 말(출발할 수 있습니다 등)은 빼고, 기다리는 까닭이 있을 때만 적는다.
            string hint = "";
            if (members.Count == 0)
            {
                hint = "방장에게 접속하는 중…";
            }
            else if (!room.Prepared)
            {
                hint = "섬을 준비하는 중이에요. 끝나면 " + (room.IsHost || room.Late ? "출발" : "준비") + "할 수 있어요";
            }
            else if (room.GameStarted && !room.IsHost)
            {
                hint = "이미 출발한 방이에요. 출발하면 바로 합류해요.";
            }
            else if (room.IsHost && !room.CanStart)
            {
                hint = "모두 준비하면 출발할 수 있어요";
            }

            SetText(_hint, hint);

            // 방장: 출발 (모두 준비해야 누를 수 있음)
            SetActive(_start, menu && room.IsHost);
            if (_start != null)
            {
                _start.interactable = room.CanStart && !launching;
            }

            // 참가자: 준비 ↔ 준비완료
            SetActive(_ready, menu && !room.IsHost);
            if (_ready != null)
            {
                _ready.interactable = !launching && members.Count > 0 && (room.IsReady || room.Prepared);
                SetButtonText(_ready, room.Late ? "출발" : room.IsReady ? "준비완료" : "준비");
                if (_ready.image != null)
                {
                    _ready.image.color = room.IsReady ? Strong : Weak;
                }

                // 12-21: 판자 글씨는 새긴 색(씬 빌더 PlankText)을 그대로 두고 판자 밝기로만 준비 여부를 보인다.
            }

            if (_leave != null)
            {
                _leave.interactable = !launching;
            }

            RefreshWardrobe(launching, dock, menu);
            SetActive(_launching, launching);
        }

        private void RefreshWardrobe(bool launching, bool dock, bool menu)
        {
            var usable = _wardrobe != null && _wardrobe.HasOptions;
            SetActive(_wardrobeButton, usable && menu);
            if (!usable)
            {
                return;
            }

            _wardrobeButton.interactable = !launching;
            if (launching)
            {
                _wardrobe.Open(false);
            }
            else if (dock)
            {
                _wardrobe.Open(Flow.Dock.WardrobeOpen);
            }

            _wardrobe.Refresh();
        }
    }
}
