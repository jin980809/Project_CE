using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 시설을 설치하는 동안 그 자리에 보이는 모습: 옅은 가이드 모델 + 그 안에서 부품(돌·장작·기둥)이 하나씩 생기는 진짜 모델.
    /// 12-23 사용자: 바닥부터 차오르던 것을 부품별로 바꿨다. 모델이 한 덩어리라 부품으로 못 나눌 때만 예전처럼 차오른다(InstallFill 셰이더).
    /// 내 설치(FacilityPlacement)와 다른 사람의 설치(로컬 멀티의 NetworkSurvivor)가 같은 모습을 쓰도록 따로 뺐다(12-08).
    /// 진행 막대·안내 글자는 여기 없다(내 화면에서만 FacilityPlacement가 그림).
    /// </summary>
    public sealed class FacilityInstallView
    {
        private const string FillShader = "Shared/Shaders/InstallFill";
        // 높이가 길이의 이 비율보다 낮으면(눕힌 통나무 묶음) 위로 차는 것이 보이지 않으므로 긴 쪽으로 채운다.
        private const float FlatRatio = .2f;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int FillPlaneId = Shader.PropertyToID("_FillPlane");
        // 가이드(옅게)와, 원래 재질이 없는 모양을 채울 나무색. 가이드는 초록 계열이어야 건설 쪽 미리보기도 초록 재질을 고른다.
        private static readonly Color Outline = new Color(.8f, 1f, .9f, .22f);
        private static readonly Color Wood = new Color(.86f, .7f, .48f, 1f);

        private GameObject _outline;
        private GameObject _filling;
        private readonly List<Material> _materials = new List<Material>();
        private Vector3 _axis = Vector3.up;
        private float _from, _to;
        // 낮은 것부터 놓이는 순서. 둘보다 적으면 나누지 못한 것이다.
        private readonly MeshPieces _pieces = new MeshPieces();

        /// <summary>outline이 있으면(놓기 미리보기) 그것을 가이드로 쓰고, 없으면 새로 만든다.</summary>
        public FacilityInstallView(IFacilityBuilder builder, Vector3 spot, Quaternion rotation, GameObject outline = null)
        {
            _outline = outline != null ? outline : builder.BuildGhost();
            _outline.SetActive(true);
            _outline.transform.SetPositionAndRotation(spot, rotation);
            builder.SetGhostColor(_outline, Outline);

            if (builder is IFacilityInstallWork work && !work.ShowsProgress) return;
            // 셰이더를 못 찾으면 가이드만 보인다.
            var shader = Resources.Load<Shader>(FillShader);
            if (shader == null) return;
            // 같은 모양을 같은 자리에 하나 더 만들어, 찬 높이까지만 보이게 한다.
            _filling = builder.BuildGhost();
            _filling.transform.SetPositionAndRotation(spot, rotation);
            Paint(_filling, shader);
            _pieces.Split(_filling);
            Measure(_filling);
            SetProgress(0f);
        }

        /// <summary>진행 막대와 같은 비율(0~1)까지 채운다.</summary>
        public void SetProgress(float progress)
        {
            if (_filling == null) return;
            progress = Mathf.Clamp01(progress);
            _filling.SetActive(progress > 0f);
            bool parts = _pieces.Count > 1;
            // 마지막 부품도 다 되기 조금 전에 놓여, 완성품으로 바뀔 때 갑자기 생기지 않는다.
            if (parts) _pieces.Show(Mathf.FloorToInt(progress * (_pieces.Count + 1)));
            var plane = new Vector4(_axis.x, _axis.y, _axis.z, parts ? _to + 1f : Mathf.Lerp(_from, _to, progress));
            foreach (var material in _materials) material.SetVector(FillPlaneId, plane);
        }

        public void Dispose()
        {
            if (_outline != null) Object.Destroy(_outline);
            if (_filling != null) Object.Destroy(_filling);
            _outline = null;
            _filling = null;
            _pieces.Dispose();
            foreach (var material in _materials) if (material != null) Object.Destroy(material);
            _materials.Clear();
        }

        // 채울 방향과 시작·끝 위치를 실제로 보이는 모양에서 잰다.
        private void Measure(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            Span(renderers, Vector3.up, out _from, out _to);
            Vector3 right = root.transform.right, forward = root.transform.forward;
            Span(renderers, right, out float rightFrom, out float rightTo);
            Span(renderers, forward, out float forwardFrom, out float forwardTo);
            bool alongRight = rightTo - rightFrom > forwardTo - forwardFrom;
            if (_to - _from < Mathf.Max(rightTo - rightFrom, forwardTo - forwardFrom) * FlatRatio)
            {
                _axis = alongRight ? right : forward;
                _from = alongRight ? rightFrom : forwardFrom;
                _to = alongRight ? rightTo : forwardTo;
            }
            // 끝까지 찼을 때 맨 끝 면이 계산 오차로 잘리지 않게.
            _to += .01f;
        }

        private static void Span(Renderer[] renderers, Vector3 axis, out float from, out float to)
        {
            from = float.MaxValue;
            to = float.MinValue;
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled) continue;
                var bounds = renderer.localBounds;
                var matrix = renderer.localToWorldMatrix;
                float center = Vector3.Dot(matrix.MultiplyPoint3x4(bounds.center), axis);
                var half = bounds.extents;
                float reach = Mathf.Abs(Vector3.Dot(matrix.MultiplyVector(new Vector3(half.x, 0f, 0f)), axis))
                    + Mathf.Abs(Vector3.Dot(matrix.MultiplyVector(new Vector3(0f, half.y, 0f)), axis))
                    + Mathf.Abs(Vector3.Dot(matrix.MultiplyVector(new Vector3(0f, 0f, half.z)), axis));
                from = Mathf.Min(from, center - reach);
                to = Mathf.Max(to, center + reach);
            }
            if (from > to) from = to = 0f;
        }

        // 원래 모델 재질의 색과 무늬를 옮겨 칠한다. 원래 재질이 없는 모양은 나무색.
        // 모닥불의 빛 반경 원판(재질 이름 Faint)은 가이드에만 남기고 차오르는 쪽에서는 끈다.
        private void Paint(GameObject root, Shader shader)
        {
            var copies = new Dictionary<Material, Material>();
            Material wood = null;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var shown = renderer.sharedMaterial;
                if (shown == null || shown.name == "Faint")
                {
                    renderer.enabled = false;
                    continue;
                }
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var originals = PreviewSource.Of(renderer);
                var materials = new Material[originals != null ? originals.Length : renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    if (originals == null)
                    {
                        if (wood == null) wood = NewMaterial(shader, Wood, null, null);
                        materials[i] = wood;
                        continue;
                    }
                    var source = originals[i];
                    if (!copies.TryGetValue(source, out var copy))
                    {
                        var color = source.HasProperty(BaseColorId) ? source.GetColor(BaseColorId) : Wood;
                        var map = source.HasProperty(BaseMapId) ? source.GetTexture(BaseMapId) : null;
                        copy = NewMaterial(shader, color, map, source);
                        copies.Add(source, copy);
                    }
                    materials[i] = copy;
                }
                renderer.sharedMaterials = materials;
            }
        }

        private Material NewMaterial(Shader shader, Color color, Texture map, Material source)
        {
            var material = new Material(shader) { name = "InstallFill" };
            material.SetColor(BaseColorId, color);
            if (map != null)
            {
                material.SetTexture(BaseMapId, map);
                material.SetTextureScale(BaseMapId, source.GetTextureScale(BaseMapId));
                material.SetTextureOffset(BaseMapId, source.GetTextureOffset(BaseMapId));
            }
            _materials.Add(material);
            return material;
        }
    }
}
