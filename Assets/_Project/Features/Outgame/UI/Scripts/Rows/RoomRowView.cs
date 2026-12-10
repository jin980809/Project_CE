using System;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 방 목록 한 줄. 방 이름, 방장, 공개/비공개, 인원/최대, 버틴 일수, 진행 중/대기 중, 들어갔던 방이면 표시 + 마지막 플레이 시각.
    /// </summary>
    public sealed class RoomRowView : MonoBehaviour
    {
        [SerializeField] private Text _name;
        [SerializeField] private Text _host;
        [SerializeField] private Text _access;
        [SerializeField] private Text _players;
        [SerializeField] private Text _days;
        [SerializeField] private Text _state;
        [SerializeField] private Text _joined;
        [SerializeField] private Button _join;

        public void Set(RoomSummary room, Action onJoin)
        {
            Write(_name, room.Name);
            Write(_host, $"방장 {room.HostNickname}");
            Write(_access, room.Locked ? "비공개" : "공개");
            Write(_players, $"{room.CurrentPlayers}/{room.MaxPlayers}명");
            Write(_days, $"{room.DaysSurvived}일차");
            Write(_state, room.InProgress ? "진행 중" : "대기 중");
            Write(_joined, room.Joined ? JoinedText(room.LastPlayedAt) : "");
            if (_join != null)
            {
                _join.onClick.RemoveAllListeners();
                _join.onClick.AddListener(() => onJoin());
                _join.interactable = room.CurrentPlayers < room.MaxPlayers;
            }
        }

        private static string JoinedText(DateTimeOffset? lastPlayed) =>
            lastPlayed.HasValue ? $"들어갔던 방 · 마지막 플레이 {lastPlayed.Value.ToLocalTime():MM/dd HH:mm}" : "들어갔던 방";

        private static void Write(Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }
    }
}
