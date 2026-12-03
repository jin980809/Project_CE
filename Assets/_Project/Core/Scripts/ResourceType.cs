namespace ProjectCE.Core
{
    /// <summary>건설·응급 처치에 쓰는 재료 종류. 인벤토리와 건설·사냥 기능이 같이 쓰도록 Core에 둡니다.</summary>
    /// <remarks>씬·에셋에 번호로 저장되므로 새 종류는 항상 맨 뒤에 추가합니다.</remarks>
    public enum ResourceType
    {
        Wood,
        Stone,
        Cloth,
        Herb,
    }
}
