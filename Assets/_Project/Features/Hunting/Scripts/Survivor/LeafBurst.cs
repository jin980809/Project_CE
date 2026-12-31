using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>칼로 덤불을 벤 자리에서 튀는 초록 잎 조각(12-31 사용자). 튀어 오른 뒤 팔랑이며 떨어지고 작아져 사라진다.</summary>
    sealed class LeafBurst : System.IDisposable
    {
        // 한 번에 튀는 조각 수, 돌려 쓰는 조각 수(이어 베기 세 번만큼).
        const int Leaves = 10, Count = Leaves * 3;
        const float Fall = 5f;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        // 덤불 잎 재질(BushLeaves)의 어두운 초록과 밝은 초록 사이.
        static readonly Color Dark = new Color(.2f, .38f, .12f), Light = new Color(.42f, .62f, .2f);

        struct Leaf
        {
            public Transform body;
            public Renderer renderer;
            public Vector3 at, speed, axis;
            public float age, life, size, spin;
        }

        readonly Leaf[] leaves = new Leaf[Count];
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Transform root;
        Material material;
        Mesh mesh;
        int next, alive;

        public LeafBurst(Transform parent)
        {
            root = new GameObject("Leaf burst").transform;
            root.SetParent(parent, false);
        }

        /// <summary>at에서 way(칼이 지나간 쪽)로 잎을 튀긴다.</summary>
        public void Play(Vector3 at, Vector3 way)
        {
            if (mesh == null) Prepare();
            for (int i = 0; i < Leaves; i++)
            {
                ref var leaf = ref leaves[next];
                next = (next + 1) % Count;
                if (leaf.body == null) Create(ref leaf);
                if (!leaf.body.gameObject.activeSelf) alive++;
                leaf.at = at + Random.insideUnitSphere * .2f;
                leaf.speed = way.normalized * Random.Range(.4f, 1.6f) + Random.insideUnitSphere * .9f + Vector3.up * Random.Range(.8f, 2f);
                leaf.axis = Random.onUnitSphere;
                leaf.spin = Random.Range(250f, 700f);
                leaf.age = 0;
                leaf.life = Random.Range(.6f, 1f);
                leaf.size = Random.Range(.05f, .1f);
                block.SetColor(BaseColorId, Color.Lerp(Dark, Light, Random.value));
                leaf.renderer.SetPropertyBlock(block);
                leaf.body.SetPositionAndRotation(leaf.at, Random.rotation);
                leaf.body.localScale = Vector3.one * leaf.size;
                leaf.body.gameObject.SetActive(true);
            }
        }

        public void Tick(float dt)
        {
            if (alive == 0) return;
            for (int i = 0; i < Count; i++)
            {
                ref var leaf = ref leaves[i];
                if (leaf.body == null || !leaf.body.gameObject.activeSelf) continue;
                leaf.age += dt;
                float t = leaf.age / leaf.life;
                if (t >= 1)
                {
                    leaf.body.gameObject.SetActive(false);
                    alive--;
                    continue;
                }
                // 가벼워서 금방 느려지고 천천히 떨어진다.
                leaf.speed += Vector3.down * (Fall * dt);
                leaf.speed *= Mathf.Exp(-2.5f * dt);
                leaf.at += leaf.speed * dt;
                leaf.body.SetPositionAndRotation(leaf.at, Quaternion.AngleAxis(leaf.spin * dt, leaf.axis) * leaf.body.rotation);
                leaf.body.localScale = Vector3.one * (leaf.size * Mathf.Clamp01((1 - t) * 3));
            }
        }

        void Prepare()
        {
            material = new Material(RuntimeMaterials.Lit) { name = "Leaf burst" };
            material.SetFloat("_Smoothness", .1f);
            // 가운데가 살짝 접힌 마름모. 뒷면도 보이게 같은 모양을 뒤집어 한 벌 더 둔다.
            var front = new[] { new Vector3(0, 0, -.5f), new Vector3(-.28f, .08f, 0), new Vector3(0, 0, .5f), new Vector3(.28f, .08f, 0) };
            var points = new Vector3[8];
            for (int i = 0; i < 4; i++) points[i] = points[i + 4] = front[i];
            mesh = new Mesh { name = "Leaf" };
            mesh.vertices = points;
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 6, 5, 4, 7, 6 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
        }

        void Create(ref Leaf leaf)
        {
            var go = new GameObject("Leaf", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(root, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            leaf.renderer = go.GetComponent<MeshRenderer>();
            leaf.renderer.sharedMaterial = material;
            leaf.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            leaf.body = go.transform;
            go.SetActive(false);
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            if (material) Object.Destroy(material);
            if (mesh) Object.Destroy(mesh);
        }
    }
}
