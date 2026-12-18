using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 서식지 표지 소품(부러진 나무, 파헤친 흙, 뼈, 발자국)을 세운다. 자리는 생성 데이터(IslandMap.Props)가 정한다.
    public sealed partial class IslandWorld
    {
        // 지면에 깔리는 자국이 지형 삼각형에 파묻히지 않게 띄우는 높이(m).
        private const float DecalLift = .03f;

        private void BuildSigns()
        {
            var root = new GameObject("HabitatSigns").transform;
            root.SetParent(_generated, false);
            var trees = new[] { LandmarkModels.FallenTree };
            var roots = new[] { LandmarkModels.Track("CE_BoarRoot_A_Mesh"), LandmarkModels.Track("CE_BoarRoot_B_Mesh"), LandmarkModels.Track("CE_BoarRoot_C_Mesh") };
            var paws = new[] { LandmarkModels.Track("CE_WolfPaw_A_Mesh"), LandmarkModels.Track("CE_WolfPaw_B_Mesh"), LandmarkModels.Track("CE_WolfPaw_C_Mesh") };
            var bones = new[] { WorldPropModels.Load("deer_bones"), WorldPropModels.Load("boar_bones") };
            var smallBones = new[] { WorldPropModels.Load("rabbit_bones"), WorldPropModels.Load("deer_bones") };
            foreach (var o in Map.Props)
            {
                GameObject[] set;
                float lift = 0f;
                switch (o.Kind)
                {
                    case IslandPropKind.FallenTree: set = trees; lift = -.1f; break;
                    case IslandPropKind.BoarRoot: set = roots; lift = DecalLift; break;
                    case IslandPropKind.WolfPaw: set = paws; lift = DecalLift; break;
                    case IslandPropKind.LargeBone: set = bones; break;
                    default: set = smallBones; break;
                }
                var prefab = set[o.Variant % set.Length];
                if (prefab == null) continue;
                var up = Quaternion.FromToRotation(Vector3.up, Map.Field.SampleNormal(o.Position.x, o.Position.z));
                var go = Place(prefab, root, o.Position + up * Vector3.up * lift, up * Quaternion.Euler(0f, o.Yaw, 0f), o.Scale);
                // 작은 소품이라 멀리서는 그리지 않게 장애물 레이어의 컬링 거리를 같이 쓴다.
                if (go != null) SetLayer(go.transform, WorldLayers.Obstacle);
            }
        }
    }
}
