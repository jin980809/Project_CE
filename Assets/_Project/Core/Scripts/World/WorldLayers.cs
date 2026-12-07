namespace ProjectCE.Core
{
    /// <summary>
    /// 여러 기능이 같이 쓰는 물리 레이어 번호. 사냥(동물 이동·화살·카메라)이 지면과 장애물을 레이어로 구분하기 때문에
    /// 섬 생성이 지형은 Ground, 나무·바위 같은 자연물은 Obstacle에 둡니다.
    /// 레이어 이름은 TagManager(ProjectSettings)에 아직 없어서 번호로만 씁니다. 이름을 붙이려면 팀 합의 후 바꾸세요.
    /// </summary>
    public static class WorldLayers
    {
        public const int Ground = 28;
        public const int Obstacle = 29;
        // 허리에 매단 사냥감 끈의 물리 몸통. Belt가 다른 레이어와 충돌하지 않게 설정합니다.
        public const int Carried = 30;
    }
}
