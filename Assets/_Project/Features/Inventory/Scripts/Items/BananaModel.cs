using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>코드로 만드는 바나나 모양(모델이 없어 임시): 나무에 달린 송이와 바닥에 떨어진 한 손. 모양·재질은 하나를 모두가 같이 쓴다.</summary>
    internal static class BananaModel
    {
        private const float Length = .2f, Thick = .022f;
        private const int Around = 5, Along = 6;

        private static Mesh _bunch, _hand;
        private static Material _yellow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _bunch = _hand = null;
            _yellow = null;
        }

        /// <summary>나무에 달리는 송이(위쪽이 원점, 아래로 약 .55m).</summary>
        public static GameObject Bunch(Transform parent) => Make("Bananas", parent, _bunch != null ? _bunch : _bunch = Build(3, 7, .06f, true));

        /// <summary>바닥에 떨어진 바나나 몇 개(가운데가 원점).</summary>
        public static GameObject Hand(Transform parent) => Make("Banana", parent, _hand != null ? _hand : _hand = Build(1, 3, .03f, false));

        private static GameObject Make(string name, Transform parent, Mesh mesh)
        {
            if (_yellow == null)
            {
                var lit = RuntimeMaterials.Lit;
                if (lit != null)
                {
                    _yellow = new Material(lit) { name = "Banana", hideFlags = HideFlags.DontSave, color = ItemColors.Of(ResourceType.Banana) };
                    if (_yellow.HasProperty("_Smoothness")) _yellow.SetFloat("_Smoothness", .25f);
                }
            }
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = _yellow;
            return go;
        }

        // rows단으로 돌려 붙인 바나나. hanging이면 줄기 둘레에서 바깥으로 나와 위로 휘고, 아니면 나란히 눕는다.
        private static Mesh Build(int rows, int perRow, float ring, bool hanging)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            for (int row = 0; row < rows; row++)
                for (int i = 0; i < perRow; i++)
                {
                    if (hanging)
                    {
                        var turn = Quaternion.Euler(0f, 360f * (i + row * .5f) / perRow, 0f);
                        Add(vertices, triangles, turn * Vector3.forward * ring + Vector3.down * (.2f + row * .15f), turn);
                    }
                    else Add(vertices, triangles, new Vector3((i - (perRow - 1) * .5f) * ring * 1.3f, Thick, -Length * .5f), Quaternion.Euler(0f, (i - 1) * 9f, 90f));
                }
            var mesh = new Mesh { name = hanging ? "BananaBunch" : "BananaHand", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // 앞(z)으로 나가며 위(y)로 휘는 바나나 하나. 양 끝은 뾰족하다.
        private static void Add(List<Vector3> vertices, List<int> triangles, Vector3 root, Quaternion turn)
        {
            int first = vertices.Count;
            for (int s = 0; s <= Along; s++)
            {
                float t = (float)s / Along, bend = t * 75f * Mathf.Deg2Rad;
                float reach = Length / (75f * Mathf.Deg2Rad);
                var center = new Vector3(0f, reach * (1f - Mathf.Cos(bend)), reach * Mathf.Sin(bend));
                var up = new Vector3(0f, Mathf.Cos(bend), -Mathf.Sin(bend));
                float radius = Thick * Mathf.Clamp(Mathf.Sin(Mathf.PI * Mathf.Lerp(.08f, .94f, t)) * 1.25f, .2f, 1f);
                for (int a = 0; a < Around; a++)
                {
                    float angle = 2f * Mathf.PI * a / Around;
                    vertices.Add(root + turn * (center + (Vector3.right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * radius));
                }
            }
            for (int s = 0; s < Along; s++)
                for (int a = 0; a < Around; a++)
                {
                    int p = first + s * Around + a, q = first + s * Around + (a + 1) % Around;
                    triangles.Add(p); triangles.Add(q); triangles.Add(p + Around);
                    triangles.Add(q); triangles.Add(q + Around); triangles.Add(p + Around);
                }
            int tip = first + Along * Around;
            for (int a = 1; a < Around - 1; a++)
            {
                triangles.Add(first); triangles.Add(first + a + 1); triangles.Add(first + a);
                triangles.Add(tip); triangles.Add(tip + a); triangles.Add(tip + a + 1);
            }
        }
    }
}
