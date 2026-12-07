using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>참여하기 단계: 열린 방 목록과 참가. 이미 출발한 방도 인원이 남으면 들어갈 수 있다 (대기실을 거쳐 합류).</summary>
    public sealed class JoinStep
    {
        private readonly OutgameFlow _flow;

        public IReadOnlyList<RoomSummary> Rooms { get; private set; } = Array.Empty<RoomSummary>();

        internal JoinStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        public async Task RefreshAsync()
        {
            Rooms = await _flow.Api.ListRoomsAsync();
            _flow.NotifyChanged();
        }

        /// <summary>방 참가. 비공개(잠긴) 방이면 비밀번호가 필요하다. 성공하면 방장에게 접속하고 대기실로 간다.</summary>
        public async Task JoinAsync(RoomSummary room, string password = null)
        {
            if (room.Locked && string.IsNullOrEmpty(password))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "비공개 방은 비밀번호가 필요합니다.");
            }

            var target = await _flow.Api.JoinRoomAsync(room.RoomId, room.Locked ? password : null);
            await _flow.Room.EnterAsGuestAsync(room, target);
        }
    }
}
