namespace ProjectCE.Core
{
    /// <summary>
    /// <see cref="GimmickStates"/>의 키. 여러 기능(섬 생성·사냥·탈출)이 같은 값을 읽으므로 한곳에 둔다.
    /// 저장 파일에 그대로 들어가므로 한 번 정한 문자열은 바꾸지 않는다.
    /// </summary>
    public static class GimmickKeys
    {
        /// <summary>박치기 바위를 멧돼지가 들이받은 횟수.</summary>
        public const string RamRockHits = "ramrock.hits";

        /// <summary>박치기 바위 둥지가 떨어졌으면 1.</summary>
        public const string RamRockDropped = "ramrock.dropped";

        /// <summary>늑대 굴 우두머리를 잡았으면 1. 그 전에는 굴 안 연료통을 들 수 없다.</summary>
        public const string WolfAlphaKilled = "wolfden.alphaKilled";

        /// <summary>지금 살아 있는 우두머리 늑대의 동물 번호(참가자 화면에서 같은 늑대를 우두머리 모습으로 보이게). 없으면 0.</summary>
        public const string WolfAlphaId = "wolfden.alphaId";
    }
}
