using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PondBankFit : MonoBehaviour
    {
        private const int Segments = 96;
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
            if (terrain == _terrain && synchronized) Refresh();
        }

        private void OnDisable()
        {
            TerrainCallbacks.heightmapChanged -= HandleHeightmapChanged;
            if (_mesh == null) return;
            if (_bank != null && _bank.sharedMesh == _mesh) _bank.sharedMesh = null;
            if (Application.isPlaying) Destroy(_mesh);
            else DestroyImmediate(_mesh);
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
            var vertices = new Vector3[(Segments + 1) * bands];
            var colors = new Color[vertices.Length];
            var indices = new int[Segments * (bands - 1) * 6];
            for (int i = 0; i <= Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                float waterline = Shoreline(direction, waterVertices);
                float widening = 1f + .30f * Mathf.Sin(angle * 3f + .9f) + .16f * Mathf.Sin(angle * 7f - .4f);
                for (int j = 0; j < bands; j++)
                {
                    Vector3 point = transform.TransformPoint(direction * (waterline + Offsets[j] * widening));
                    point.y = Height(point) + .036f;
                    int index = i * bands + j;
                    vertices[index] = _bank.transform.InverseTransformPoint(point);
                    colors[index] = new Color(j / (float)(bands - 1), 0f, 0f, Coverage[j]);
                }
            }
            int triangle = 0;
            for (int i = 0; i < Segments; i++)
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
