using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ProjectCE.Core.Api;

namespace ProjectCE.Core
{
    /// <summary>
    /// 방장(월드 주인)이 월드 하나를 여는 동안의 저장 흐름. Unity를 모르게 만들어 테스트한다. (Unity 쪽은 WorldSaveRunner)
    ///
    /// 1. <see cref="OpenAsync"/>: 번호 비교 → 클라우드가 새것이면 받기 → 쓸 저장본을 돌려준다(새 섬이면 null).
    ///    부른 쪽은 seed로 섬을 만든 뒤 <see cref="SaveRegistry.RestoreFrom"/>으로 되살린다.
    /// 2. <see cref="SaveLocal"/>: 1분마다(최신), 아침마다(아침+최신) 로컬에 저장.
    /// 3. <see cref="UploadPendingAsync"/>: 아침·수동 저장·종료 때 아직 못 올린 칸을 올린다.
    /// 4. <see cref="RollbackToMorning"/>: 전원 기절 → 아침 저장본으로 모든 칸을 되살리고 새 번호로 최신 칸에 저장.
    /// </summary>
    public sealed class WorldSaveSession
    {
        private readonly ILobbyApi _api;
        private Task _upload;

        public WorldSaveSession(ILobbyApi api, WorldSummary world, LocalSaveStore store, int genVersion, string tableVersion = "builtin")
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            World = world ?? throw new ArgumentNullException(nameof(world));
            Store = store ?? throw new ArgumentNullException(nameof(store));
            GenVersion = genVersion;
            TableVersion = tableVersion;
        }

        public WorldSummary World { get; }

        public LocalSaveStore Store { get; }

        public int GenVersion { get; }

        public string TableVersion { get; }

        public SaveOpenPlan Plan { get; private set; }

        /// <summary>마지막으로 읽거나 쓴 저장본. 다음 저장 때 등록되지 않은 칸을 여기서 그대로 옮긴다.</summary>
        public WorldSaveData Current { get; private set; }

        /// <summary>실패한 칸, 올리기 거절 등. 화면이나 로그에 보여 준다. 읽은 뒤 비워도 된다.</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>
        /// 쓸 저장본을 정해 준비한다. 새 섬이면 null. 생성기 버전이 다르거나 파일이 깨졌으면 <see cref="SaveFileException"/>.
        /// </summary>
        public async Task<WorldSaveData> OpenAsync(CancellationToken ct = default)
        {
            Plan = SaveOpenPlan.Decide(World, Store.Index, GenVersion);
            if (Plan.Blocked)
            {
                throw new SaveFileException(Plan.BlockReason);
            }

            Store.NoteIndex(World.Latest?.SaveIndex ?? 0);
            if (Plan.Source == SaveSource.Cloud)
            {
                await DownloadAsync(SaveSlot.Latest, ct);
                if (Plan.DownloadMorning)
                {
                    await DownloadAsync(SaveSlot.Morning, ct);
                }
            }

            if (Plan.Source == SaveSource.NewIsland)
            {
                Current = null;
                return null;
            }

            var save = Store.Read(SaveSlot.Latest);
            if (save == null)
            {
                throw new SaveFileException("로컬 저장본이 깨져서 읽을 수 없습니다.");
            }

            if (save.WorldId != World.WorldId)
            {
                throw new SaveFileException($"다른 월드의 저장본입니다(월드 {save.WorldId}).");
            }

            if (save.GenVersion != GenVersion)
            {
                throw new SaveFileException($"이 월드는 섬 생성기 v{save.GenVersion}로 저장되어 지금 게임(v{GenVersion})에서 열 수 없습니다.");
            }

            Current = save;
            return save;
        }

        /// <summary>
        /// 지금 상태를 로컬에 저장한다. morning이면 아침 칸과 최신 칸에 같은 내용·번호로 저장한다.
        /// 클라우드에는 올리지 않는다(<see cref="UploadPendingAsync"/>).
        /// </summary>
        public WorldSaveData SaveLocal(bool morning, int daysSurvived)
        {
            var save = NewSave(daysSurvived);
            SaveRegistry.CaptureInto(save, Problems);
            WriteLocal(save, morning);
            return save;
        }

        /// <summary>
        /// 아직 올리지 않은 칸을 올린다. 아침 칸 먼저(서버 latest도 같이 바뀌므로), 그다음 최신 칸.
        /// 이미 올리는 중이면 그 작업을 돌려준다. (같은 파일을 두 번 올려 409가 나지 않게)
        /// </summary>
        public Task UploadPendingAsync(CancellationToken ct = default)
        {
            if (_upload == null || _upload.IsCompleted)
            {
                _upload = UploadPendingCoreAsync(ct);
            }

            return _upload;
        }

        private async Task UploadPendingCoreAsync(CancellationToken ct)
        {
            var index = Store.Index;
            // 아침 칸 번호가 이미 올린 최신 번호보다 작으면 서버가 받지 않는다(번호는 latest보다 커야 함). 그때는 아침 칸을 건너뛴다.
            if (index.Morning > index.UploadedMorning && index.Morning > index.UploadedLatest)
            {
                await UploadAsync(SaveSlot.Morning, ct);
            }

            if (index.Latest > index.UploadedLatest)
            {
                await UploadAsync(SaveSlot.Latest, ct);
            }
        }

        /// <summary>
        /// 전원 기절: 아침 저장본으로 모든 칸(플레이어 포함)을 되살리고, 그 내용을 새 번호로 최신 칸에 저장한다.
        /// 아침 저장본이 없으면 아무것도 하지 않고 null. (첫날 아침 저장 전)
        /// </summary>
        public WorldSaveData RollbackToMorning()
        {
            var morning = Store.Read(SaveSlot.Morning);
            if (morning == null)
            {
                Problems.Add("아침 저장본이 없어 되돌리지 못했습니다.");
                return null;
            }

            SaveRegistry.RestoreFrom(morning, Problems);

            // 번호는 줄지 않는다: 아침 내용을 새 번호로 최신 칸에 쓴다. (서버도 같은 규칙)
            morning.SaveIndex = Store.NextIndex();
            morning.SavedAt = DateTimeOffset.UtcNow;
            WriteLocal(morning, morning: false);
            return morning;
        }

        private WorldSaveData NewSave(int daysSurvived)
        {
            var save = new WorldSaveData
            {
                WorldId = World.WorldId,
                SaveIndex = Store.NextIndex(),
                Seed = World.Seed,
                GenVersion = GenVersion,
                TableVersion = TableVersion,
                DaysSurvived = Math.Max(0, daysSurvived),
                SavedAt = DateTimeOffset.UtcNow,
            };

            // 지금 등록되지 않은 칸(이 씬에 없는 기능, 새 버전 기능)의 내용을 잃지 않게 이전 저장본에서 옮겨 둔다.
            if (Current != null)
            {
                foreach (var pair in Current.Sections)
                {
                    save.Sections[pair.Key] = pair.Value;
                }
            }

            return save;
        }

        private void WriteLocal(WorldSaveData save, bool morning)
        {
            var bytes = WorldSaveFile.Write(save);
            if (morning)
            {
                Store.Write(SaveSlot.Morning, bytes);
            }

            Store.Write(SaveSlot.Latest, bytes);
            Current = save;
        }

        private async Task UploadAsync(SaveSlot slot, CancellationToken ct)
        {
            var bytes = Store.ReadBytes(slot);
            if (bytes == null)
            {
                Problems.Add($"{LocalSaveStore.FileName(slot)}을 읽지 못해 올리지 않았습니다.");
                return;
            }

            var header = WorldSaveFile.Read(bytes);
            try
            {
                var info = await _api.UploadSaveAsync(World.WorldId, slot, bytes, header.SaveIndex, header.DaysSurvived, header.GenVersion, ct);
                Store.MarkUploaded(slot, info.SaveIndex);
            }
            catch (ApiException e) when (e.Code == ApiErrorCodes.SaveIndexStale)
            {
                // 다른 PC에서 더 큰 번호를 이미 올렸다. 다음에 열 때 비교 단계에서 클라우드 것을 받는다.
                Problems.Add($"클라우드에 더 새 저장본이 있어 {LocalSaveStore.FileName(slot)}을 올리지 않았습니다.");
            }
        }

        private async Task DownloadAsync(SaveSlot slot, CancellationToken ct)
        {
            var download = await _api.DownloadSaveAsync(World.WorldId, slot, ct);
            var bytes = download.Content;
            if (!string.IsNullOrEmpty(download.Info?.Sha256) &&
                !string.Equals(download.Info.Sha256, WorldSaveFile.Sha256(bytes), StringComparison.OrdinalIgnoreCase))
            {
                throw new SaveFileException("내려받은 저장본이 서버 것과 다릅니다(SHA-256 불일치). 다시 시도하세요.");
            }

            Store.Write(slot, bytes);
            Store.MarkUploaded(slot, WorldSaveFile.Read(bytes).SaveIndex);
        }
    }
}
