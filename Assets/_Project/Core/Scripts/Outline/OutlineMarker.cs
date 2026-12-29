using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 가리킨 대상 하나에 흰 아웃라인을 붙인다(12-10). 기능마다 하나씩 들고, 대상이 바뀔 때 <see cref="Set"/>만 부르면 된다.
    /// 대상의 렌더러마다 같은 메시를 쓰는 자식 두 개(가림막·윤곽, <see cref="OutlineMaterials"/>)를 붙였다가 떼므로
    /// 원래 렌더러·재질은 건드리지 않는다. LODGroup이 있으면 가장 가까운 LOD만 쓴다.
    /// 12-11: 뼈로 움직이는 SkinnedMeshRenderer(짐승)도 된다. 사본이 같은 뼈를 써서 쓰러진 몸 모양 그대로 따라간다.
    /// </summary>
    public sealed class OutlineMarker
    {
        readonly List<GameObject> parts = new List<GameObject>();
        readonly List<Renderer> renderers = new List<Renderer>();
        readonly List<Renderer> lines = new List<Renderer>();
        MaterialPropertyBlock block;
        GameObject target;
        // 윤곽을 부풀리는 기준점(대상 기준 자리)과 마지막으로 재질에 준 월드 자리.
        Vector3 localCenter, shownCenter;
        static readonly int ColorId = Shader.PropertyToID("_Color"), WidthId = Shader.PropertyToID("_Width");
        Color? tint;
        float? thickness;

        /// <summary>지금 아웃라인을 붙인 대상. 없으면 null.</summary>
        public GameObject Target => target;

        /// <summary>
        /// next에 아웃라인을 붙인다(null이면 뗀다). 같은 대상이면 아무것도 하지 않아 매 프레임 불러도 된다.
        /// includeHidden이면 꺼 둔 렌더러도 쓴다(모양만 빌리는 사본에 아웃라인만 그릴 때).
        /// onBright이면 흰 선 바깥에 검은 테를 덧대고, 바닥에 붙은 아래쪽 선이 땅에 묻히지 않게 그린다(모닥불처럼 둘레가 하얗게 밝은 것).
        /// skip이 true인 렌더러는 뺀다(모닥불 미리보기의 넓은 빛 반경 원판처럼, 가림막이 되어 안쪽 윤곽을 지우는 것).
        /// </summary>
        public void Set(GameObject next, bool includeHidden = false, bool onBright = false, System.Predicate<Renderer> skip = null)
        {
            if (next == target && (next == null || parts.Count > 0 && parts[0] != null))
            {
                Follow();
                return;
            }
            Clear();
            if (next == null || !OutlineMaterials.Ready) return;
            target = next;
            Build(includeHidden, onBright, skip);
        }

        /// <summary>
        /// 대상이 옮겨졌으면 윤곽 기준점을 따라 옮긴다. 붙인 뒤 움직이는 대상(설치 미리보기)은 자리를 바꿀 때마다 부른다.
        /// 기준점이 처음 자리에 남으면 그 점이 카메라 뒤로 갈 때 셰이더가 윤곽을 부풀리지 못해 선이 통째로 사라진다(12-22).
        /// </summary>
        public void Follow()
        {
            if (target == null || lines.Count == 0) return;
            var center = target.transform.TransformPoint(localCenter);
            if ((center - shownCenter).sqrMagnitude < 1e-6f) return;
            shownCenter = center;
            foreach (var line in lines) if (line) Apply(line);
        }

        /// <summary>흰 선의 색을 바꾼다(놓을 수 없는 자리의 빨간 미리보기). null이면 원래 흰색. width를 주면 굵기(1080p 기준 픽셀)도 바꾼다. 검은 테와 가림막은 그대로.</summary>
        public void Tint(Color? color, float? width = null)
        {
            if (tint == color && thickness == width) return;
            tint = color;
            thickness = width;
            foreach (var line in lines) if (line) Apply(line);
        }

        void Apply(Renderer line)
        {
            block.Clear();
            block.SetVector(OutlineMaterials.CenterId, shownCenter);
            if (line.name == "Outline line")
            {
                if (tint.HasValue) block.SetColor(ColorId, tint.Value);
                if (thickness.HasValue) block.SetFloat(WidthId, thickness.Value);
            }
            line.SetPropertyBlock(block);
        }

        /// <summary>윤곽용으로 붙인 사본인지. 미리보기 색을 자식 전체에 칠할 때 사본(공용 윤곽 재질)까지 물들이지 않게 거른다.</summary>
        public static bool IsPart(Renderer renderer) =>
            renderer.name == "Outline mask" || renderer.name == "Outline edge" || renderer.name == "Outline line";

        public void Clear()
        {
            foreach (var part in parts) if (part) Object.Destroy(part);
            parts.Clear();
            lines.Clear();
            target = null;
            tint = null;
            thickness = null;
        }

        void Build(bool includeHidden, bool onBright, System.Predicate<Renderer> skip)
        {
            Collect(target, includeHidden, renderers);
            if (skip != null) renderers.RemoveAll(skip);
            if (renderers.Count == 0) return;
            var bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Count; i++) bounds.Encapsulate(renderers[i].bounds);
            block ??= new MaterialPropertyBlock();
            localCenter = target.transform.InverseTransformPoint(bounds.center);
            shownCenter = bounds.center;
            foreach (var r in renderers)
            {
                var mesh = r is SkinnedMeshRenderer skin ? skin.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                if (mesh == null) continue;
                var originals = r.sharedMaterials;
                Add(r, mesh, originals, "Outline mask", o => OutlineMaterials.For(o, true));
                if (onBright) Add(r, mesh, originals, "Outline edge", o => OutlineMaterials.OnBright(true));
                Add(r, mesh, originals, "Outline line", o => onBright ? OutlineMaterials.OnBright(false) : OutlineMaterials.For(o, false));
            }
        }

        void Add(Renderer source, Mesh mesh, Material[] originals, string name, System.Func<Material, Material> pick)
        {
            var go = new GameObject(name);
            go.hideFlags = HideFlags.DontSave;
            go.layer = source.gameObject.layer;
            go.transform.SetParent(source.transform, false);
            Renderer r;
            if (source is SkinnedMeshRenderer skin)
            {
                // 같은 뼈·기준 뼈를 쓰면 원래 몸과 똑같이 굽는다(래그돌로 쓰러진 자세 포함).
                var copy = go.AddComponent<SkinnedMeshRenderer>();
                copy.sharedMesh = mesh;
                copy.bones = skin.bones;
                copy.rootBone = skin.rootBone;
                copy.localBounds = skin.localBounds;
                copy.quality = skin.quality;
                copy.updateWhenOffscreen = skin.updateWhenOffscreen;
                for (int i = 0; i < mesh.blendShapeCount; i++) copy.SetBlendShapeWeight(i, skin.GetBlendShapeWeight(i));
                r = copy;
            }
            else
            {
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                r = go.AddComponent<MeshRenderer>();
            }
            var materials = new Material[Mathf.Max(1, mesh.subMeshCount)];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = pick(originals.Length > 0 ? originals[Mathf.Min(i, originals.Length - 1)] : null);
            r.sharedMaterials = materials;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            Apply(r);
            parts.Add(go);
            lines.Add(r);
        }

        // 아웃라인을 그릴 렌더러들(메시·스킨 메시). LODGroup이 있으면 가장 가까운 LOD 것만. 우리가 붙인 사본은 뺀다.
        static void Collect(GameObject root, bool includeHidden, List<Renderer> into)
        {
            into.Clear();
            HashSet<Renderer> near = null;
            var group = root.GetComponentInChildren<LODGroup>();
            if (group != null)
            {
                var lods = group.GetLODs();
                if (lods.Length > 0)
                {
                    near = new HashSet<Renderer>();
                    foreach (var r in lods[0].renderers) if (r) near.Add(r);
                }
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>(includeHidden))
            {
                if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
                if (IsPart(r)) continue;
                if (near != null && !near.Contains(r)) continue;
                if (!includeHidden && !r.enabled) continue;
                into.Add(r);
            }
        }
    }
}
