using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ProjectCE.Core;
using ProjectCE.Core.Api;
using UnityEngine;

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
            // 다녀온 사이 지도가 더 밝혀졌을 수 있어 다시 읽는다.
            _maps.Clear();
            _flow.NotifyChanged();
        }

        // ---- 섬 카드의 지도 ----

        private readonly Dictionary<long, WaitingMap> _maps = new Dictionary<long, WaitingMap>();

        /// <summary>이 섬에서 내가 밝힌 지도. 처음 부르면 읽기 시작하고(Loading), 다 읽으면 화면을 다시 그리게 알린다.</summary>
        public WaitingMap MapOf(WorldSummary world)
        {
            if (_maps.TryGetValue(world.WorldId, out var map))
            {
                return map;
            }

            var loading = new WaitingMap(WaitingMap.Kind.Loading);
            _maps[world.WorldId] = loading;
            LoadMap(world, loading);
            return _maps[world.WorldId];
        }

        private async void LoadMap(WorldSummary world, WaitingMap loading)
        {
            WaitingMap map;
            try
            {
                map = await ReadMapAsync(world);
            }
            catch (Exception e)
            {
                // 지도는 꾸밈이라 못 읽으면 빈 지도로 둔다.
                Debug.LogWarning($"[Outgame] 월드 {world.WorldId} 저장본에서 지도를 읽지 못했습니다: {e.Message}");
                map = new WaitingMap(WaitingMap.Kind.Unknown);
            }

            // 읽는 동안 목록을 새로 받았으면 버린다.
            if (_maps.TryGetValue(world.WorldId, out var now) && ReferenceEquals(now, loading))
            {
                _maps[world.WorldId] = map;
                _flow.NotifyChanged();
            }
        }

        // 이 PC에 있는 저장본만 읽는다. 클라우드에만 있으면(다른 PC에서 플레이) 내려받지 않고 빈 지도로 둔다.
        private async Task<WaitingMap> ReadMapAsync(WorldSummary world)
        {
            var directory = WorldSaveRunner.DirectoryFor(_flow.Me.AccountId, world.WorldId);
            // 저장 파일 풀기는 오래 걸릴 수 있어 다른 스레드에서 한다.
            var save = await Task.Run(() => System.IO.Directory.Exists(directory) ? new LocalSaveStore(directory).Read(SaveSlot.Latest) : null);
            if (save == null)
            {
                return new WaitingMap(world.Latest == null ? WaitingMap.Kind.New : WaitingMap.Kind.Unknown);
            }

            var found = SavedIslandMaps.Find(save, SavedIslandMaps.Owner);
            return new WaitingMap(WaitingMap.Kind.Visited, world.Seed, save.GenVersion, found.Map);
        }

        /// <summary>
        /// 빈 칸을 눌러 새 섬을 만든다(와이어프레임 4p). 이름은 "섬 1"처럼 아직 안 쓴 가장 작은 번호로 정한다.
        /// 방 이름을 비우면 이 이름이 방 이름이 된다.
        /// </summary>
        public Task CreateNextWorldAsync() => CreateWorldAsync(NextWorldName());

        private string NextWorldName()
        {
            for (var n = 1; ; n++)
            {
                var name = $"섬 {n}";
                if (Worlds.All(w => w.Name != name))
                {
                    return name;
                }
            }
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

            // 기획자가 배포한 최신 표. 저장본에 표 버전을 남기므로 저장 준비보다 먼저 받는다.
            await GameTableSync.UseLatestAsync(_flow.Api);

            // 방을 열기 전에 저장본을 준비한다. 못 여는 월드면 방을 열지 않는다.
            await PrepareSaveAsync(world);
            try
            {
                await _flow.Room.EnterAsHostAsync(world, name, isPrivate ? password : null);
            }
            catch
            {
                WorldLaunch.Clear();
                throw;
            }
        }

        // 로컬과 클라우드 저장 번호를 비교해 클라우드가 새것이면 받아 오고, 섬으로 넘길 상자(WorldLaunch)에 담는다.
        private async Task PrepareSaveAsync(WorldSummary world)
        {
            if (WorldLaunch.GenVersion < 1)
            {
                // 섬 생성기가 버전을 알려 주지 않았다. 비교할 수 없으니 열지 않는다(다른 섬에 저장본을 덮어쓰지 않게).
                throw new OutgameException(OutgameErrors.WorldCannotOpen, "섬 생성기 버전을 알 수 없습니다.");
            }

            if (world.Seed <= 0)
            {
                // 서버가 월드에 seed를 주기 전(DB 0005 이전)에 만든 월드. 어느 섬인지 몰라 저장본을 맞출 수 없다.
                throw new OutgameException(OutgameErrors.WorldCannotOpen, $"월드 {world.WorldId}({world.Name})에 seed가 없습니다. 예전에 만든 월드라 새로 만들어야 합니다.");
            }

            var store = new LocalSaveStore(WorldSaveRunner.DirectoryFor(_flow.Me.AccountId, world.WorldId));
            var session = new WorldSaveSession(_flow.Api, world, store, WorldLaunch.GenVersion, GameTables.Version);
            WorldSaveData save;
            try
            {
                save = await session.OpenAsync();
            }
            catch (SaveFileException e)
            {
                throw new OutgameException(OutgameErrors.WorldCannotOpen, e.Message);
            }

            foreach (var problem in session.Problems)
            {
                Debug.LogWarning($"[Outgame] 저장: {problem}");
            }

            Debug.Log($"[Outgame] 월드 {world.WorldId} 열기: {session.Plan.Source}, 저장 번호 {save?.SaveIndex ?? 0}, seed {world.Seed}");
            WorldLaunch.SetHost(world, session, save);
        }
    }
}
