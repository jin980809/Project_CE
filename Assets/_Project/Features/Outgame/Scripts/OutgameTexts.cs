using System.Collections.Generic;
using ProjectCE.Core.Api;

namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 화면 문구. 실패 코드 → 사용자에게 보일 문구. 진짜 문구는 UX 기획이 정하면 여기만 바꾼다.
    /// 진짜 화면(uGUI)과 개발용 화면(IMGUI)이 같이 쓴다.
    /// </summary>
    public static class OutgameTexts
    {
        private static readonly Dictionary<string, string> ErrorTexts = new Dictionary<string, string>
        {
            [ApiErrorCodes.NetworkError] = "서버에 연결할 수 없습니다.",
            [ApiErrorCodes.RateLimited] = "요청이 너무 많습니다. 잠시 뒤 다시 시도하세요.",
            // 비밀번호 칸의 한글은 영어로 바꿔 주므로(OutgameView), 남는 흔한 실수는 Caps Lock이다.
            [ApiErrorCodes.LoginFailed] = "아이디 또는 비밀번호가 틀렸습니다. Caps Lock이 켜져 있지 않은지 확인해 주세요.",
            [ApiErrorCodes.LoginIdInvalid] = "아이디는 영문 소문자로 시작하는 4~20자(소문자·숫자·_)입니다.",
            [ApiErrorCodes.LoginIdTaken] = "이미 있는 아이디입니다.",
            [ApiErrorCodes.PasswordInvalid] = "비밀번호는 영문·숫자·기호 8~64자입니다. (한글·공백 불가)",
            [ApiErrorCodes.RecoveryFailed] = "아이디 또는 복구 코드가 틀렸습니다.",
            [ApiErrorCodes.SessionReplaced] = "다른 곳에서 같은 계정으로 로그인해 로그아웃되었습니다.",
            [ApiErrorCodes.SessionExpired] = "로그인이 만료됐습니다. 다시 로그인하세요.",
            [ApiErrorCodes.Unauthorized] = "다시 로그인하세요.",
            [ApiErrorCodes.NicknameInvalid] = "닉네임은 2글자 이상, 한글 8자(영문 16자) 이하입니다.",
            [ApiErrorCodes.NicknameTaken] = "이미 사용 중인 닉네임입니다.",
            [ApiErrorCodes.NicknameProfanity] = "쓸 수 없는 단어가 들어 있습니다.",
            [ApiErrorCodes.RoomNameInvalid] = "쓸 수 없는 방 이름입니다.",
            [ApiErrorCodes.RoomPasswordInvalid] = "쓸 수 없는 방 비밀번호입니다.",
            [ApiErrorCodes.RoomNotFound] = "방이 닫혔거나 없습니다.",
            [ApiErrorCodes.RoomPasswordWrong] = "방 비밀번호가 틀렸습니다.",
            [ApiErrorCodes.RoomFull] = "방이 가득 찼습니다.",
            [ApiErrorCodes.WorldLimitReached] = "섬은 3개까지 만들 수 있습니다.",
            [ApiErrorCodes.WorldNameInvalid] = "쓸 수 없는 월드 이름입니다.",
            [OutgameErrors.HostStartFailed] = "방을 열지 못했습니다. 유니티 에디터나 다른 게임 창이 켜져 있으면 끄고 다시 시도해 주세요.",
            [OutgameErrors.Disconnected] = "방장과 연결이 끊겼습니다.",
            [OutgameErrors.ServerConfigMissing] = "서버 설정 파일이 없어 로그인할 수 없습니다. 게임 폴더에 Config 폴더가 있는지 확인해 주세요.",
            [OutgameErrors.InputRequired] = "입력칸을 채워 주세요.",
            [OutgameErrors.PasswordMismatch] = "비밀번호 확인이 비밀번호와 다릅니다.",
            [OutgameErrors.NicknameSame] = "지금 쓰는 닉네임과 같습니다.",
            [OutgameErrors.WorldCannotOpen] = "이 월드는 지금 게임 버전에서 열 수 없습니다. (자세한 이유는 Console)",
        };

        /// <summary>같은 공유기용 포트를 못 열어 인터넷(EOS)으로만 방을 열었을 때.</summary>
        public static string LanBlockedNotice(ushort port) =>
            $"{port}번 포트를 다른 프로그램(유니티 에디터 등)이 쓰고 있어 인터넷 연결로만 방을 열었어요. 들어오는 데는 문제없어요.";

        public static string Error(string code) =>
            code != null && ErrorTexts.TryGetValue(code, out var text) ? text : "문제가 생겼습니다.";
    }
}
