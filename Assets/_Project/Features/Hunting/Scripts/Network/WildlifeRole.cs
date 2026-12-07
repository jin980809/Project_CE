namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 이 PC에서 동물을 누가 움직이는지. 로컬 멀티가 IslandField.Start 전에 정한다(기본은 혼자).
    /// - Solo: 혼자 플레이. 예전과 똑같다.
    /// - Host: 방장. 동물을 만들고 움직이고 맞았는지 판정한다. 다른 참가자 위치도 보고 움직인다.
    /// - Remote: 참가자. 방장이 보낸 동물만 두고, 위치를 따라가기만 한다. 맞힌 것은 방장에게 알린다.
    /// </summary>
    public enum WildlifeRole
    {
        Solo,
        Host,
        Remote,
    }
}
