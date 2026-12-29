using System;
using ProjectCE.Core.Api;
using UnityEngine;
using UnityEngine.UI;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 플레이 로비의 방 한 줄(와이어프레임 18p): 방 이름, 방장, 공개/비공개, 인원, 버틴 일수, 대기 중/진행 중,
    /// 들어갔던 섬이면 "참가한 섬 · 어제" 표시. 줄 전체가 참가 버튼이다.
    /// </summary>
    public sealed class RoomRowView : MonoBehaviour
    {
        [SerializeField] private Button _join;
        [SerializeField] private Text _name;
        [SerializeField] private Text _host;
        [SerializeField] private Text _access;
        [SerializeField] private Text _players;
        [SerializeField] private Text _days;
        [SerializeField] private Text _state;
        [SerializeField] private GameObject _joinedBadge;
        [SerializeField] private Text _joined;

        public void Set(RoomSummary room, Action onJoin)
        {
            Write(_name, room.Name);
            Write(_host, room.HostNickname);
            Write(_access, room.Locked ? "비공개" : "공개");
            Write(_players, $"{room.CurrentPlayers} / {room.MaxPlayers}");
            Write(_days, $"{room.DaysSurvived}일");
            Write(_state, room.InProgress ? "진행 중" : "출발 대기 중");
            if (_joinedBadge != null)
            {
                _joinedBadge.SetActive(room.Joined);
            }

            Write(_joined, room.Joined ? JoinedText(room.LastPlayedAt) : "");
            if (_join != null)
            {
                _join.onClick.RemoveAllListeners();
                _join.onClick.AddListener(() => onJoin());
            }
        }

        // "참가한 섬 · 오늘 / 어제 / 3일 전 / 12/01"
        private static string JoinedText(DateTimeOffset? lastPlayed)
        {
            if (!lastPlayed.HasValue)
            {
                return "참가한 섬";
            }

            var days = (DateTime.Now.Date - lastPlayed.Value.ToLocalTime().Date).Days;
            var when = days <= 0 ? "오늘" : days == 1 ? "어제" : days < 7 ? $"{days}일 전" : $"{lastPlayed.Value.ToLocalTime():MM/dd}";
            return $"참가한 섬 · {when}";
        }

        private static void Write(Text label, string text)
        {
            if (label != null)
            {
                label.text = text;
            }
        }
    }
}
