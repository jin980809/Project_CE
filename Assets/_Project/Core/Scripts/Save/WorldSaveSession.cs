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
    /// 2. <see cref="SaveLocal"/>: 1분마다(최신), 아침마다(최신+아침) 로컬에 저장.
    /// 3. <see cref="UploadPendingAsync"/>: 아침·수동 저장·종료 때 아직 못 올린 칸을 올린다.
    /// 4. <see cref="RollbackToMorning"/>: 전원 기절 → 아침 저장본으로 모든 칸을 되살리고 새 번호로 최신 칸에 저장.
    /// </summary>
    public sealed class WorldSaveSession
    {
        private readonly ILobbyApi _api;
        private Task _upload;

        // 서버 latest 칸이 적어도 이 번호라는 것을 안다(목록·받기·올리기 성공·409에서). 이 번호 이하는 올려도 거절되므로 보내지 않는다.
        private long _serverLatest;

        public WorldSaveSession(ILobbyApi api, WorldSummary world, LocalSaveStore store, int genVersion, string tableVersion = "builtin")
        {
            _api = api ?? throw new ArgumentNullException(nameof(api));
            World = world ?? throw new ArgumentNullException(nameof(world));
            Store = store ?? throw new ArgumentNullException(nameof(store));
            GenVersion = genVersion;
            TableVersion = tableVersion;
            _serverLatest = world.Latest?.SaveIndex ?? 0;
            Escaped = world.Escaped;
        }

        public WorldSummary World { get; }

        public LocalSaveStore Store { get; }

        public int GenVersion { get; }

        public string TableVersion { get; }

        /// <summary>
        /// 이 섬에서 탈출에 성공한 적이 있는지. 저장본에 적혀서, 올리기가 실패해도 다음에 올릴 때 서버에 알려진다.
        /// 한 번 켜지면 아침으로 되돌려도 꺼지지 않는다.
        /// </summary>
        public bool Escaped { get; private set; }

        /// <summary>탈출 성공. 다음 저장부터 적힌다.</summary>
        public void MarkEscaped() => Escaped = true;

        public SaveOpenPlan Plan { get; private set; }

        /// <summary>마지막으로 읽거나 쓴 저장본. 다음 저장 때 등록되지 않은 칸을 여기서 그대로 옮긴다.</summary>
        public WorldSaveData Current { get; private set; }

        /// <summary>실패한 칸, 올리기 거절 등. 화면이나 로그에 보여 준다. 읽은 뒤 비워도 된다.</summary>
        public List<string> Problems { get; } = new List<string>();

        /// <summary>
        /// 쓸 저장본을 정해 준비한다. 새 섬이면 null. 생성기 버전이 다르거나 파일이 깨졌으면 <see cref="SaveFileException"/>.
        /// 로컬 번호는 실제로 읽히는 파일 기준이다(<see cref="LocalSaveStore"/>가 열 때 맞춤). 로컬이 깨졌으면 클라우드에서 받는다.
        /// </summary>
        public async Task<WorldSaveData> OpenAsync(CancellationToken ct = default)
        {
            Plan = SaveOpenPlan.Decide(World, Store.Index, GenVersion);
            if (Plan.Blocked)
            {
                throw new SaveFileException(Plan.BlockReason);
            }

            Store.NoteIndex(_serverLatest);
            if (Plan.Source == SaveSource.Cloud)
            {
                await DownloadAsync(SaveSlot.Latest, ct);
            }

            if (Plan.DownloadMorning)
            {
                // 아침 칸 받기가 실패해도 열기는 계속한다. 로컬 아침 번호가 그대로라 다음에 열 때 다시 받는다.
                try
                {
                    await DownloadAsync(SaveSlot.Morning, ct);
                }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    Problems.Add("아침 저장본을 받지 못했습니다(다음에 다시 받음): " + e.Message);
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
                throw new SaveFileException("저장본이 깨져서 읽을 수 없습니다.");
            }

            CheckBelongs(save);
            Escaped |= save.Escaped;
            Current = save;
            return save;
        }

        /// <summary>
        /// 지금 상태를 로컬에 저장한다. morning이면 최신 칸과 아침 칸에 같은 내용·번호로 저장한다.
        /// 클라우드에는 올리지 않는다(<see cref="UploadPendingAsync"/>). 파일을 못 쓰면 예외(부른 쪽이 다시 시도).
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
        /// 이미 올리는 중이면 그 작업을 돌려준다. 그 작업은 도중에 새로 저장된 것까지 다 올린 뒤에 끝난다.
        /// 네트워크 오류는 예외로 나간다(로컬에는 남아 있고 다음 기회에 다시 올림).
        /// </summary>
        public Task UploadPendingAsync(CancellationToken ct = default)
        {
            if (_upload == null || _upload.IsCompleted)
            {
                _upload = UploadPendingCoreAsync(ct);
            }

            return _upload;
        }

        /// <summary>
        /// 전원 기절: 아침 저장본으로 모든 칸(플레이어 포함)을 되살리고, 그 내용을 새 번호로 최신 칸에 저장한다.
        /// 되돌리지 못하면 null: 아침 저장본이 없음(첫날 아침 저장 전), 다른 월드·생성기 버전의 파일, 칸 되살리기 실패.
        /// 칸 되살리기가 실패하면 최신 칸에 저장하지 않는다(디스크에는 되감기 전 상태가 남는다). 이유는 Problems에.
        /// </summary>
        public WorldSaveData RollbackToMorning()
        {
            var morning = Store.Read(SaveSlot.Morning);
            if (morning == null)
            {
                Problems.Add("아침 저장본이 없어 되돌리지 못했습니다.");
                return null;
            }

            try
            {
                CheckBelongs(morning);
            }
            catch (SaveFileException e)
            {
                Problems.Add("아침 저장본을 쓸 수 없어 되돌리지 못했습니다: " + e.Message);
                return null;
            }

            if (!SaveRegistry.RestoreFrom(morning, Problems))
            {
                Problems.Add("아침으로 되돌리는 중 일부 칸이 실패해서 저장하지 않았습니다.");
                return null;
            }

            // 번호는 줄지 않는다: 아침 내용을 새 번호로 최신 칸에 쓴다. (서버도 같은 규칙)
            morning.SaveIndex = Store.NextIndex();
            morning.SavedAt = DateTimeOffset.UtcNow;
            morning.Escaped = Escaped;
            WriteLocal(morning, morning: false);
            return morning;
        }

        private void CheckBelongs(WorldSaveData save)
        {
            if (save.WorldId != World.WorldId)
            {
                throw new SaveFileException($"다른 월드의 저장본입니다(월드 {save.WorldId}).");
            }

            if (save.GenVersion != GenVersion)
            {
                throw new SaveFileException($"이 월드는 섬 생성기 v{save.GenVersion}로 저장되어 지금 게임(v{GenVersion})에서 열 수 없습니다.");
            }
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
                Escaped = Escaped,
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

        // 최신 칸을 먼저 쓴다. 아침 칸 쓰기가 실패해도 "최신 ≥ 아침"인 정상 상태가 남는다.
        private void WriteLocal(WorldSaveData save, bool morning)
        {
            var bytes = WorldSaveFile.Write(save);
            Store.Write(SaveSlot.Latest, bytes);
            Current = save;
            if (morning)
            {
                Store.Write(SaveSlot.Morning, bytes);
            }
        }

        private async Task UploadPendingCoreAsync(CancellationToken ct)
        {
            // 올리는 동안 새로 저장된 것이 있으면 이어서 올린다. 한 번 올릴 때마다 Uploaded나 _serverLatest가 커지므로 끝난다.
            while (true)
            {
                var index = Store.Index;
                if (index.Morning > index.UploadedMorning && index.Morning > index.UploadedLatest && index.Morning > _serverLatest)
                {
                    await UploadAsync(SaveSlot.Morning, ct);
                    continue;
                }

                if (index.Latest > index.UploadedLatest && index.Latest > _serverLatest)
                {
                    await UploadAsync(SaveSlot.Latest, ct);
                    continue;
                }

                return;
            }
        }

        private async Task UploadAsync(SaveSlot slot, CancellationToken ct)
        {
            var bytes = Store.ReadBytes(slot);
            var header = bytes == null ? null : WorldSaveFile.Read(bytes);
            if (header == null)
            {
                Problems.Add($"{LocalSaveStore.FileName(slot)}을 읽지 못해 올리지 않았습니다.");
                // 같은 번호를 계속 다시 시도하지 않게 올린 것으로 친다. (다음 저장이 새 번호로 다시 올라간다)
                Store.MarkUploaded(slot, slot == SaveSlot.Morning ? Store.Index.Morning : Store.Index.Latest);
                return;
            }

            try
            {
                var info = await _api.UploadSaveAsync(World.WorldId, slot, bytes, header.SaveIndex, header.DaysSurvived, header.GenVersion, header.Escaped, ct);
                Store.MarkUploaded(slot, info.SaveIndex);
                _serverLatest = Math.Max(_serverLatest, info.SaveIndex);
            }
            catch (ApiException e) when (e.Code == ApiErrorCodes.SaveIndexStale)
            {
                // 다른 PC에서 같거나 더 큰 번호를 이미 올렸다. 이 번호 이하는 다시 보내지 않는다.
                // 다음에 열 때 비교 단계에서 클라우드 것을 받는다. 그 전에 새로 저장하면 더 큰 번호로 다시 올린다.
                _serverLatest = Math.Max(_serverLatest, header.SaveIndex);
                Store.NoteIndex(header.SaveIndex);
                Problems.Add($"클라우드에 더 새 저장본이 있어 {LocalSaveStore.FileName(slot)}(번호 {header.SaveIndex})을 올리지 않았습니다.");
            }
        }

        // 받은 파일은 검사를 모두 통과한 뒤에만 로컬에 쓴다. (검사 전에 멀쩡한 로컬 파일을 덮지 않게)
        private async Task DownloadAsync(SaveSlot slot, CancellationToken ct)
        {
            var download = await _api.DownloadSaveAsync(World.WorldId, slot, ct);
            var bytes = download.Content;
            var info = download.Info;
            if (bytes == null || info == null || string.IsNullOrEmpty(info.Sha256))
            {
                throw new SaveFileException("서버가 저장본 정보(SHA-256)를 주지 않았습니다. 다시 시도하세요.");
            }

            if (!string.Equals(info.Sha256, WorldSaveFile.Sha256(bytes), StringComparison.OrdinalIgnoreCase))
            {
                throw new SaveFileException("내려받은 저장본이 서버 것과 다릅니다(SHA-256 불일치). 다시 시도하세요.");
            }

            var header = WorldSaveFile.Read(bytes);
            if (info.SaveIndex > 0 && header.SaveIndex != info.SaveIndex)
            {
                throw new SaveFileException($"내려받은 저장본 번호({header.SaveIndex})가 서버 기록({info.SaveIndex})과 다릅니다.");
            }

            CheckBelongs(header);

            Store.Write(slot, bytes);
            Store.MarkUploaded(slot, header.SaveIndex);
            _serverLatest = Math.Max(_serverLatest, header.SaveIndex);
        }
    }
}
