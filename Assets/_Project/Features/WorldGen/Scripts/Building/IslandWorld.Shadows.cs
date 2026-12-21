using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.WorldGen
{
    // 눈에 잘 띄지 않는 그림자를 빼서 그림자 맵에 그리는 물체 수를 줄인다(12-21 렌더링 비용 측정: 그림자가 프레임당 4~6ms).
    public sealed partial class IslandWorld
    {
        // 이보다 작은 물체(조개·불가사리·줍는 돌)는 쿼터뷰에서 그림자가 몇 픽셀뿐이라 SSAO 음영만으로 충분하다(m, 가장 긴 변).
        private const float SmallShadowSize = 1f;

        /// <summary>작은 배치물의 그림자를 끈다. 돌을 FieldRock으로 바꾼 뒤에 불러야 한다. Play 중에만(씬에 배치된 원본은 그대로).</summary>
        private void DropSmallShadows()
        {
            if (!Application.isPlaying) return;
            foreach (var go in _objects.Values)
            {
                if (go == null) continue;
                var renderers = go.GetComponentsInChildren<MeshRenderer>(true);
                // 여러 조각으로 된 큰 물체에서 작은 조각만 그림자가 빠지지 않게 전체 크기로 본다.
                bool small = renderers.Length > 0;
                Bounds all = default;
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (i == 0) all = renderers[i].bounds;
                    else all.Encapsulate(renderers[i].bounds);
                }
                small &= Mathf.Max(all.size.x, all.size.y, all.size.z) < SmallShadowSize;
                if (!small) continue;
                foreach (var r in renderers) r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
    }
}
