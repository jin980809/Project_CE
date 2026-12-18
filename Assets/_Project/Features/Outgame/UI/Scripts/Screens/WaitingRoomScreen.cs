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
        // 원래 아웃게임 색: 준비완료는 강조(금색), 준비 전은 보통 버튼
        private static readonly Color Strong = new Color(.93f, .76f, .42f, 1f);
        private static readonly Color StrongText = new Color(.12f, .09f, .04f, 1f);
        private static readonly Color Weak = new Color(.15f, .2f, .19f, 1f);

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
                Click(_wardrobeButton, _wardrobe.Toggle);
            }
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
                        seat.Set(members[i], members[i].Nickname == me, i + 1);
                        if (members[i].Nickname == me && _wardrobe != null)
                        {
                            _wardrobe.KeepClearOf(i);
                        }
                    }
                    else
                    {
                        seat.SetEmpty(i + 1);
                    }
                }
            }

            string hint;
            if (members.Count == 0)
            {
                hint = "방장에게 접속하는 중…";
            }
            else if (room.GameStarted && !room.IsHost)
            {
                hint = "이미 출발한 방이에요. 준비하면 바로 합류해요.";
            }
            else if (room.IsHost)
            {
                hint = room.CanStart ? "출발할 수 있습니다" : "전원이 준비해야 출발할 수 있습니다";
            }
            else
            {
                hint = room.IsReady ? "방장이 출발하기를 기다려요" : "준비를 누르면 방장이 출발할 수 있어요";
            }

            SetText(_hint, hint);

            // 방장: 출발 (모두 준비해야 누를 수 있음)
            SetActive(_start, room.IsHost);
            if (_start != null)
            {
                _start.interactable = room.CanStart && !launching;
            }

            // 참가자: 준비 ↔ 준비완료
            SetActive(_ready, !room.IsHost);
            if (_ready != null)
            {
                _ready.interactable = !launching && members.Count > 0;
                SetButtonText(_ready, room.IsReady ? "준비완료" : "준비");
                if (_ready.image != null)
                {
                    _ready.image.color = room.IsReady ? Strong : Weak;
                }

                var label = _ready.GetComponentInChildren<Text>(true);
                if (label != null)
                {
                    label.color = room.IsReady ? StrongText : Color.white;
                }
            }

            if (_leave != null)
            {
                _leave.interactable = !launching;
            }

            RefreshWardrobe(launching);
            SetActive(_launching, launching);
        }

        private void RefreshWardrobe(bool launching)
        {
            var usable = _wardrobe != null && _wardrobe.HasOptions;
            SetActive(_wardrobeButton, usable);
            if (!usable)
            {
                return;
            }

            _wardrobeButton.interactable = !launching;
            if (launching)
            {
                _wardrobe.Open(false);
            }

            _wardrobe.Refresh();
        }
    }
}
