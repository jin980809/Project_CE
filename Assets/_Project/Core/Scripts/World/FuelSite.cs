namespace ProjectCE.Core
{
    /// <summary>
    /// 연료통이 놓인 구조물(레벨 기획 L02 기준 섬 배치). 통 하나에 든 연료 양은 구조물마다 다르고, 탈출 기능이 이 값으로 양을 고른다.
    /// 번호로 저장·전송될 수 있으니 새 종류는 맨 뒤에 추가한다.
    /// </summary>
    public enum FuelSite
    {
        /// <summary>시작 안전 위치의 첫 연료통(금 간 통).</summary>
        Start,
        /// <summary>해안·작은 섬의 미량 연료통(금 간 통).</summary>
        Trace,
        BigTree,
        Cave,
        BoarHabitat,
        WolfHabitat,
        CliffPlateau,
    }
}
