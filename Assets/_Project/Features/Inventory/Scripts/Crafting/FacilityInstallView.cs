using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 시설을 설치하는 동안 그 자리에 보이는 모습: 옅은 윤곽 + 바닥에서 위로 차오르는 나무색 부분.
    /// 내 설치(FacilityPlacement)와 다른 사람의 설치(로컬 멀티의 NetworkSurvivor)가 같은 모습을 쓰도록 따로 뺐다(12-08).
    /// 진행 막대·안내 글자는 여기 없다(내 화면에서만 FacilityPlacement가 그림).
    /// </summary>
    public sealed class FacilityInstallView
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        // 윤곽(옅게)과 차오르는 부분(나무색). 윤곽은 초록 계열이어야 건설 쪽 미리보기도 초록 재질을 고른다.
        private static readonly Color Outline = new Color(.8f, 1f, .9f, .22f);
        private static readonly Color Filling = new Color(.86f, .7f, .48f, .9f);

        private GameObject _outline;
        private GameObject _filling;
        private readonly List<Material> _materials = new List<Material>();

        /// <summary>outline이 있으면(놓기 미리보기) 그것을 윤곽으로 쓰고, 없으면 새로 만든다.</summary>
        public FacilityInstallView(IFacilityBuilder builder, Vector3 spot, Quaternion rotation, GameObject outline = null)
        {
            _outline = outline != null ? outline : builder.BuildGhost();
            _outline.SetActive(true);
            _outline.transform.SetPositionAndRotation(spot, rotation);
            builder.SetGhostColor(_outline, Outline);

            // 같은 모양을 하나 더 만들어 나무색으로 칠하고, 바닥에서 위로 늘인다.
            _filling = builder.BuildGhost();
            _filling.transform.SetPositionAndRotation(spot, rotation);
            Paint(_filling);
            SetProgress(0f);
        }

        /// <summary>미리보기는 바닥 자리를 원점으로 만들어져 있어서, 세로로만 늘이면 바닥에서 위로 차오른다.</summary>
        public void SetProgress(float progress)
        {
            if (_filling == null) return;
            float height = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
            _filling.SetActive(height > .01f);
            _filling.transform.localScale = new Vector3(1f, Mathf.Max(.01f, height), 1f);
        }

        public void Dispose()
        {
            if (_outline != null) Object.Destroy(_outline);
            if (_filling != null) Object.Destroy(_filling);
            _outline = null;
            _filling = null;
            foreach (var material in _materials) if (material != null) Object.Destroy(material);
            _materials.Clear();
        }

        // 시설마다 미리보기 재질이 달라서(공유 재질도 있음) 복사해 나무색으로 칠한다.
        // 모닥불의 빛 반경 원판(재질 이름 Faint)은 윤곽에만 남기고 차오르는 쪽에서는 끈다.
        private void Paint(GameObject root)
        {
            var copies = new Dictionary<Material, Material>();
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var source = renderer.sharedMaterial;
                if (source == null) continue;
                if (source.name == "Faint")
                {
                    renderer.enabled = false;
                    continue;
                }
                if (!copies.TryGetValue(source, out var copy))
                {
                    copy = new Material(source);
                    if (copy.HasProperty(BaseColorId)) copy.SetColor(BaseColorId, Filling);
                    if (copy.HasProperty(ColorId)) copy.SetColor(ColorId, Filling);
                    copies.Add(source, copy);
                    _materials.Add(copy);
                }
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++) materials[i] = copy;
                renderer.sharedMaterials = materials;
            }
        }
    }
}
