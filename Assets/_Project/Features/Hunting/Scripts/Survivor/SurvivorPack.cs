using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 생존자가 늘 메고 있는 배낭(12-23 요청서). 여행복처럼 몸 뼈에 묶고, 도구를 거는 자리를 가슴 뼈 기준으로 알려 준다.
    /// 자리는 기준 자세(팔을 벌린 바인드 포즈)에서 발밑을 원점으로 잰 값이라, 가슴이 숙거나 돌면 배낭과 함께 움직인다.
    /// </summary>
    public sealed class SurvivorPack : MonoBehaviour
    {
        const string ResourcePath = "Player/CE_Backpack", RollMaterial = "Player colour";
        internal const string ObjectName = "Backpack";
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        readonly List<Mesh> meshes = new List<Mesh>();
        readonly List<SkinnedMeshRenderer> renderers = new List<SkinnedMeshRenderer>();
        Transform chest;
        // 기준 자세의 모델 공간(발밑 원점) → 가슴 뼈 공간.
        Matrix4x4 toChest;
        Color? rollColor;
        bool hidden;

        /// <summary>root 밑 생존자의 배낭. 없으면 null.</summary>
        public static SurvivorPack Of(Transform root) => root != null ? root.GetComponentInChildren<SurvivorPack>(true) : null;

        /// <summary>배낭을 숨긴다(누우면 바닥·침대를 뚫으므로). 걸린 도구도 함께 숨겨야 한다.</summary>
        public bool Hidden
        {
            get => hidden;
            set
            {
                if (hidden == value) return;
                hidden = value;
                foreach (var renderer in renderers) renderer.enabled = !value;
            }
        }

        /// <summary>배낭 아래 돗자리 색. 멀리서도 누구인지 알아보게 이름표 색을 쓴다.</summary>
        public void SetRollColor(Color color)
        {
            if (rollColor == color) return;
            rollColor = color;
            var block = new MaterialPropertyBlock();
            foreach (var renderer in renderers)
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].name.StartsWith(RollMaterial)) continue;
                    renderer.GetPropertyBlock(block, i);
                    block.SetColor(BaseColor, color);
                    renderer.SetPropertyBlock(block, i);
                }
            }
        }

        /// <summary>기준 자세에서 잰 자리와 회전(앞 +z, 위 +y, 오른쪽 +x)이 지금 자세에서 어디인지.</summary>
        public void Place(Vector3 point, Quaternion turn, out Vector3 position, out Quaternion rotation)
        {
            var now = chest.localToWorldMatrix * toChest;
            position = now.MultiplyPoint3x4(point);
            rotation = now.rotation * turn;
        }

        void OnDestroy()
        {
            foreach (var mesh in meshes)
                if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
        }

        internal static void Wear(GameObject survivor)
        {
            if (survivor.transform.Find(ObjectName) != null) return;
            var body = survivor.GetComponentInChildren<SkinnedMeshRenderer>();
            if (body == null) return;
            int spine = System.Array.FindIndex(body.bones, b => b != null && SurvivorSkin.BoneKey(b.name) == "Spine2");
            if (spine < 0) return;
            var meshes = new List<Mesh>();
            var bound = new List<SkinnedMeshRenderer>();
            var model = SurvivorSkin.Bind(survivor, ResourcePath, ObjectName, meshes, bound);
            // 묶지 못했으면 도구는 예전 자리(HeldItemView·Archer의 기본 자리)에 멘다.
            if (model == null || bound.Count == 0) return;
            var pack = model.AddComponent<SurvivorPack>();
            pack.meshes.AddRange(meshes);
            pack.renderers.AddRange(bound);
            pack.chest = body.bones[spine];
            var chestAtRest = survivor.transform.worldToLocalMatrix * body.transform.localToWorldMatrix * body.sharedMesh.bindposes[spine].inverse;
            pack.toChest = chestAtRest.inverse;
        }
    }
}
