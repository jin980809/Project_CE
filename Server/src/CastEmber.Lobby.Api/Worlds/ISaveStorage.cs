namespace CastEmber.Lobby.Api.Worlds;

/// <summary>
/// 저장 파일 보관소. 지금은 EC2 디스크(FileSaveStorage)를 쓰고, 나중에 S3로 바꿀 때 이 인터페이스만 새로 구현한다.
/// 파일 내용은 열어 보지 않는다. (압축·해제와 내용 해석은 방장 클라이언트가 한다)
/// </summary>
public interface ISaveStorage
{
    /// <summary>
    /// 받은 파일을 임시로 저장하면서 크기와 SHA-256을 잰다. 아직 저장본으로 보이지 않는다.
    /// maxBytes를 넘거나 gzip이 아니면 임시 파일을 지우고 ApiException을 던진다.
    /// </summary>
    Task<StagedSave> StageAsync(long worldId, Stream content, long maxBytes, CancellationToken ct);

    /// <summary>임시 파일을 slots 칸의 저장본으로 바꾼다. (같은 내용을 여러 칸에 둘 수 있다)</summary>
    Task CommitAsync(StagedSave staged, IReadOnlyCollection<SaveSlot> slots, CancellationToken ct);

    /// <summary>임시 파일을 버린다. (번호 확인에서 거절된 경우 등)</summary>
    void Discard(StagedSave staged);

    /// <summary>저장본을 읽는다. 파일이 없으면 null.</summary>
    Stream? OpenRead(long worldId, SaveSlot slot);

    /// <summary>월드의 저장 파일을 모두 지운다.</summary>
    void DeleteWorld(long worldId);

    /// <summary>beforeUtc보다 오래된 임시 파일(받는 도중 서버가 꺼져 남은 것)을 지우고 지운 개수를 돌려준다. 저장본은 건드리지 않는다.</summary>
    int DeleteAbandoned(DateTime beforeUtc);
}

/// <param name="TempPath">보관소 안에서만 쓰는 임시 위치.</param>
/// <param name="Sha256">소문자 16진수.</param>
public sealed record StagedSave(long WorldId, string TempPath, long SizeBytes, string Sha256);
