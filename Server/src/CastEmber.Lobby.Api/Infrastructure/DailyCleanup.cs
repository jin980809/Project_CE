using CastEmber.Lobby.Api.Accounts;
using CastEmber.Lobby.Api.Rooms;
using CastEmber.Lobby.Api.Worlds;
using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.Infrastructure;

/// <summary>
/// 쓸 일이 없어진 기록을 하루에 한 번 지운다. 계정, 월드, 저장본은 지우지 않는다.
/// 방 기록(<see cref="RoomOptions.KeepDays"/>), 끝난 로그인 기록(<see cref="AccountOptions.SessionKeepDays"/>),
/// 올리다 만 저장 파일(<see cref="WorldOptions.AbandonedUploadHours"/>).
/// </summary>
public sealed class DailyCleanup(
    RoomService rooms,
    AccountService accounts,
    ISaveStorage saves,
    IOptions<WorldOptions> worldOptions,
    TimeProvider time,
    ILogger<DailyCleanup> logger) : BackgroundService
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
                // 하나가 실패해도 나머지는 지우도록 따로 부른다.
                await CleanAsync("오래된 방 기록", () => rooms.DeleteOldAsync(stoppingToken));
                await CleanAsync("끝난 로그인 기록", () => accounts.DeleteOldSessionsAsync(stoppingToken));
                await CleanAsync("올리다 만 저장 파일", () => Task.FromResult(saves.DeleteAbandoned(AbandonedBefore)));
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // 서버가 꺼지는 중
        }
    }

    // 지금 올리는 중인 파일을 지우지 않도록 설정을 잘못 적어도 1시간은 남긴다.
    private DateTime AbandonedBefore => time.GetUtcNow().UtcDateTime.AddHours(-Math.Max(1, worldOptions.Value.AbandonedUploadHours));

    private async Task CleanAsync(string what, Func<Task<int>> delete)
    {
        try
        {
            var deleted = await delete();
            if (deleted > 0)
            {
                logger.LogInformation("{What} {Count}개를 지웠습니다.", what, deleted);
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // 여기서 예외가 새면 서버 전체가 멈춘다. 정리는 급하지 않으니 다음 날 다시 한다.
            logger.LogWarning(e, "{What}을(를) 지우지 못했습니다. 내일 다시 시도합니다.", what);
        }
    }
}
