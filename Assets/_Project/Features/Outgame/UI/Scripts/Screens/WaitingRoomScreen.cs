using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 대기실: 참가자 명단, 커마(아이콘 버튼 자리만), 참가자는 준비/준비 취소, 방장은 출발, 나가기/방 닫기.
    /// 출발하면 "섬으로 넘어가는 중"을 보여 준다(InGame 단계도 이 화면).
    /// </summary>
    public sealed class WaitingRoomScreen : OutgameScreen
    {
        [SerializeField] private Text _title;
        [SerializeField] private Text _info;
        [SerializeField] private RectTransform _memberList;
        [SerializeField] private MemberRowView _memberTemplate;
        [SerializeField] private Text _connecting;
        [SerializeField] private Button _customize;
        [SerializeField] private Button _start;
        [SerializeField] private Button _ready;
        [SerializeField] private Button _leave;
        [SerializeField] private GameObject _launching;

        public override OutgameStep Step => OutgameStep.WaitingRoom;

        public override bool Shows(OutgameStep step) => step == OutgameStep.WaitingRoom || step == OutgameStep.InGame;

        protected override void OnBind()
        {
            // 커마는 형식이 정해지면 붙인다. 지금은 아이콘 버튼 자리만.
            if (_customize != null)
            {
                _customize.interactable = false;
            }

            Click(_start, () => Flow.Room.StartGame());
            Click(_ready, () => Flow.Room.SetReady(!Flow.Room.IsReady));
            Click(_leave, () => Flow.Run(Flow.Room.LeaveAsync));
        }

        public override void Refresh()
        {
            var room = Flow.Room;
            var launching = Flow.Current == OutgameStep.InGame;
            SetText(_title, room.RoomName);
            SetText(_info, room.GameStarted ? "이미 출발한 방이에요. 준비하면 바로 합류해요." : room.IsHost ? "모두 준비하면 출발할 수 있어요." : "준비를 누르고 방장이 출발하기를 기다려요.");

            var members = room.Members;
            SetActive(_connecting, members.Count == 0);
            Rebuild(_memberList, _memberTemplate, members.Count, (row, i) => row.Set(members[i]));

            SetActive(_start, room.IsHost);
            if (_start != null)
            {
                _start.interactable = room.CanStart && !launching;
                SetButtonText(_start, room.CanStart ? "출발" : "출발 (모두 준비하면)");
            }

            SetActive(_ready, !room.IsHost);
            if (_ready != null)
            {
                _ready.interactable = !launching;
                SetButtonText(_ready, room.IsReady ? "준비 취소" : room.GameStarted ? "준비 (바로 합류)" : "준비");
            }

            SetButtonText(_leave, room.IsHost ? "방 닫기" : "나가기");
            if (_leave != null)
            {
                _leave.interactable = !launching;
            }

            SetActive(_launching, launching);
        }
    }
}
