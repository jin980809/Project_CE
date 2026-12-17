namespace ProjectCE.Features.Hunting
{
    /// <summary>네트워크로 맞추는 동물 종류. 나무 위 다람쥐·새는 시드 섬에 없어 맞추지 않는다.</summary>
    public enum WildlifeKind : byte
    {
        Rabbit,
        Rat,
        Boar,
        // 뒤에 붙였다(이미 쓰는 번호가 바뀌지 않게).
        Wolf,
        Deer,
        // 늑대 굴 새끼 늑대(GDD 4-1, 12-16).
        WolfPup,
    }
}
