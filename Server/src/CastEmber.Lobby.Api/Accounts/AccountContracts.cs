using System.Text.Json;

namespace CastEmber.Lobby.Api.Accounts;

// 클라이언트와 주고받는 요청·응답 형식. JSON 이름은 camelCase로 나간다. (예: LoginId → loginId)
// 이미 클라이언트가 쓰는 필드 이름은 바꾸지 않는다. 바꿔야 하면 새 필드를 추가한다.

public sealed record RegisterRequest(string? LoginId, string? Password);

/// <param name="RecoveryCode">비밀번호를 잊었을 때 쓰는 코드. 이때 한 번만 보여 주므로 클라이언트가 꼭 화면에 띄워야 한다.</param>
public sealed record RegisterResponse(long AccountId, string RecoveryCode);

public sealed record LoginRequest(string? LoginId, string? Password);

/// <param name="Token">이후 요청의 Authorization: Bearer 헤더에 넣는 값.</param>
public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt, AccountProfile Account);

/// <param name="Nickname">아직 정하지 않았으면 null. 클라이언트는 null이면 닉네임 설정 화면을 띄운다.</param>
/// <param name="Appearance">클라이언트가 정한 외형 JSON. 서버는 내용을 해석하지 않고 그대로 보관한다.</param>
public sealed record AccountProfile(long AccountId, string LoginId, string? Nickname, JsonElement? Appearance);

public sealed record SetNicknameRequest(string? Nickname);

public sealed record SetAppearanceRequest(JsonElement? Appearance);

public sealed record ResetPasswordRequest(string? LoginId, string? RecoveryCode, string? NewPassword);

/// <param name="RecoveryCode">새 복구 코드. 한 번 쓴 코드는 버리고 새로 발급한다.</param>
public sealed record ResetPasswordResponse(string RecoveryCode);

public sealed record DeleteAccountRequest(string? Password);

public sealed record NicknameCheckResponse(string Nickname, bool Available, string? Reason);
