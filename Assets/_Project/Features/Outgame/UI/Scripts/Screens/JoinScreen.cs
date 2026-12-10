using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>참여하기(로비): 열린 방 목록, 새로고침. 비공개 방은 참가를 누르면 비밀번호 창이 뜬다.</summary>
    public sealed class JoinScreen : OutgameScreen
    {
        [SerializeField] private Button _back;
        [SerializeField] private Button _refresh;
        [SerializeField] private Text _count;
        [SerializeField] private RectTransform _list;
        [SerializeField] private RoomRowView _rowTemplate;
        [SerializeField] private Text _empty;

        [Header("비공개 방 비밀번호")]
        [SerializeField] private GameObject _passwordPopup;
        [SerializeField] private Text _passwordTitle;
        [SerializeField] private InputField _password;
        [SerializeField] private Button _passwordJoin;
        [SerializeField] private Button _passwordCancel;

        private RoomSummary _pending;

        public override OutgameStep Step => OutgameStep.Join;

        protected override void OnBind()
        {
            Click(_back, Flow.BackToMultiplayer);
            Click(_refresh, () => Flow.Run(Flow.Join.RefreshAsync));
            Click(_passwordJoin, JoinPending);
            Click(_passwordCancel, ClosePopup);
            if (_password != null)
            {
                _password.onSubmit.AddListener(_ => JoinPending());
            }
        }

        public override void OnShow() => ClosePopup();

        public override void Refresh()
        {
            var rooms = Flow.Join.Rooms;
            SetText(_count, $"열린 방 {rooms.Count}개");
            SetActive(_empty, rooms.Count == 0);
            Rebuild(_list, _rowTemplate, rooms.Count, (row, i) =>
            {
                var room = rooms[i];
                row.Set(room, () => OnJoin(room));
            });
        }

        private void OnJoin(RoomSummary room)
        {
            if (!room.Locked)
            {
                Flow.Run(() => Flow.Join.JoinAsync(room));
                return;
            }

            _pending = room;
            SetText(_passwordTitle, $"'{room.Name}' 비밀번호");
            if (_password != null)
            {
                _password.text = "";
            }

            SetActive(_passwordPopup, true);
        }

        private void JoinPending()
        {
            if (_pending == null)
            {
                return;
            }

            var room = _pending;
            var password = Value(_password);
            ClosePopup();
            Flow.Run(() => Flow.Join.JoinAsync(room, password));
        }

        private void ClosePopup()
        {
            _pending = null;
            SetActive(_passwordPopup, false);
        }
    }
}
