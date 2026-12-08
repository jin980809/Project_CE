namespace ProjectCE.Core
{
    /// <summary>items.json의 category 칸. 표에는 소문자(material, tool …)로 적습니다.</summary>
    /// <remarks>에셋에 번호로 저장되므로 새 분류는 항상 맨 뒤에 추가합니다.</remarks>
    public enum ItemCategory
    {
        Misc,
        Material,
        Tool,
        Equipment,
        Food,
        Drink,
        Placeable,
    }
}
