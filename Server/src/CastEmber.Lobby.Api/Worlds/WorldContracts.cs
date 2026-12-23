namespace CastEmber.Lobby.Api.Worlds;

// 월드 API 요청·응답 형식. JSON 이름은 camelCase로 나간다.
// 저장 파일 자체는 JSON이 아니라 gzip 바이트로 주고받고, 번호 같은 정보는 헤더(X-Save-Index 등)로 붙인다.

public sealed record CreateWorldRequest(string? Name);

/// <param name="SaveIndex">저장 번호. 로컬 저장본 번호와 비교해서 큰 쪽을 쓴다.</param>
/// <param name="Sha256">파일의 SHA-256(소문자 16진수). 내려받은 뒤 같은지 확인한다.</param>
/// <param name="DaysSurvived">이 저장본 기준 버틴 일수.</param>
public sealed record SaveInfo(long SaveIndex, long SizeBytes, string Sha256, int DaysSurvived, DateTimeOffset SavedAt);

/// <param name="Seed">섬 시드. 월드를 만들 때 서버가 정한다. 방장·참가자 모두 이 시드로 기본 섬을 만든다.</param>
/// <param name="GenVersion">마지막 저장본을 만든 섬 생성기 버전. 0이면 저장본 없음. 내 생성기 버전과 다르면 열지 않는다.</param>
/// <param name="DaysSurvived">클라우드에 올린 마지막 저장본 기준 버틴 일수.</param>
/// <param name="Latest">가장 최근 저장본. 아직 올린 적 없으면 null.</param>
/// <param name="Morning">그날 아침 저장본 (전원 기절 시 롤백용). 아직 없으면 null.</param>
/// <param name="Escaped">이 섬에서 탈출에 성공한 적이 있는지.</param>
public sealed record WorldSummary(
    long WorldId,
    string Name,
    long Seed,
    int GenVersion,
    int DaysSurvived,
    DateTimeOffset CreatedAt,
    SaveInfo? Latest,
    SaveInfo? Morning,
    bool Escaped);

/// <summary>저장 파일을 내려받을 때 서비스가 엔드포인트에 넘기는 값.</summary>
public sealed record SaveDownload(SaveInfo Info, Stream Content);
