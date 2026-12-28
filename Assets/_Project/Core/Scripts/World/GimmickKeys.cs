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

        /// <summary>우두머리 늑대가 잃은 체력(%, 0 = 가득). 참가자 화면의 보스 체력 바에 쓴다(12-17).</summary>
        public const string WolfAlphaHurt = "wolfden.alphaHurt";

        /// <summary>늑대 굴 순찰 늑대를 잡은 수(누적). 12마리를 모두 잡으면 더 나오지 않는다(12-17).</summary>
        public const string WolfPatrolKilled = "wolfden.patrolKilled";

        /// <summary>늑대 굴에 처음 둔 새끼 늑대 수. 아직 두지 않았으면 0. 한 번 정하면 인원이 바뀌어도 그대로 쓴다(12-28).</summary>
        public const string WolfPupsPlaced = "wolfden.pupsPlaced";

        /// <summary>잡은 새끼 늑대 수(누적). 섬을 다시 열어도 잡은 만큼은 나오지 않는다(12-28).</summary>
        public const string WolfPupsKilled = "wolfden.pupsKilled";
    }
}
