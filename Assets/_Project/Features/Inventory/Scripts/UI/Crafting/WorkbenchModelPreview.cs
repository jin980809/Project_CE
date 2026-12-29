using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 작업대 창 가운데의 3D 모델(12-10 사용자 요청). 고른 제작법의 결과물 모델을 섬 아래 먼 무대에 세우고 전용 카메라로 RenderTexture에 그린다.
    /// 모델의 재질 이름으로 부분을 재료에 맞춘다(돌·깎은 면 → 돌, 나무·껍질 → 나무, 섬유·끈 → 줄 또는 풀잎, 천 → 천 …).
    /// 재료를 넣은 비율만큼 그 부분이 아래에서부터 실제 재질로 차오르고, 나머지는 반투명으로 보인다(2개 중 1개 = 절반).
    /// 메시를 읽을 수 없으면(가져오기에서 Read/Write 꺼짐) 부분 전체를 비율만큼 진하게 보여 준다.
    /// 재료에 맞는 부분이 없는 재질은 전체 진행률을 따른다. 모델이 없으면 Ready가 false(창이 아이콘을 대신 그림).
    /// 가방 창 캐릭터 미리보기(CharacterPreview)와 같은 빈 레이어를 쓰되 무대 자리를 멀리 떨어뜨려 서로 찍히지 않게 한다.
    /// </summary>
    internal sealed class WorkbenchModelPreview
    {
        private const int Layer = 31;
        private static readonly Vector3 StagePosition = new Vector3(400, -5000, 0);
        // 뗏목 시안의 노을빛 모래색(12-22). 위에 GameUi.Vignette로 가장자리를 어둡게 덮는다.
        internal static readonly Color Background = new Color(.6f, .42f, .25f, 1);
        private const float ModelSize = 1f;

        private sealed class Part
        {
            public ResourceType? Type;
            public Mesh Source;
            public int SubMesh;
            public Material Real, Ghost;
            public MeshFilter FilledFilter, GhostFilter;
            public MeshRenderer WholeRenderer;
            public int WholeIndex;
            public int[] Sorted;
            public float Shown = -1f;
        }

        private GameObject _rig, _stage;
        private Camera _camera;
        private RenderTexture _texture;
        private Transform _model;
        private readonly List<Part> _parts = new List<Part>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<Material> _materials = new List<Material>();
        private float _yaw;
        private ResourceType _shownItem;
        private bool _hasItem;

        public Texture Texture => _texture;
        public bool Ready => _model != null;

        /// <summary>item 모델을 세운다(같은 것이면 그대로). 모델이 없으면 false.</summary>
        public bool Show(ResourceType item, IReadOnlyList<ResourceCost> costs, int width, int height)
        {
            if (_hasItem && _shownItem == item && _model != null)
            {
                EnsureTexture(width, height);
                _camera.enabled = true;
                return true;
            }
            Hide();
            _hasItem = true;
            _shownItem = item;
            EnsureStage();
            _model = CreateModel(item);
            if (_model == null)
            {
                var prefab = ItemModels.Prefab(item);
                if (prefab == null) return false;
                _model = Object.Instantiate(prefab, _stage.transform, false).transform;
            }
            EnsureTexture(Mathf.Max(16, width), Mathf.Max(16, height));
            Strip(_model.gameObject);
            Fit();
            BuildParts(costs);
            _camera.enabled = true;
            return true;
        }

        private Transform CreateModel(ResourceType item)
        {
            switch (item)
            {
                case ResourceType.LadderKit:
                    return CreateLadder();
                case ResourceType.FishingRod:
                    return CreateFishingRod();
            }

            string name = item switch
            {
                ResourceType.RaftKit => "island_raft",
                ResourceType.RaftSailKit => "raft_flax_sail",
                ResourceType.LookoutKit => "forest_lookout",
                ResourceType.WorkbenchKit => "workbench",
                ResourceType.StorageChestKit => "storage_chest",
                ResourceType.DistillKit => "water_purifier",
                ResourceType.BedKit => "grass_bed",
                ResourceType.CampfireKit => "campfire",
                ResourceType.StonePot => "cooking_pot",
                ResourceType.BoardKit => "log_panel",
                ResourceType.DoorKit => "log_door",
                _ => null,
            };
            var model = name != null ? WorldPropModels.Create(name, _stage.transform) : null;
            if (model != null && item == ResourceType.DoorKit)
                model.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            return model;
        }

        private Transform CreateLadder()
        {
            var rails = WorldPropModels.Load("ladder_rails");
            var rung = WorldPropModels.Load("ladder_rung");
            if (rails == null || rung == null) return null;

            var root = new GameObject("Ladder assembly").transform;
            root.SetParent(_stage.transform, false);
            WorldPropModels.Create(rails, root);
            for (int i = 1; i <= 8; i++)
                WorldPropModels.Create(rung, root).localPosition = Vector3.up * (i * .3f);
            return root;
        }

        private Transform CreateFishingRod()
        {
            var pole = WorldPropModels.Load("fishing_pole");
            var floatModel = WorldPropModels.Load("fishing_float");
            if (pole == null || floatModel == null) return null;

            var root = new GameObject("Fishing rod assembly").transform;
            root.SetParent(_stage.transform, false);
            var rod = WorldPropModels.Create(pole, root);
            var bobber = WorldPropModels.Create(floatModel, root);
            var grip = FindAnchor(rod, "RodGrip");
            var tip = FindAnchor(rod, "RodTip");
            var bend = FindAnchor(rod, "RodBend");
            var tie = FindAnchor(bobber, "FloatTie");
            if (grip == null || tip == null || tie == null)
            {
                Object.Destroy(root.gameObject);
                return null;
            }

            var axis = root.InverseTransformVector(tip.position - grip.position);
            var target = new Vector3(.86f, .51f, 0f);
            var orientation = Quaternion.FromToRotation(axis, target);
            if (bend != null)
            {
                var arch = Vector3.ProjectOnPlane(root.InverseTransformVector(bend.position - grip.position), axis);
                if (arch.sqrMagnitude > .000001f)
                    orientation = Quaternion.LookRotation(target, Vector3.up) * Quaternion.Inverse(Quaternion.LookRotation(axis, arch));
            }
            rod.localRotation = orientation * rod.localRotation;
            rod.localPosition -= root.InverseTransformPoint(grip.position);

            var start = root.InverseTransformPoint(tip.position);
            var end = start + new Vector3(.04f, -.40f, 0);
            bobber.localPosition += end - root.InverseTransformPoint(tie.position);
            var cord = new Material(RuntimeMaterials.Lit) { name = "Rope line", color = new Color(.57f, .42f, .25f) };
            _materials.Add(cord);
            var previous = start;
            for (int i = 1; i <= 4; i++)
            {
                float t = i / 4f;
                var next = Vector3.Lerp(start, end, t) + Vector3.right * (.035f * Mathf.Sin(t * Mathf.PI));
                var segment = RuntimeMaterials.CreatePrimitive(PrimitiveType.Cylinder);
                segment.name = "Fishing line";
                segment.transform.SetParent(root, false);
                segment.transform.localPosition = (previous + next) * .5f;
                var direction = next - previous;
                segment.transform.localRotation = Quaternion.FromToRotation(Vector3.up, direction);
                segment.transform.localScale = new Vector3(.008f, direction.magnitude * .5f, .008f);
                segment.GetComponent<Renderer>().sharedMaterial = cord;
                previous = next;
            }
            return root;
        }

        private static Transform FindAnchor(Transform model, string name)
        {
            foreach (var child in model.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }

        /// <summary>재료별 넣은 비율(0~1)과 전체 비율로 부분을 다시 칠한다.</summary>
        public void SetFill(IReadOnlyDictionary<ResourceType, float> fill, float overall)
        {
            foreach (var part in _parts)
            {
                float f = part.Type.HasValue && fill.TryGetValue(part.Type.Value, out var v) ? v : overall;
                f = Mathf.Round(Mathf.Clamp01(f) * 100f) / 100f;
                if (Mathf.Approximately(f, part.Shown)) continue;
                part.Shown = f;
                Apply(part, f);
            }
        }

        public void Rotate(float degrees)
        {
            if (_stage == null) return;
            _yaw += degrees;
            _stage.transform.localRotation = Quaternion.Euler(0, _yaw, 0);
        }

        public void Hide()
        {
            if (_model != null) Object.Destroy(_model.gameObject);
            _model = null;
            _hasItem = false;
            _parts.Clear();
            foreach (var m in _meshes) if (m != null) Object.Destroy(m);
            _meshes.Clear();
            foreach (var m in _materials) if (m != null) Object.Destroy(m);
            _materials.Clear();
            if (_camera != null) _camera.enabled = false;
        }

        public void Dispose()
        {
            Hide();
            if (_rig != null) Object.Destroy(_rig);
            if (_texture != null)
            {
                _texture.Release();
                Object.Destroy(_texture);
            }
        }

        // ---- 부분 나누기

        private void BuildParts(IReadOnlyList<ResourceCost> costs)
        {
            foreach (var filter in _model.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                var mesh = filter.sharedMesh;
                if (renderer == null || mesh == null) continue;
                var mats = renderer.sharedMaterials;
                if (!mesh.isReadable)
                {
                    // 읽을 수 없는 메시: 재질 칸마다 진하기만 바꾼다.
                    var copy = new Material[mats.Length];
                    for (int k = 0; k < mats.Length; k++)
                    {
                        var part = new Part { Type = Classify(mats[k] != null ? mats[k].name : "", costs), Real = mats[k], Ghost = Ghost(mats[k]), WholeRenderer = renderer, WholeIndex = k };
                        copy[k] = part.Ghost;
                        _parts.Add(part);
                    }
                    renderer.sharedMaterials = copy;
                    continue;
                }
                for (int k = 0; k < mesh.subMeshCount && k < mats.Length; k++)
                {
                    var part = new Part { Type = Classify(mats[k] != null ? mats[k].name : "", costs), Source = mesh, SubMesh = k, Real = mats[k], Ghost = Ghost(mats[k]) };
                    part.Sorted = SortUpward(mesh, k);
                    part.FilledFilter = Child(filter.transform, "Filled" + k, part.Real);
                    part.GhostFilter = Child(filter.transform, "Ghost" + k, part.Ghost);
                    _parts.Add(part);
                }
                renderer.enabled = false;
            }
        }

        private void Apply(Part part, float f)
        {
            if (part.WholeRenderer != null)
            {
                var mats = part.WholeRenderer.sharedMaterials;
                if (f >= .999f) mats[part.WholeIndex] = part.Real;
                else
                {
                    mats[part.WholeIndex] = part.Ghost;
                    SetAlpha(part.Ghost, .22f + .5f * f);
                }
                part.WholeRenderer.sharedMaterials = mats;
                return;
            }
            int triangles = part.Sorted.Length / 3;
            int filled = Mathf.RoundToInt(triangles * f);
            SetMesh(part.FilledFilter, part.Source, part.Sorted, 0, filled);
            SetMesh(part.GhostFilter, part.Source, part.Sorted, filled, triangles);
        }

        private void SetMesh(MeshFilter filter, Mesh source, int[] sorted, int from, int to)
        {
            var mesh = filter.sharedMesh;
            if (mesh == null)
            {
                mesh = Object.Instantiate(source);
                mesh.name = source.name + " (작업대)";
                mesh.subMeshCount = 1;
                _meshes.Add(mesh);
                filter.sharedMesh = mesh;
            }
            int count = Mathf.Max(0, to - from) * 3;
            var tris = new int[count];
            System.Array.Copy(sorted, from * 3, tris, 0, count);
            mesh.SetTriangles(tris, 0, true);
            filter.gameObject.SetActive(count > 0);
        }

        // 부분의 삼각형을 가장 긴 축을 따라 아래(작은 쪽)부터 늘어놓는다. 재료를 넣으면 이 순서로 차오른다.
        private static int[] SortUpward(Mesh mesh, int subMesh)
        {
            var tris = mesh.GetTriangles(subMesh);
            var verts = mesh.vertices;
            var b = new Bounds();
            bool first = true;
            foreach (int i in tris)
            {
                if (first) { b = new Bounds(verts[i], Vector3.zero); first = false; }
                else b.Encapsulate(verts[i]);
            }
            var size = b.size;
            int axis = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
            int n = tris.Length / 3;
            var keys = new float[n];
            var order = new int[n];
            for (int t = 0; t < n; t++)
            {
                order[t] = t;
                keys[t] = verts[tris[t * 3]][axis] + verts[tris[t * 3 + 1]][axis] + verts[tris[t * 3 + 2]][axis];
            }
            System.Array.Sort(keys, order);
            var sorted = new int[tris.Length];
            for (int t = 0; t < n; t++)
            {
                sorted[t * 3] = tris[order[t] * 3];
                sorted[t * 3 + 1] = tris[order[t] * 3 + 1];
                sorted[t * 3 + 2] = tris[order[t] * 3 + 2];
            }
            return sorted;
        }

        private static MeshFilter Child(Transform parent, string name, Material material)
        {
            var go = new GameObject(name);
            go.layer = Layer;
            go.transform.SetParent(parent, false);
            var filter = go.AddComponent<MeshFilter>();
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return filter;
        }

        /// <summary>재질 이름 → 재료. 제작법 재료에 있는 것만 맞추고, 없으면 null(전체 진행률을 따름).</summary>
        internal static ResourceType? Classify(string materialName, IReadOnlyList<ResourceCost> costs)
        {
            string n = materialName.ToLowerInvariant();
            foreach (var (keys, type) in Keywords)
            {
                bool hit = false;
                foreach (var k in keys)
                    if (n.Contains(k)) { hit = true; break; }
                if (!hit) continue;
                foreach (var c in costs)
                    if (c.Type == type) return type;
            }
            return null;
        }

        private static readonly (string[] keys, ResourceType type)[] Keywords =
        {
            (new[] { "stone", "facet", "flint", "rock", "blade", "float", "knapped" }, ResourceType.Stone),
            (new[] { "wood", "bark", "handle", "stick", "plank", "log", "shaft", "cedar", "bamboo" }, ResourceType.Wood),
            (new[] { "fiber", "fibre", "rope", "string", "twine", "hemp", "grass", "herb", "leaf", "vine", "bind" }, ResourceType.Rope),
            (new[] { "fiber", "fibre", "rope", "string", "twine", "grass", "herb", "leaf", "vine", "bind" }, ResourceType.Herb),
            (new[] { "canvas", "cloth", "fabric", "linen", "bandage", "wrap" }, ResourceType.Cloth),
            (new[] { "hide", "leather" }, ResourceType.Hide),
            (new[] { "feather", "fletch" }, ResourceType.Feather),
            // 천이 재료에 없으면 감개는 줄이나 풀잎이 채우도록 한다.
            (new[] { "canvas", "cloth", "fabric", "wrap" }, ResourceType.Rope),
            (new[] { "canvas", "cloth", "fabric" }, ResourceType.Herb),
            (new[] { "fiber", "fibre", "rope", "string" }, ResourceType.Cloth),
        };

        private Material Ghost(Material source)
        {
            if (source == null) return null;
            var m = Workbench.MakeTransparent(source);
            SetAlpha(m, .22f);
            _materials.Add(m);
            return m;
        }

        private static void SetAlpha(Material m, float alpha)
        {
            if (m == null) return;
            var c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : m.color;
            c.a = alpha;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        // ---- 무대·카메라

        private void Fit()
        {
            _stage.transform.localRotation = Quaternion.identity;
            var renderers = _model.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            float size = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
            float scale = size > 1e-4f ? ModelSize / size : 1f;
            // 모델 원점을 기준으로 줄이므로 가운데도 그만큼 원점 쪽으로 온다. 줄인 뒤의 가운데를 무대 원점에 맞춘다.
            var pivot = _model.position;
            var center = pivot + (bounds.center - pivot) * scale;
            _model.localScale *= scale;
            _model.position -= center - _stage.transform.position;
            _yaw = 25f;
            _stage.transform.localRotation = Quaternion.Euler(0, _yaw, 0);
            float distance = ModelSize * .75f / Mathf.Tan(_camera.fieldOfView * .5f * Mathf.Deg2Rad);
            _camera.transform.position = StagePosition + new Vector3(0, ModelSize * .35f, distance);
            _camera.transform.LookAt(StagePosition);
        }

        private void EnsureStage()
        {
            if (_stage != null) return;
            _rig = new GameObject("WorkbenchModelPreview");
            _rig.transform.position = StagePosition;
            _rig.hideFlags = HideFlags.DontSave;
            _stage = new GameObject("Turntable");
            _stage.transform.SetParent(_rig.transform, false);
            var cameraObject = new GameObject("PreviewCamera");
            cameraObject.transform.SetParent(_rig.transform, false);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.cullingMask = 1 << Layer;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = Background;
            _camera.fieldOfView = 28;
            _camera.nearClipPlane = .05f;
            _camera.farClipPlane = 20;
            _camera.depth = -50;
            _camera.enabled = false;
            AddLight(new Vector3(.8f, 1.6f, 1.6f), 2.2f);
            AddLight(new Vector3(-1.4f, 1f, -1.2f), .9f);
        }

        private void AddLight(Vector3 local, float intensity)
        {
            var go = new GameObject("PreviewLight");
            go.transform.SetParent(_rig.transform, false);
            go.transform.localPosition = local;
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = 6;
            light.intensity = intensity;
            light.color = new Color(1f, .96f, .9f);
            light.shadows = LightShadows.None;
            light.cullingMask = 1 << Layer;
        }

        private void EnsureTexture(int width, int height)
        {
            if (_texture != null && _texture.width == width && _texture.height == height) return;
            if (_texture != null)
            {
                _texture.Release();
                Object.Destroy(_texture);
            }
            _texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { name = "WorkbenchModelPreview", antiAliasing = 2 };
            if (_camera != null) _camera.targetTexture = _texture;
        }

        private static void Strip(GameObject root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) Object.Destroy(c);
            foreach (var b in root.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(b);
            foreach (var m in root.GetComponentsInChildren<MonoBehaviour>(true)) m.enabled = false;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
