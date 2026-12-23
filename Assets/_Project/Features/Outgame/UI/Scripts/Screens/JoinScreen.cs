using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 플레이 로비(와이어프레임 18p): 뒤로, 로비 생성하기, 방 목록(방 이름·방장·공개·인원·버틴 일수·상태·참가한 섬).
    /// - 줄을 누르면 참가한다. 비공개 방은 비밀번호 팝업이 뜨고, 틀리면 팝업 안에 빨간 문구가 나온다.
    /// - 인원이 가득 찬 방은 목록에서 뺀다(<see cref="JoinStep.Rooms"/>). 목록은 저절로 새로 받는다(<see cref="OutgameFlow"/>).
    /// - 로비 생성하기 팝업(<see cref="CreateRoomScreen"/>)이 떠 있는 동안에도 뒤에 이 화면을 켜 둔다.
    /// </summary>
    public sealed class JoinScreen : OutgameScreen
    {
        [SerializeField] private Button _back;
        [SerializeField] private Button _create;
        [SerializeField] private RectTransform _list;
        [SerializeField] private RoomRowView _rowTemplate;
        [SerializeField] private GameObject _empty;

        [Header("비공개 방 비밀번호")]
        [SerializeField] private GameObject _passwordPopup;
        [SerializeField] private InputField _password;
        [SerializeField] private Text _passwordMessage;
        [SerializeField] private Button _passwordJoin;
        [SerializeField] private Button _passwordCancel;

        private RoomSummary _pending;

        public override OutgameStep Step => OutgameStep.Join;

        public override bool Shows(OutgameStep step) => step == OutgameStep.Join;

        protected override void OnBind()
        {
            Click(_back, Flow.BackToMainMenu);
            Click(_create, Flow.OpenCreateRoom);
            Click(_passwordJoin, JoinPending);
            Click(_passwordCancel, CancelPopup);
            if (_password != null)
            {
                _password.onSubmit.AddListener(_ => JoinPending());
            }
        }

        public override void OnShow()
        {
            // 돌아올 때 지난번 팝업이 남아 있지 않게 한다. (이때 뜬 실패 문구는 지우지 않음: 다시 그리는 중이라서)
            _pending = null;
            SetActive(_passwordPopup, false);
        }

        public override void OnEscape()
        {
            if (_pending != null)
            {
                CancelPopup();
            }
            else
            {
                Flow.BackToMainMenu();
            }
        }

        // 비밀번호 팝업이 떠 있으면 실패(비밀번호 틀림, 방이 닫힘 등)를 팝업 안에 보인다.
        public override bool HandlesError(string code) => _pending != null;

        public override void Refresh()
        {
            var rooms = Flow.Join.Rooms;
            SetActive(_empty, rooms.Count == 0);
            Rebuild(_list, _rowTemplate, rooms.Count, (row, i) =>
            {
                var room = rooms[i];
                row.Set(room, () => OnJoin(room));
            });

            if (_pending != null)
            {
                SetText(_passwordMessage, Flow.ErrorCode != null ? OutgameTexts.Error(Flow.ErrorCode) : "");
            }

            var idle = Flow.Current == OutgameStep.Join;
            if (_create != null)
            {
                _create.interactable = idle;
            }
        }

        private void OnJoin(RoomSummary room)
        {
            if (Flow.Current != OutgameStep.Join)
            {
                return;
            }

            if (!room.Locked)
            {
                Flow.Run(() => Flow.Join.JoinAsync(room));
                return;
            }

            _pending = room;
            if (_password != null)
            {
                _password.text = "";
            }

            SetText(_passwordMessage, "");
            SetActive(_passwordPopup, true);
        }

        // 팝업은 참가에 성공해 화면이 바뀔 때까지 열어 둔다(틀리면 다시 입력).
        private void JoinPending()
        {
            if (_pending == null)
            {
                return;
            }

            var room = _pending;
            var password = Value(_password);
            Flow.Run(() => Flow.Join.JoinAsync(room, password));
        }

        // 취소: 팝업을 닫고, 팝업 안에 보이던 실패 문구도 지운다(알림 줄로 옮겨 가지 않게).
        private void CancelPopup()
        {
            var hadError = _pending != null && Flow.ErrorCode != null;
            _pending = null;
            SetActive(_passwordPopup, false);
            if (hadError)
            {
                Flow.ClearError();
            }
        }
    }
}
