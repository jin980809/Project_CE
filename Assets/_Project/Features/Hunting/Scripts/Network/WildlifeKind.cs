namespace ProjectCE.Features.Hunting
{
    /// <summary>네트워크로 맞추는 동물 종류. 나무 위 다람쥐는 시드 섬에 없어 맞추지 않는다.</summary>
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
        // 사슴 무리의 수사슴(예전 CastEmber 사슴 모델), 박치기 바위 서식지의 대머리 멧돼지(12-17).
        Stag,
        BaldBoar,
        // 먼바다 상어(12-17 플레이테스트: 사람마다 다른 상어가 보여서 방장 기준으로 맞춤).
        Shark,
        // 나뭇가지에 앉는 새(12-22 기획 C36).
        Bird,
        // 야생 닭(12-23).
        Chicken,
    }
}
