namespace ProjectCE.Features.Outgame
{
    /// <summary>
    /// 아웃게임 단계. 단계 사이의 순서는 <see cref="OutgameFlow"/> 한곳에서만 정한다.
    ///
    /// 로그인(회원가입·비밀번호 재설정 팝업) → (닉네임 없으면 닉네임) → 타이틀
    /// 타이틀 → 플레이 로비(방 목록) ┬ 방 참가 ─────────────────────────────┐
    ///                               └ 로비 생성하기 팝업(내 섬 고르기, 방 설정) → 만들기 ┴→ 대기실 → 인게임
    /// 혼자 할 때도 방을 만들어 바로 출발한다(싱글·멀티 통합, 와이어프레임 7p).
    /// 이미 출발한 방이면 대기실에서 섬 준비를 끝낸 뒤 혼자 섬으로 간다.
    /// </summary>
    public enum OutgameStep
    {
        /// <summary>로그인·가입.</summary>
        Login,

        /// <summary>회원가입 (아이디, 비밀번호, 비밀번호 확인). 가입하면 복구 코드 팝업.</summary>
        Register,

        /// <summary>비밀번호 재설정 (복구 코드로). 로그인 화면 위 팝업.</summary>
        PasswordReset,

        /// <summary>닉네임이 없는 계정만 거친다.</summary>
        Nickname,

        /// <summary>타이틀: 닉네임, 플레이, 설정, 로그아웃, 게임종료.</summary>
        MainMenu,

        /// <summary>설정: 닉네임 바꾸기, 계정 삭제. (소리·화면은 나중에)</summary>
        Settings,

        /// <summary>플레이 로비: 열린 방 목록, 로비 생성하기.</summary>
        Join,

        /// <summary>로비 생성하기 팝업(플레이 로비 위): 내 섬 3칸 고르기·만들기·삭제, 방 이름, 공개/비공개.</summary>
        CreateRoom,

        /// <summary>대기실: 커마, 준비, 방장 출발.</summary>
        WaitingRoom,

        /// <summary>인게임. 지금은 자리만 있다. (인게임 네트워크가 정해지면 씬 전환을 붙임)</summary>
        InGame,
    }
}
