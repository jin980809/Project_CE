using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>방 생성하기 단계: 내 월드 선택·만들기·삭제, 방 이름, 공개/비공개(비밀번호) 정하고 방 열기.</summary>
    public sealed class CreateRoomStep
    {
        /// <summary>서버와 같은 제한. (화면에서 "새 월드" 버튼을 막는 데 쓴다. 실제 검사는 서버가 한다)</summary>
        public const int MaxWorlds = 3;

        private readonly OutgameFlow _flow;

        public IReadOnlyList<WorldSummary> Worlds { get; private set; } = Array.Empty<WorldSummary>();

        public bool CanCreateWorld => Worlds.Count < MaxWorlds;

        internal CreateRoomStep(OutgameFlow flow)
        {
            _flow = flow;
        }

        public async Task RefreshAsync()
        {
            Worlds = await _flow.Api.ListWorldsAsync();
            _flow.NotifyChanged();
        }

        public async Task CreateWorldAsync(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "월드 이름을 입력하세요.");
            }

            await _flow.Api.CreateWorldAsync(name.Trim());
            await RefreshAsync();
        }

        /// <summary>월드 삭제. 클라우드 저장본도 지워진다. 화면에서 한 번 더 확인받은 뒤 부른다.</summary>
        public async Task DeleteWorldAsync(WorldSummary world)
        {
            await _flow.Api.DeleteWorldAsync(world.WorldId);
            await RefreshAsync();
        }

        /// <summary>
        /// 고른 월드로 방을 연다. 비공개면 비밀번호가 꼭 있어야 한다. 방 이름이 비면 월드 이름을 쓴다.
        /// 성공하면 대기실로 간다.
        /// </summary>
        public async Task OpenRoomAsync(WorldSummary world, string roomName, bool isPrivate, string password)
        {
            if (world == null)
            {
                throw new OutgameException(OutgameErrors.InputRequired, "월드를 고르세요.");
            }

            if (isPrivate && string.IsNullOrEmpty(password))
            {
                throw new OutgameException(OutgameErrors.InputRequired, "비공개 방은 비밀번호가 필요합니다.");
            }

            var name = string.IsNullOrWhiteSpace(roomName) ? world.Name : roomName.Trim();

            // TODO(저장 시스템): 여기서 이 월드의 로컬 저장 번호와 클라우드(world.Latest) 저장 번호를 비교하고,
            // 클라우드가 더 최신이면 받아 온 뒤 방을 연다.
            await _flow.Room.EnterAsHostAsync(world, name, isPrivate ? password : null);
        }
    }
}
