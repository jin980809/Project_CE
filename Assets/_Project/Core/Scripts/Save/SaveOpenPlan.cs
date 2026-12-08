using System;
using ProjectCE.Core.Api;

namespace ProjectCE.Core
{
    /// <summary>
    /// 월드를 열 때 어느 저장본을 쓸지. 서버가 준 번호(<see cref="WorldSummary"/>)와 로컬 index.json만 보고 정한다.
    /// - 클라우드 번호 &gt; 로컬 → 내려받는다.
    /// - 로컬 번호 ≥ 클라우드 → 로컬 그대로. 로컬이 더 크면(못 올리고 꺼진 경우) 나중에 올린다.
    /// - 둘 다 없음 → seed로 새 섬.
    /// - 쓸 저장본의 섬 생성기 버전이 지금과 다르면 열지 않는다. (12/08 결정)
    /// </summary>
    public sealed class SaveOpenPlan
    {
        public SaveSource Source { get; private set; }

        /// <summary>클라우드 아침 칸이 로컬보다 새것이라 같이 받아야 함.</summary>
        public bool DownloadMorning { get; private set; }

        /// <summary>로컬 칸이 클라우드보다 새것이라 올려야 함. (아침 먼저, 그다음 최신)</summary>
        public bool UploadMorning { get; private set; }

        public bool UploadLatest { get; private set; }

        /// <summary>열 수 없는 이유. null이면 열 수 있다.</summary>
        public string BlockReason { get; private set; }

        public bool Blocked => BlockReason != null;

        public static SaveOpenPlan Decide(WorldSummary world, LocalSaveIndex local, int currentGenVersion)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            local = local ?? new LocalSaveIndex();

            var cloudLatest = world.Latest?.SaveIndex ?? 0;
            var cloudMorning = world.Morning?.SaveIndex ?? 0;
            var plan = new SaveOpenPlan();
            int gen;
            // 아침 칸은 최신 칸과 따로 비교한다. (최신은 같은데 아침만 클라우드가 새것이거나, 지난번 아침 받기가 실패한 경우)
            plan.DownloadMorning = cloudMorning > local.Morning;
            if (cloudLatest > local.Latest)
            {
                plan.Source = SaveSource.Cloud;
                gen = world.GenVersion;
            }
            else if (local.Latest > 0)
            {
                plan.Source = SaveSource.Local;
                // 아침 칸을 올리면 서버 latest도 그 번호가 된다. 서버 latest보다 커야 받아 주므로 그때만 올린다.
                plan.UploadMorning = local.Morning > cloudLatest && local.Morning > cloudMorning;
                plan.UploadLatest = local.Latest > cloudLatest;
                gen = local.GenVersion;
            }
            else
            {
                plan.Source = SaveSource.NewIsland;
                plan.DownloadMorning = false;
                return plan;
            }

            if (gen != currentGenVersion)
            {
                plan.BlockReason = $"이 월드는 섬 생성기 v{gen}로 저장되어 지금 게임(v{currentGenVersion})에서 열 수 없습니다.";
            }

            return plan;
        }
    }
}
