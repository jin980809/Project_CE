using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>도끼로 회수하려고 바라보는 동안 시설을 붉게 물들인다(작업대·상자와 같은 색).</summary>
    static class PropTint
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color Red = new Color(1f, .25f, .2f);
        static MaterialPropertyBlock block;

        public static void Set(GameObject root, bool on)
        {
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!on)
                {
                    renderer.SetPropertyBlock(null);
                    continue;
                }
                var material = renderer.sharedMaterial;
                var own = material != null && material.HasProperty(BaseColorId) ? material.GetColor(BaseColorId) : Color.white;
                var color = Color.Lerp(own, Red, .6f);
                block.SetColor(BaseColorId, color);
                block.SetColor(ColorId, color);
                renderer.SetPropertyBlock(block);
            }
        }
    }
}
