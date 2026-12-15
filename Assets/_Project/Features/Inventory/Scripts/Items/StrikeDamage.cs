using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 찍다 만 나무·바위의 보이는 모양을 바꿔 끼운다(12-15). 원래 렌더러를 끄고 <see cref="StrikeShapes"/>로 만든 모양을 그 자리에 보인다.
    /// 만든 것은 원래 렌더러의 자식이라 자리·바람(모델 기준으로 흔들림)·찍을 때 흔들림이 그대로 이어진다.
    /// <see cref="ResourceNode"/>가 하나씩 들고, 다시 자라거나 쓰러지면 <see cref="Clear"/>로 원래대로 돌린다.
    /// </summary>
    internal sealed class StrikeDamage
    {
        private sealed class Copy
        {
            public Renderer Source;
            public TreeStumpBuilder.Part Whole, Shown;
            public GameObject Body;
            public MeshCollider Collider;
        }

        private readonly List<Copy> _copies = new List<Copy>();
        private readonly Renderer[] _hidden;
        private readonly LODGroup _lodGroup;
        private LOD[] _lods;
        private int _strikes;
        private float _yaw;

        /// <summary>깨진 바위 모양에 맞춘 충돌체. 나무는 줄기 충돌체를 그대로 쓰므로 비어 있다.</summary>
        public readonly List<Collider> Colliders = new List<Collider>();

        /// <param name="sources">모양을 바꿀 렌더러(LOD0).</param>
        /// <param name="all">바꾼 동안 숨길 렌더러 전부(다른 LOD 포함).</param>
        public StrikeDamage(IEnumerable<Renderer> sources, Renderer[] all, LODGroup lodGroup)
        {
            foreach (var source in sources) _copies.Add(new Copy { Source = source });
            _hidden = all;
            _lodGroup = lodGroup;
        }

        /// <summary>나무: 높이 worldY에서 yaw(°, 찍은 쪽)부터 strikes/total만큼 판다. 모양을 못 만들면 그대로 둔다.</summary>
        public void Notch(float yaw, float worldY, int strikes, int total)
        {
            if (Same(yaw, strikes)) return;
            // 마지막 한 번은 쓰러뜨리므로 그 전 번에 가장 얇다.
            float progress = (float)strikes / Mathf.Max(1, total - 1);
            var shapes = new TreeStumpBuilder.Part[_copies.Count];
            bool any = false;
            for (int i = 0; i < shapes.Length; i++)
            {
                var copy = _copies[i];
                if (copy.Whole.Mesh == null) copy.Whole = TreeStumpBuilder.Copy(copy.Source);
                if (copy.Whole.Mesh == null) continue;
                Local(copy.Source, yaw, worldY, out var up, out var toward, out float level);
                float scale = 1f / Mathf.Max(1e-4f, Mathf.Abs(copy.Source.transform.lossyScale.y));
                shapes[i] = StrikeShapes.Notch(copy.Whole, up, toward, level, progress, scale, CutMaterials.Wood(copy.Whole.Materials));
                any |= shapes[i].Mesh != null;
            }
            if (!any) return;
            for (int i = 0; i < shapes.Length; i++)
                // 줄기가 없는 렌더러(잎만)는 원래 모양을 보인다.
                Show(_copies[i], shapes[i].Mesh != null ? shapes[i] : _copies[i].Whole);
            Shown(yaw, strikes);
        }

        /// <summary>바위: yaw(°, 처음 찍은 쪽)부터 total번 중 strikes번 깨진 모양. groundY는 땅 높이(월드).</summary>
        public void Break(float yaw, float groundY, int strikes, int total)
        {
            if (Same(yaw, strikes)) return;
            bool any = false;
            // 한 번 더 찍은 것이면 지금 모양에서 이어서 깬다. 되돌아간 것이면 처음부터.
            bool onward = _strikes > 0 && strikes > _strikes && Mathf.Approximately(yaw, _yaw);
            foreach (var copy in _copies)
            {
                if (copy.Whole.Mesh == null) copy.Whole = TreeStumpBuilder.Copy(copy.Source);
                if (copy.Whole.Mesh == null) continue;
                Local(copy.Source, yaw, groundY, out var up, out var toward, out float ground);
                bool keep = onward && copy.Shown.Mesh != null;
                var shape = StrikeShapes.Break(keep ? copy.Shown : copy.Whole, up, toward, ground, keep ? _strikes : 0, strikes, total,
                    CutMaterials.Stone(copy.Whole.Materials));
                if (shape.Mesh == null) continue;
                any = true;
                Show(copy, shape);
                if (copy.Collider == null)
                {
                    copy.Collider = copy.Body.AddComponent<MeshCollider>();
                    copy.Collider.convex = true;
                    Colliders.Add(copy.Collider);
                }
                copy.Collider.sharedMesh = shape.Mesh;
            }
            if (any) Shown(yaw, strikes);
        }

        /// <summary>지금 보이는 파이거나 깨진 모양들. 바꾼 것이 없으면 비어 있다.</summary>
        public List<Renderer> Bodies()
        {
            var bodies = new List<Renderer>();
            foreach (var copy in _copies)
                if (copy.Body != null && copy.Body.TryGetComponent<Renderer>(out var body)) bodies.Add(body);
            return bodies;
        }

        private bool Same(float yaw, int strikes) => _strikes == strikes && Mathf.Approximately(yaw, _yaw);

        private static void Local(Renderer source, float yaw, float worldY, out Vector3 up, out Vector3 toward, out float level)
        {
            var t = source.transform;
            up = t.InverseTransformDirection(Vector3.up).normalized;
            toward = t.InverseTransformDirection(Quaternion.Euler(0f, yaw, 0f) * Vector3.forward).normalized;
            level = Vector3.Dot(t.InverseTransformPoint(new Vector3(t.position.x, worldY, t.position.z)), up);
        }

        private static void Show(Copy copy, TreeStumpBuilder.Part shape)
        {
            if (copy.Body == null)
            {
                copy.Body = new GameObject("StrikeDamage") { layer = copy.Source.gameObject.layer };
                copy.Body.transform.SetParent(copy.Source.transform, false);
            }
            if (shape.Mesh == null) return;
            TreeStumpBuilder.Show(copy.Body, shape);
            if (copy.Shown.Mesh != null && copy.Shown.Mesh != copy.Whole.Mesh) StrikeShapes.Free(copy.Shown);
            copy.Shown = shape;
        }

        private void Shown(float yaw, int strikes)
        {
            _strikes = strikes;
            _yaw = yaw;
            foreach (var r in _hidden) r.enabled = false;
            if (_lodGroup == null || _lods != null) return;
            // LOD 묶음에도 바꿔 넣는다. 안 그러면 아무리 멀어도 그려지고, 가리킬 때 아웃라인(OutlineMarker는 LOD0만 봄)이 안 붙는다.
            _lods = _lodGroup.GetLODs();
            _lodGroup.SetLODs(new[] { new LOD(_lods[_lods.Length - 1].screenRelativeTransitionHeight, Bodies().ToArray()) });
        }

        /// <summary>원래 모양으로 되돌린다.</summary>
        public void Clear()
        {
            if (_strikes == 0) return;
            _strikes = 0;
            Free();
            if (_lodGroup != null && _lods != null) _lodGroup.SetLODs(_lods);
            _lods = null;
            foreach (var r in _hidden) if (r != null) r.enabled = true;
        }

        /// <summary>만든 메시·오브젝트를 지운다.</summary>
        public void Free()
        {
            Colliders.Clear();
            foreach (var copy in _copies)
            {
                if (copy.Body != null)
                {
                    // 지우는 것은 프레임 끝이므로 이번 프레임의 레이캐스트에 걸리지 않게 먼저 끈다.
                    copy.Body.SetActive(false);
                    Object.Destroy(copy.Body);
                }
                if (copy.Shown.Mesh != copy.Whole.Mesh) StrikeShapes.Free(copy.Shown);
                StrikeShapes.Free(copy.Whole);
                copy.Body = null;
                copy.Collider = null;
                copy.Shown = copy.Whole = default;
            }
        }
    }
}
