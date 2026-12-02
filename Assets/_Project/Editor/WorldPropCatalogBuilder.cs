using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ProjectCE.Editor
{
    /// <summary>교체 가능한 로우폴리 소품을 에디터 API로 생성합니다. 기존 프리팹은 보존합니다.</summary>
    public static class WorldPropCatalogBuilder
    {
        public const string CatalogPath = "Assets/Resources/WorldGen/WorldPropCatalog_Default.asset";
        private const string Root = "Assets/_Project/Features/WorldGen/Art/Generated";
        private static Mesh _cone, _rock, _tent;
        private static Material _wood, _leaf, _pine, _stone, _cloth, _ash;

        [MenuItem("ProjectCE/WorldGen/Prepare World Props")]
        public static void Prepare()
        {
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
            AssetDatabase.Refresh();
            _wood = Material("Wood", new Color(0.31f, 0.19f, 0.1f));
            _leaf = Material("Leaf", new Color(0.31f, 0.49f, 0.15f));
            _pine = Material("Pine", new Color(0.12f, 0.31f, 0.22f));
            _stone = Material("Stone", new Color(0.44f, 0.45f, 0.4f));
            _cloth = Material("Canvas", new Color(0.76f, 0.52f, 0.28f));
            _ash = Material("Ash", new Color(0.13f, 0.12f, 0.1f));
            _cone = Shape("Cone", new[] { 0.65f, 1f, 0f }, new[] { 0f, 0.12f, 1f }, 7);
            _rock = Shape("Rock", new[] { 0.55f, 1f, 0.73f, 0.22f }, new[] { 0f, 0.22f, 0.72f, 1f }, 7);
            _tent = TentMesh();
            var prefabs = new List<GameObject>();
            foreach (WorldPropKind kind in Enum.GetValues(typeof(WorldPropKind)))
            {
                string path = $"{Root}/{kind}.prefab";
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null)
                {
                    var go = new GameObject(kind.ToString());
                    try
                    {
                        Build(go.transform, kind);
                        Combine(go.transform, kind);
                        prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
                    }
                    finally { Object.DestroyImmediate(go); }
                }
                prefabs.Add(prefab);
            }
            var catalog = AssetDatabase.LoadAssetAtPath<WorldPropCatalog>(CatalogPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<WorldPropCatalog>();
                AssetDatabase.CreateAsset(catalog, CatalogPath);
            }
            var so = new SerializedObject(catalog);
            var entries = so.FindProperty("_entries");
            // 이미 지정한 대체 아트가 있다면 유지하고 비어 있는 종류만 채웁니다.
            for (int kind = 0; kind < prefabs.Count; kind++)
            {
                SerializedProperty entry = null;
                for (int i = 0; i < entries.arraySize; i++)
                    if (entries.GetArrayElementAtIndex(i).FindPropertyRelative("Kind").enumValueIndex == kind)
                        entry = entries.GetArrayElementAtIndex(i);
                if (entry == null) { int i = entries.arraySize++; entry = entries.GetArrayElementAtIndex(i); entry.FindPropertyRelative("Prefab").objectReferenceValue = null; }
                entry.FindPropertyRelative("Kind").enumValueIndex = kind;
                var reference = entry.FindPropertyRelative("Prefab");
                if (reference.objectReferenceValue == null) reference.objectReferenceValue = prefabs[kind];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log("[WorldPropCatalogBuilder] 소품 10종과 카탈로그 준비 완료");
        }

        private static Material Material(string name, Color color)
        {
            string path = $"{Root}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("URP Lit 셰이더를 찾을 수 없습니다.");
            material = new Material(shader) { name = name, color = color, enableInstancing = true };
            material.SetFloat("_Smoothness", 0.12f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Mesh Shape(string name, float[] radii, float[] heights, int sides)
        {
            string path = $"{Root}/{name}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            var vertices = new List<Vector3>(); var triangles = new List<int>();
            for (int ring = 0; ring < radii.Length - 1; ring++)
                for (int i = 0; i < sides; i++)
                {
                    Vector3 a = Ring(radii[ring], heights[ring], i, sides);
                    Vector3 b = Ring(radii[ring], heights[ring], i + 1, sides);
                    Vector3 c = Ring(radii[ring + 1], heights[ring + 1], i, sides);
                    Vector3 d = Ring(radii[ring + 1], heights[ring + 1], i + 1, sides);
                    Triangle(vertices, triangles, a, c, b); Triangle(vertices, triangles, b, c, d);
                }
            for (int i = 0; i < sides; i++)
            {
                Triangle(vertices, triangles, Vector3.up * heights[0], Ring(radii[0], heights[0], i, sides), Ring(radii[0], heights[0], i + 1, sides));
                int top = radii.Length - 1;
                Triangle(vertices, triangles, Vector3.up * heights[top], Ring(radii[top], heights[top], i + 1, sides), Ring(radii[top], heights[top], i, sides));
            }
            return SaveMesh(path, vertices, triangles);
        }

        private static Vector3 Ring(float r, float y, int i, int sides)
        { float a = i * Mathf.PI * 2f / sides; return new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r); }
        private static void Triangle(List<Vector3> vertices, List<int> triangles, Vector3 a, Vector3 b, Vector3 c)
        { int index = vertices.Count; vertices.Add(a); vertices.Add(b); vertices.Add(c); triangles.Add(index); triangles.Add(index + 1); triangles.Add(index + 2); }
        private static Mesh SaveMesh(string path, List<Vector3> vertices, List<int> triangles)
        {
            var mesh = new Mesh { name = Path.GetFileNameWithoutExtension(path) };
            mesh.SetVertices(vertices); mesh.SetTriangles(triangles, 0); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path); return mesh;
        }

        private static Mesh TentMesh()
        {
            string path = $"{Root}/Tent.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path); if (mesh != null) return mesh;
            var v = new List<Vector3>(); var t = new List<int>();
            var a = new Vector3(-1, 0, -1); var b = new Vector3(1, 0, -1); var c = new Vector3(0, 1, -1);
            var d = new Vector3(-1, 0, 1); var e = new Vector3(1, 0, 1); var f = new Vector3(0, 1, 1);
            Triangle(v, t, a, c, b); Triangle(v, t, d, e, f);
            Triangle(v, t, a, d, f); Triangle(v, t, a, f, c);
            Triangle(v, t, b, c, f); Triangle(v, t, b, f, e);
            return SaveMesh(path, v, t);
        }

        private static void Part(Transform root, Mesh mesh, Material material, Vector3 position, Vector3 scale, Quaternion rotation)
        {
            var go = new GameObject(material.name); go.transform.SetParent(root, false);
            go.transform.localPosition = position; go.transform.localRotation = rotation; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }
        private static void Rock(Transform root, Vector3 p, Vector3 s, Material material = null) => Part(root, _rock, material ?? _stone, p, s, Quaternion.identity);
        private static void Box(Transform root, Vector3 p, Vector3 s, Material material, float yaw = 0f, bool solid = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube); go.transform.SetParent(root, false);
            go.name = "Part"; go.transform.localPosition = p; go.transform.localScale = s; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            if (solid) Collider(root, p, s, yaw);
        }
        private static void Collider(Transform root, Vector3 center, Vector3 size, float yaw = 0)
        {
            var go = new GameObject("Obstacle"); go.transform.SetParent(root, false);
            go.transform.localPosition = center; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            go.AddComponent<BoxCollider>().size = size;
        }

        private static void Build(Transform root, WorldPropKind kind)
        {
            switch (kind)
            {
                case WorldPropKind.Oak:
                case WorldPropKind.Pine:
                    Box(root, new Vector3(0, 2, 0), new Vector3(.65f, 4f, .65f), _wood, solid: true);
                    if (kind == WorldPropKind.Pine)
                        for (int i = 0; i < 3; i++) Part(root, _cone, _pine, new Vector3(0, 2f + i * 1.35f, 0), new Vector3(2.2f - i * .45f, 3.2f, 2.2f - i * .45f), Quaternion.Euler(0, i * 25, 0));
                    else
                    {
                        Rock(root, new Vector3(0, 2.8f, 0), new Vector3(2.6f, 4f, 2.4f), _leaf);
                        Rock(root, new Vector3(-1.1f, 3.1f, .5f), new Vector3(1.8f, 2.7f, 1.8f), _leaf);
                    }
                    break;
                case WorldPropKind.Rock:
                    Rock(root, Vector3.zero, new Vector3(1.5f, 1.7f, 1.2f)); Collider(root, new Vector3(0, .65f, 0), new Vector3(2f, 1.3f, 1.7f)); break;
                case WorldPropKind.Bush: Rock(root, new Vector3(0, -.1f, 0), new Vector3(1.1f, 1.4f, .9f), _leaf); break;
                case WorldPropKind.FallenLog:
                    Box(root, new Vector3(0, .3f, 0), new Vector3(.6f, .6f, 3.3f), _wood, solid: true);
                    Box(root, new Vector3(.5f, .35f, .2f), new Vector3(1.3f, .22f, .24f), _wood, 25f); break;
                case WorldPropKind.Branch:
                    Box(root, new Vector3(0, .07f, 0), new Vector3(.12f, .12f, 1.5f), _wood);
                    Box(root, new Vector3(.25f, .07f, .25f), new Vector3(.12f, .12f, .7f), _wood, 55f); break;
                case WorldPropKind.StartCamp:
                case WorldPropKind.AbandonedCamp:
                    Part(root, _tent, _cloth, new Vector3(-3, 0, 2), new Vector3(1.6f, kind == WorldPropKind.StartCamp ? 2.1f : 1f, 2), Quaternion.Euler(0, -20, 0));
                    Collider(root, new Vector3(-3, .75f, 2), new Vector3(2.4f, 1.5f, 3.5f), -20);
                    Rock(root, Vector3.zero, new Vector3(1.1f, .08f, 1.1f), _ash);
                    for (int i = 0; i < 9; i++) Rock(root, Ring(1.3f, 0, i, 9), new Vector3(.3f, .35f, .3f));
                    Box(root, new Vector3(3, .25f, 0), new Vector3(.5f, .5f, 2.7f), _wood, 20, true);
                    Box(root, new Vector3(1, .45f, 3), new Vector3(.9f, .9f, .9f), _wood, -10, true);
                    break;
                case WorldPropKind.Ruins:
                    Box(root, new Vector3(-2, 2.2f, 0), new Vector3(1.2f, 4.4f, 1.2f), _stone, solid: true);
                    Box(root, new Vector3(2, 2.2f, 0), new Vector3(1.2f, 4.4f, 1.2f), _stone, solid: true);
                    Box(root, new Vector3(0, 4.6f, 0), new Vector3(5.6f, .7f, 1.4f), _stone, solid: true);
                    for (int i = 0; i < 5; i++) Rock(root, new Vector3(-3 + i * 1.5f, 0, 2.5f), new Vector3(.65f, .6f + i * .12f, .7f));
                    break;
                case WorldPropKind.StoneCircle:
                    for (int i = 0; i < 7; i++)
                    { var p = Ring(4.2f, 0, i, 7); Rock(root, p, new Vector3(.65f, 2.6f + i % 3 * .5f, .75f)); Collider(root, p + Vector3.up, new Vector3(1, 2, 1)); }
                    Rock(root, Vector3.zero, new Vector3(1.4f, .55f, 1.4f)); break;
            }
        }

        private static void Combine(Transform root, WorldPropKind kind)
        {
            var filters = root.GetComponentsInChildren<MeshFilter>();
            foreach (var group in filters.GroupBy(f => f.GetComponent<MeshRenderer>().sharedMaterial))
            {
                var mesh = new Mesh { name = $"{kind}_{group.Key.name}" };
                mesh.CombineMeshes(group.Select(f => new CombineInstance { mesh = f.sharedMesh, transform = root.worldToLocalMatrix * f.transform.localToWorldMatrix }).ToArray());
                string path = $"{Root}/{mesh.name}.asset";
                var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (existing != null) { Object.DestroyImmediate(mesh); mesh = existing; }
                else AssetDatabase.CreateAsset(mesh, path);
                Part(root, mesh, group.Key, Vector3.zero, Vector3.one, Quaternion.identity);
            }
            foreach (var f in filters) Object.DestroyImmediate(f.gameObject);
        }
    }
}
