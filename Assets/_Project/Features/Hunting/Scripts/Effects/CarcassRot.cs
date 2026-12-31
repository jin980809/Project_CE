using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 썩는 사체 하나의 모습(12-31): 시간이 지날수록 몸이 어둡고 푸르죽죽해진다.
    /// HitFlash처럼 렌더러의 재질 목록 끝에 곱하기 재질을 하나 붙인다. 짐승마다 재질이 달라도 같은 방법으로 된다.
    /// </summary>
    public sealed class CarcassRot : System.IDisposable
    {
        const string ShaderResource = "Hunting/Shaders/CarcassRot";
        static readonly int ColorId = Shader.PropertyToID("_RotColor");
        static readonly Color Rotten = new Color(.36f, .36f, .24f);
        // 이만큼 달라졌을 때만 색을 다시 넣는다.
        const float Step = .01f;

        readonly Material material;
        float shown;

        public CarcassRot(Transform body)
        {
            var shader = Resources.Load<Shader>(ShaderResource);
            if (shader == null) return;
            material = new Material(shader) { name = "CarcassRot" };
            // 몸에 박힌 화살·창은 썩지 않으므로 스킨 메시가 있으면 그것만 칠한다.
            Renderer[] parts = body.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            if (parts.Length == 0) parts = body.GetComponentsInChildren<MeshRenderer>(true);
            foreach (var part in parts)
            {
                var materials = new List<Material>(part.sharedMaterials) { material };
                part.sharedMaterials = materials.ToArray();
            }
        }

        /// <summary>0(신선) ~ 1(다 썩음).</summary>
        public void Show(float amount)
        {
            if (material == null || Mathf.Abs(amount - shown) < Step) return;
            shown = amount;
            material.SetColor(ColorId, new Color(Rotten.r, Rotten.g, Rotten.b, amount));
        }

        public void Dispose()
        {
            if (material != null) Object.Destroy(material);
        }
    }
}
