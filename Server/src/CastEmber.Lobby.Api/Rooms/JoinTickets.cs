using System.Collections.Concurrent;
using System.Security.Cryptography;
using CastEmber.Lobby.Api.Accounts;
using Microsoft.Extensions.Options;

namespace CastEmber.Lobby.Api.Rooms;

/// <summary>
/// 참가표(A1). 방에 참가하면 받고, 방장 PC에 Mirror로 접속할 때 내민다. 방장은 로비 API로 확인해 누가 들어왔는지(계정) 안다.
///
/// 왜 메모리에만 두나: 참가표는 수십 분짜리라 서버를 다시 켜면 그 사이 참가하던 사람만 다시 참가하면 된다.
/// DB 테이블이나 서명용 비밀 값을 새로 두지 않아도 된다. 로비 서버는 EC2 한 대에서 한 프로세스로 돈다.
///
/// 같은 방·같은 계정이면 만료 전까지 여러 번 확인할 수 있다: 대기실에서 기다리다 섬으로 넘어가거나, 접속을 다시 시도할 때 쓴다.
/// 같은 계정이 두 번 들어오는 것은 방장이 막는다.
/// </summary>
public sealed class JoinTickets(IOptions<RoomOptions> options, TimeProvider time)
{
    private sealed record Entry(long RoomId, long AccountId, string Nickname, DateTimeOffset ExpiresAt);

    // 원문은 참가자에게만 주고, 여기에는 해시로 둔다(로그인 토큰과 같은 방식).
    private readonly ConcurrentDictionary<string, Entry> _entries = new();
    private DateTimeOffset _nextSweep;

    /// <summary>참가표를 만든다. 원문을 돌려준다.</summary>
    public string Issue(long roomId, long accountId, string nickname)
    {
        Sweep();
        var ticket = SecretTokens.CreateSessionToken();
        var expires = time.GetUtcNow().AddSeconds(Math.Max(1, options.Value.TicketSeconds));
        _entries[Key(ticket)] = new Entry(roomId, accountId, nickname, expires);
        return ticket;
    }

    /// <summary>그 방의 살아 있는 참가표면 (계정 번호, 닉네임). 아니면 null.</summary>
    public (long AccountId, string Nickname)? Find(long roomId, string? ticket)
    {
        if (string.IsNullOrEmpty(ticket) || !_entries.TryGetValue(Key(ticket), out var entry)) return null;
        if (entry.ExpiresAt <= time.GetUtcNow())
        {
            _entries.TryRemove(Key(ticket), out _);
            return null;
        }

        return entry.RoomId == roomId ? (entry.AccountId, entry.Nickname) : null;
    }

    private static string Key(string ticket) => Convert.ToHexString(SecretTokens.HashSessionToken(ticket));

    // 만료된 것을 가끔 지운다(쌓이지 않게).
    private void Sweep()
    {
        var now = time.GetUtcNow();
        if (now < _nextSweep) return;
        _nextSweep = now.AddMinutes(1);
        foreach (var pair in _entries)
        {
            if (pair.Value.ExpiresAt <= now) _entries.TryRemove(pair.Key, out _);
        }
    }
}
