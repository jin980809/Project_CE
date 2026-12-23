using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProjectCE.Core.Api;
using UnityEngine;

namespace ProjectCE.Features.Outgame
{
    /// <summary>플레이 로비 단계: 열린 방 목록과 참가. 이미 출발한 방도 인원이 남으면 들어갈 수 있다 (대기실에서 섬 준비를 끝낸 뒤 섬으로).</summary>
    public sealed class JoinStep
    {
        private readonly OutgameFlow _flow;

        /// <summary>참가할 수 있는 방. 인원이 가득 찬 방은 뺀다(와이어프레임 18p).</summary>
        public IReadOnlyList<RoomSummary> Rooms { get; private set; } = Array.Empty<RoomSummary>();

        internal JoinStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        public async Task RefreshAsync()
        {
            var rooms = await _flow.Api.ListRoomsAsync();
            Rooms = rooms.Where(r => r.CurrentPlayers < r.MaxPlayers).ToList();
            _flow.NotifyChanged();
        }

        /// <summary>저절로 새로 받을 때. 실패해도 문구를 띄우지 않고 다음에 다시 받는다.</summary>
        internal async Task RefreshQuietlyAsync()
        {
            try
            {
                await RefreshAsync();
            }
            catch (Exception e)
            {
                Debug.Log($"[Outgame] 방 목록을 새로 받지 못했습니다(다음에 다시): {e.Message}");
            }
        }

        /// <summary>방 참가. 비공개(잠긴) 방이면 비밀번호가 필요하다. 성공하면 방장에게 접속하고 대기실로 간다.</summary>
        public async Task JoinAsync(RoomSummary room, string password = null)
        {
            if (room.Locked && string.IsNullOrEmpty(password))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "비공개 방은 비밀번호가 필요합니다.");
            }

            password = room.Locked ? password : null;
            var target = await _flow.Api.JoinRoomAsync(room.RoomId, password);
            await _flow.Room.EnterAsGuestAsync(room, target, password);
        }
    }
}
