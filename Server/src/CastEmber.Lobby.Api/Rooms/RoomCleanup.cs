namespace CastEmber.Lobby.Api.Rooms;

/// <summary>
/// 오래된 방 기록을 하루에 한 번 지운다. 며칠을 남길지는 <see cref="RoomOptions.KeepDays"/>.
/// 방 기록에는 방장 IP도 들어 있어, 쓸 일이 없어진 것을 계속 쌓아 두지 않는다.
/// </summary>
public sealed class RoomCleanup(RoomService rooms, TimeProvider time, ILogger<RoomCleanup> logger) : BackgroundService
{
    // 서버가 막 켜져 바쁠 때를 피한다.
    private static readonly TimeSpan FirstDelay = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Interval = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstDelay, time, stoppingToken);
            using var timer = new PeriodicTimer(Interval, time);
            do
            {
                await CleanAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 서버가 꺼지는 중
        }
    }

    private async Task CleanAsync(CancellationToken ct)
    {
        try
        {
            var deleted = await rooms.DeleteOldAsync(ct);
            if (deleted > 0)
            {
                logger.LogInformation("오래된 방 기록 {Count}개를 지웠습니다.", deleted);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // 여기서 예외가 새면 서버 전체가 멈춘다. 정리는 급하지 않으니 다음 날 다시 한다.
            logger.LogWarning(e, "오래된 방 기록을 지우지 못했습니다. 내일 다시 시도합니다.");
        }
    }
}
