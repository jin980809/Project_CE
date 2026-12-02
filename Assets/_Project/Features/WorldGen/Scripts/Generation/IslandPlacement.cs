namespace ProjectCE.Features.WorldGen
{
    /// <summary>Unity 오브젝트와 분리한 시드 생성 결과. 좌표는 섬 루트 기준입니다.</summary>
    public sealed class IslandPlacement
    {
        public WorldPropKind Kind;
        public float X, Y, Z, Yaw, Scale = 1f, Clearance;
    }
}
