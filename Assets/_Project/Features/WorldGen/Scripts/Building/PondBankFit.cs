using UnityEngine;
using System.Collections.Generic;
using ProjectCE.Shared.Procedural;

namespace ProjectCE.Features.WorldGen
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PondBankFit : MonoBehaviour
    {
        private bool _lake;
        private ulong _lakeSeed;
        private MeshFilter _stones, _sedge;
        private readonly List<MeshFilter> _patches = new();
        private static readonly float[] Offsets = { -.52f, -.38f, -.22f, -.08f, .07f, .22f, .41f, .64f, .88f, 1.12f, 1.42f };
        private static readonly float[] Coverage = { 0f, .23f, .52f, .74f, .81f, .80f, .69f, .56f, .37f, .17f, 0f };
        [SerializeField] private MeshFilter _bank;
        [SerializeField] private Transform _props;
        private Terrain _terrain;
        private Mesh _mesh;
        private Matrix4x4 _lastTransform;

        private void OnEnable()
        {
            TerrainCallbacks.heightmapChanged += HandleHeightmapChanged;
            Refresh();
        }

        private void LateUpdate()
        {
            if (_terrain == null || transform.localToWorldMatrix != _lastTransform)
                Refresh();
        }

        private void HandleHeightmapChanged(Terrain terrain, RectInt region, bool synchronized)
        {
            if (terrain != _terrain || !synchronized) return;
            if (_lake)
            {
                var data = terrain.terrainData;
                Vector3 step = data.heightmapScale;
                Vector3 center = transform.position - terrain.transform.position;
                float margin = 100f + Mathf.Max(step.x, step.z);
                if (region.xMax * step.x < center.x - margin || region.xMin * step.x > center.x + margin ||
                    region.yMax * step.z < center.z - margin || region.yMin * step.z > center.z + margin) return;
            }
            Refresh();
        }

        private void OnDisable()
        {
            TerrainCallbacks.heightmapChanged -= HandleHeightmapChanged;
            foreach (var patch in _patches)
            {
                if (patch == null) continue;
                if (Application.isPlaying) { Destroy(patch.sharedMesh); Destroy(patch.gameObject); }
                else { DestroyImmediate(patch.sharedMesh); DestroyImmediate(patch.gameObject); }
            }
            _patches.Clear();
            if (_mesh == null) return;
            if (_bank != null && _bank.sharedMesh == _mesh) _bank.sharedMesh = null;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
        }

        internal void BuildLakeShore(ulong seed)
        {
            if (_lake || _props == null || _props.childCount == 0) return;
            _lake = true;
            _lakeSeed = seed;
            foreach (Transform anchor in _props)
            {
                if (anchor.childCount == 0) continue;
                var template = anchor.GetChild(0);
                if (template.name.Contains("WaterwornStones")) _stones = template.GetComponent<MeshFilter>();
                if (template.name.Contains("SedgeTuft")) _sedge = template.GetComponent<MeshFilter>();
            }
            int templates = _props.childCount;
            var rng = new DeterministicRandom(SeedHash.Combine(seed, SeedHash.Id("lake-shore")));
            // 갈대와 물가 돌을 군락으로 심고, 군락 사이에는 물에 들어갈 수 있는 빈 해변을 남긴다.
            for (int i = 0; i < 36; i++)
            {
                if (rng.NextFloat() < .22f) continue;
                var source = _props.GetChild(rng.Range(0, templates));
                if (source.childCount == 0) continue;
                string kind = source.GetChild(0).name;
                bool wood = kind.Contains("Driftwood");
                bool stones = kind.Contains("Stones");
                int count = wood ? 1 : rng.Range(3, 8);
                float bearing = i * 10f + rng.Range(-3f, 3f);
                for (int k = 0; k < count; k++)
                {
                    var anchor = Instantiate(source, _props, false);
                    float angle = (bearing + k * .86f + rng.Range(-.22f, .22f)) * Mathf.Deg2Rad;
                    float offset = stones ? rng.Range(-.8f, 2.4f) : rng.Range(-.15f, 1.7f);
                    anchor.localPosition = new Vector3(Mathf.Cos(angle), offset, Mathf.Sin(angle));
                    var model = anchor.GetChild(0);
                    model.localScale *= rng.Range(.75f, stones ? 2.1f : 1.4f);
                    model.Rotate(Vector3.up, rng.Range(0f, 360f), Space.World);
                }
            }
            Refresh();
        }

        private void Refresh()
        {
            if (_bank == null || !gameObject.scene.IsValid() || transform.parent == null ||
                !transform.parent.TryGetComponent(out MeshFilter water) || water.sharedMesh == null) return;
            Vector3 center = transform.position;
            _terrain = null;
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                if (terrain.gameObject.scene != gameObject.scene || terrain.terrainData == null) continue;
                Vector3 relative = center - terrain.transform.position;
                Vector3 size = terrain.terrainData.size;
                if (relative.x < 0f || relative.z < 0f || relative.x > size.x || relative.z > size.z) continue;
                _terrain = terrain;
                break;
            }
            if (_terrain == null)
            {
                if (_bank.sharedMesh == _mesh) _bank.sharedMesh = null;
                return;
            }
            _lastTransform = transform.localToWorldMatrix;
            Vector3[] waterVertices = water.sharedMesh.vertices;
            if (water.TryGetComponent(out Renderer surface))
            {
                float totalRadius = 0f;
                for (int i = 1; i < waterVertices.Length; i++) totalRadius += waterVertices[i].magnitude;
                var properties = new MaterialPropertyBlock();
                surface.GetPropertyBlock(properties);
                properties.SetFloat("_PondRadius", totalRadius / Mathf.Max(1, waterVertices.Length - 1));
                surface.SetPropertyBlock(properties);
            }
            int bands = Offsets.Length;
            int segments = _lake ? 512 : 96;
            var vertices = new Vector3[(segments + 1) * bands];
            var colors = new Color[vertices.Length];
            var indices = new int[segments * (bands - 1) * 6];
            for (int i = 0; i <= segments; i++)
            {
                float angle = i * Mathf.PI * 2f / segments;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float waterline = Shoreline(direction, waterVertices);
                float widening = 1f + .30f * Mathf.Sin(angle * 3f + .9f) + .16f * Mathf.Sin(angle * 7f - .4f);
                for (int j = 0; j < bands; j++)
                {
                    float offset = Offsets[j] * widening;
                    if (_lake && offset > 0f) offset *= .52f;
                    Vector3 point = transform.TransformPoint(direction * (waterline + offset));
                    point.y = Height(point) + .036f;
                    int index = i * bands + j;
                    vertices[index] = _bank.transform.InverseTransformPoint(point);
                    colors[index] = new Color(j / (float)(bands - 1), 0f, 0f, Coverage[j]);
                }
            }
            int triangle = 0;
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < bands - 1; j++)
            {
                int a = i * bands + j, b = a + bands;
                indices[triangle++] = a;
                indices[triangle++] = b;
                indices[triangle++] = a + 1;
                indices[triangle++] = a + 1;
                indices[triangle++] = b;
                indices[triangle++] = b + 1;
            }
            if (_mesh == null) _mesh = new Mesh { name = "Fitted wet shoreline", hideFlags = HideFlags.DontSave };
            _mesh.Clear();
            _mesh.vertices = vertices;
            _mesh.colors = colors;
            _mesh.triangles = indices;
            _mesh.RecalculateBounds();
            _bank.sharedMesh = _mesh;

            if (_props != null)
            foreach (Transform prop in _props)
            {
                // Anchors encode a bearing and a radial offset in local Y.
                Vector3 direction = new Vector3(prop.localPosition.x, 0f, prop.localPosition.z).normalized;
                if (direction.sqrMagnitude < .5f || prop.childCount == 0) continue;
                Vector3 position = transform.TransformPoint(direction * Shoreline(direction, waterVertices));
                Vector3 outward = transform.TransformVector(direction * prop.localPosition.y);
                position += outward;
                position.y = Height(position) - .035f;
                var model = prop.GetChild(0);
                model.position = position;
                if (model.name.Contains("WaterwornStones") && !model.TryGetComponent<Collider>(out _) &&
                    model.TryGetComponent(out MeshFilter rocks) && rocks.sharedMesh != null)
                    model.gameObject.AddComponent<MeshCollider>().sharedMesh = rocks.sharedMesh;
            }
            if (_lake) FitLakeBed(waterVertices);
        }

        // 구간별로 메시를 합쳐 자갈과 수초 수천 개를 개별 오브젝트로 만들지 않는다.
        private void FitLakeBed(Vector3[] water)
        {
            if (_stones == null || _sedge == null) return;
            const int sectors = 12;
            var rng = new DeterministicRandom(SeedHash.Combine(_lakeSeed, SeedHash.Id("lake-bed")));
            var parts = new List<CombineInstance>(512);
            for (int sector = 0; sector < sectors; sector++)
            for (int type = 0; type < 2; type++)
            {
                bool stone = type == 0;
                MeshFilter source = stone ? _stones : _sedge;
                Mesh mesh = source.sharedMesh;
                parts.Clear();
                int groups = stone ? 24 : 18;
                for (int j = 0; j < groups; j++)
                {
                    float angle = (sector + rng.NextFloat()) * (2f * Mathf.PI / sectors);
                    Vector3 dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    Vector3 tangent = new Vector3(-dir.z, 0f, dir.x);
                    float shore = Shoreline(dir, water);
                    bool dry = !stone && j % 2 == 0;
                    float offset = dry ? rng.Range(.65f, 2.5f) : -rng.Range(1.3f, 7.8f);
                    int count = stone ? rng.Range(6, 12) : rng.Range(3, 7);
                    for (int k = 0; k < count; k++)
                    {
                        Vector3 local = dir * (shore + offset + rng.Range(-.62f, .62f)) + tangent * rng.Range(-1.35f, 1.35f);
                        Vector3 point = transform.TransformPoint(local);
                        float ground = Height(point);
                        float depth = transform.position.y - ground;
                        float scale = stone ? rng.Range(.19f, .66f) : rng.Range(.48f, 1.08f);
                        float yaw = rng.Range(0f, 360f);
                        if (dry ? depth > -.025f : depth < .09f || depth > 1.85f) continue;
                        // 수면 위로 잎이 튀어나오지 않도록 얕은 곳에서는 높이만 줄인다.
                        float height = stone || dry ? scale : Mathf.Min(scale, depth * 1.8f);
                        point.y = ground - (stone ? .012f : .03f);
                        var matrix = Matrix4x4.TRS(transform.InverseTransformPoint(point),
                            Quaternion.Euler(0f, yaw, 0f), new Vector3(scale, height, scale));
                        for (int sub = 0; sub < mesh.subMeshCount; sub++)
                            if (mesh.GetIndexCount(sub) > 0)
                                parts.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = matrix });
                    }
                }
                int index = sector * 2 + type;
                if (index == _patches.Count)
                {
                    var go = new GameObject(stone ? "Lake pebbles" : "Lake sedges");
                    go.transform.SetParent(transform, false);
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = new Mesh { name = go.name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                    var renderer = go.AddComponent<MeshRenderer>();
                    var materials = source.GetComponent<MeshRenderer>().sharedMaterials;
                    renderer.sharedMaterial = materials[Mathf.Min(type, materials.Length - 1)];
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    _patches.Add(filter);
                }
                // 자갈은 구간당 하나의 비볼록 충돌체로 묶어 돌 사이의 빈 공간을 보존한다.
                var patch = _patches[index];
                MeshCollider collision = null;
                if (stone && patch.TryGetComponent(out collision)) collision.sharedMesh = null;
                Mesh combined = patch.sharedMesh;
                combined.Clear();
                if (parts.Count == 0) continue;
                combined.CombineMeshes(parts.ToArray(), true, true);
                if (stone)
                {
                    if (collision == null) collision = patch.gameObject.AddComponent<MeshCollider>();
                    collision.sharedMesh = combined;
                }
            }
        }

        private float Shoreline(Vector3 direction, Vector3[] vertices)
        {
            // Find this bearing's edge on the existing, irregular water fan.
            var ray = new Vector2(direction.x, direction.z);
            float edge = 0f;
            for (int i = 1; i < vertices.Length; i++)
            {
                var a = new Vector2(vertices[i].x, vertices[i].z);
                var b = new Vector2(vertices[i + 1 < vertices.Length ? i + 1 : 1].x,
                    vertices[i + 1 < vertices.Length ? i + 1 : 1].z);
                var segment = b - a;
                float determinant = ray.x * segment.y - ray.y * segment.x;
                if (Mathf.Abs(determinant) < .00001f) continue;
                float u = (a.x * ray.y - a.y * ray.x) / determinant;
                float distance = (a.x * segment.y - a.y * segment.x) / determinant;
                if (u >= 0f && u <= 1f && distance > 0f) edge = Mathf.Max(edge, distance);
            }
            float low = Mathf.Max(0f, edge - 2.1f);
            float high = Mathf.Max(low + .1f, edge);
            for (int step = 0; step < 8; step++)
            {
                float mid = (low + high) * .5f;
                if (Height(transform.TransformPoint(direction * mid)) < transform.position.y + .012f) low = mid;
                else high = mid;
            }
            return (low + high) * .5f;
        }

        private float Height(Vector3 point) => _terrain.SampleHeight(point) + _terrain.transform.position.y;
    }
}
