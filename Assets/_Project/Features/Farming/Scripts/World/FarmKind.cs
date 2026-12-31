namespace ProjectCE.Features.Farming
{
    /// <summary>섬에 놓이는 농사·목축 물건의 종류. 멀티에서 번호로 보내므로 순서를 바꾸지 않는다.</summary>
    public enum FarmKind : byte
    {
        /// <summary>괭이로 간 밭 한 칸(1m).</summary>
        Plot,
        /// <summary>들에 저절로 난 작물.</summary>
        WildCrop,
        Trough,
    }
}
