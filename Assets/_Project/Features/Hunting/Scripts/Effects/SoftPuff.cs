using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>가장자리가 흐린 동그란 덩이 하나를 그리는 재질과 판. 연기·타격 먼지가 같이 쓴다. 만든 쪽이 Dispose한다.</summary>
    sealed class SoftPuff : System.IDisposable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        readonly Material material;
        readonly Texture2D soft;
        readonly Mesh mesh;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();

        /// <summary>queue: 그리는 순서(0이면 재질 기본값).</summary>
        public SoftPuff(string name, int queue = 0)
        {
            const int size = 32;
            soft = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = new Vector2((x + .5f) / size * 2 - 1, (y + .5f) / size * 2 - 1).magnitude;
                    float a = Mathf.SmoothStep(0, 1, 1 - d);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
            soft.SetPixels32(pixels);
            soft.Apply(false, true);
            material = CampfireBuilder.MakeTransparent(RuntimeMaterials.Lit);
            material.name = name;
            if (queue > 0) material.renderQueue = queue;
            material.SetTexture("_BaseMap", soft);
            material.SetFloat("_Smoothness", 0);
            // 앞면이 카메라를 보게 한 사각형. 빛은 위에서 받는 것으로 쳐서 보는 방향에 따라 어두워지지 않게 한다.
            mesh = new Mesh { name = name };
            mesh.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) };
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            var normal = new Vector3(0, .8f, -.6f);
            mesh.normals = new[] { normal, normal, normal, normal };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateBounds();
        }

        /// <summary>parent 아래에 꺼진 판 하나를 만든다.</summary>
        public Renderer Create(Transform parent)
        {
            var quad = new GameObject("Puff", typeof(MeshFilter), typeof(MeshRenderer));
            quad.transform.SetParent(parent, false);
            quad.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            quad.SetActive(false);
            return renderer;
        }

        /// <summary>판의 색과 짙기를 바꾼다.</summary>
        public void Tint(Renderer renderer, Color color)
        {
            block.SetColor(BaseColorId, color);
            renderer.SetPropertyBlock(block);
        }

        public void Dispose()
        {
            Object.Destroy(material);
            Object.Destroy(soft);
            Object.Destroy(mesh);
        }
    }
}
