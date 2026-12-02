using System;
namespace ProjectCE.Features.WorldGen
{
    public sealed class IslandPond
    {
        public float X, Z, RadiusX, RadiusZ, WaterHeight, Depth;
        public float Phase, Bend, Detail;
        // 서로 다른 주기의 굴곡을 겹쳐 만과 돌출부를 만듭니다. 최대 반경은 기존 부지 안에 유지합니다.
        public float ShoreRadius(float angle) => 0.73f + 0.15f * (float)Math.Sin(2f * angle + Phase)
            + 0.08f * (float)Math.Sin(3f * angle + Bend) + 0.04f * (float)Math.Sin(5f * angle + Detail);
        public float Distance(float x, float z)
        {
            float dx = (x - X) / RadiusX, dz = (z - Z) / RadiusZ;
            return (float)Math.Sqrt(dx * dx + dz * dz) / ShoreRadius((float)Math.Atan2(dz, dx));
        }
        public bool Contains(float x, float z, float margin = 0f)
        {
            float dx = x - X, dz = z - Z;
            float angle = (float)Math.Atan2(dz / RadiusZ, dx / RadiusX);
            float shore = ShoreRadius(angle);
            return dx * dx / Math.Pow(RadiusX * shore + margin, 2) + dz * dz / Math.Pow(RadiusZ * shore + margin, 2) <= 1;
        }
    }
}
