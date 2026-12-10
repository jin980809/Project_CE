namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 단계. 단계 사이의 순서는 <see cref="OutgameFlow"/> 한곳에서만 정한다.
    ///
    /// 메인화면 → 멀티플레이 ┬ 참여하기(방 목록) ─────────────────────────┐
    ///                       └ 방 생성하기(월드 선택·생성, 방 설정) → 방 열기 ┴→ 대기실(커마, 준비) → 인게임
    /// 출발 뒤에 들어온 사람도 대기실을 거친다. (준비하면 바로 합류)
    /// </summary>
    public enum OutgameStep
    {
        /// <summary>로그인·가입.</summary>
        Login,

        /// <summary>비밀번호 찾기 (복구 코드로 재설정).</summary>
        PasswordReset,

        /// <summary>닉네임이 없는 계정만 거친다.</summary>
        Nickname,

        /// <summary>메인화면: 싱글플레이(나중에), 멀티플레이, 설정, 로그아웃, 게임 종료.</summary>
        MainMenu,

        /// <summary>설정: 닉네임 바꾸기, 계정 삭제. (소리·화면은 나중에)</summary>
        Settings,

        /// <summary>멀티플레이: 참여하기, 방 생성하기.</summary>
        Multiplayer,

        /// <summary>참여하기: 열린 방 목록.</summary>
        Join,

        /// <summary>방 생성하기: 내 월드 선택·만들기·삭제, 방 이름, 공개/비공개.</summary>
        CreateRoom,

        /// <summary>대기실: 커마, 준비, 방장 출발.</summary>
        WaitingRoom,

        /// <summary>인게임. 지금은 자리만 있다. (인게임 네트워크가 정해지면 씬 전환을 붙임)</summary>
        InGame,
    }
}
