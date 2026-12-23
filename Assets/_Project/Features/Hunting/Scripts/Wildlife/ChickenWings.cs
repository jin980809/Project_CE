using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 닭이 푸드득 뛸 때만 펼치는 날개 한 쌍. 팩 닭은 날개가 몸통에 무늬로만 있고 날개 뼈가 없어서,
    // 깃털 모양 메시를 만들어 가슴 뼈에 붙인다. 색은 닭 텍스처를 그대로 쓴다(깃 = 꽁지, 덮깃 = 옆구리 자리).
    internal sealed class ChickenWings
    {
        const string Bone = "Chicken_Chest_01_01SHJnt";
        // 어깨 자리(모델 좌표, 오른쪽 기준).
        static readonly Vector3 Shoulder = new Vector3(.085f, .345f, .05f);
        // 날갯짓: 초당 횟수, 가운데 각도와 위아래로 젓는 각도(도), 접을 때 뒤로 젖히는 각도.
        const float Beats = 8, Middle = 12, Swing = 52, FoldBack = 65;
        const int Feathers = 9, Cover = 8;

        // 메시 좌표는 기본 자세의 모델 기준이라, 뼈에 붙인 mount(그 자세의 몸 방향) 밑에서 젓는다.
        readonly Transform mount, right, left;
        bool shown;

        /// <summary>model은 막 만든 기본 자세여야 한다(어깨 자리를 그 자세에서 잡는다).</summary>
        internal ChickenWings(Transform model, Mesh mesh, Material material)
        {
            var bone = model;
            foreach (var t in model.GetComponentsInChildren<Transform>())
                if (t.name == Bone) { bone = t; break; }
            var body = model.parent;
            mount = new GameObject("Wings").transform;
            mount.SetParent(body, false);
            mount.SetParent(bone, true);
            right = Wing("Right", 1, mesh, material);
            left = Wing("Left", -1, mesh, material);
            mount.gameObject.SetActive(false);
        }

        Transform Wing(string name, int side, Mesh mesh, Material material)
        {
            var wing = new GameObject(name).transform;
            wing.SetParent(mount, false);
            wing.localPosition = Vector3.Scale(Shoulder, new Vector3(side, 1, 1));
            wing.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            wing.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material;
            return wing;
        }

        /// <summary>open: 펼친 비율(0이면 감춘다). clock: 날갯짓 시간(초).</summary>
        internal void Pose(float open, float clock)
        {
            bool show = open > .01f;
            if (show != shown)
            {
                shown = show;
                mount.gameObject.SetActive(show);
            }
            if (!show) return;
            float up = (Middle + Swing * Mathf.Cos(clock * Beats * 2 * Mathf.PI)) * open, back = FoldBack * (1 - open);
            right.localRotation = Quaternion.Euler(0, 0, up) * Quaternion.Euler(0, back, 0);
            left.localRotation = Quaternion.Euler(0, 0, -up) * Quaternion.Euler(0, -back, 0);
            // 접을수록 작아져 몸통 속으로 사라진다. 왼쪽은 같은 메시를 뒤집어 쓴다.
            float size = Mathf.Lerp(.3f, 1, open);
            right.localScale = new Vector3(size, size, size);
            left.localScale = new Vector3(-size, size, size);
        }

        /// <summary>오른쪽 날개(어깨가 원점, x 바깥, z 앞). 깃 9장이 안쪽부터 바깥으로 부채처럼 펼쳐지고, 덮깃이 뿌리를 가린다.</summary>
        internal static Mesh Build()
        {
            var points = new List<Vector3>();
            var uvs = new List<Vector2>();
            var faces = new List<int>();
            for (int k = 0; k < Feathers; k++)
            {
                float s = k / (Feathers - 1f), angle = Mathf.Lerp(4, 82, s) * Mathf.Deg2Rad;
                var way = new Vector3(Mathf.Sin(angle), 0, -Mathf.Cos(angle));
                var side = new Vector3(way.z, 0, -way.x);
                var root = new Vector3(.02f + .13f * s, -.0025f * k, .012f * Mathf.Sin(s * Mathf.PI));
                float length = Mathf.Lerp(.13f, .19f, Mathf.Sin(s * 2.2f)), u = .08f + .036f * k;
                int first = points.Count;
                Row(0, .7f);
                Row(.55f, 1);
                Row(.88f, .7f);
                points.Add(root + way * length + Vector3.down * .012f);
                uvs.Add(new Vector2(u, .02f));
                for (int i = 0; i < 2; i++) Quad(first + i * 2, first + i * 2 + 1, first + i * 2 + 2, first + i * 2 + 3);
                faces.AddRange(new[] { first + 4, first + 6, first + 5 });

                void Row(float t, float wide)
                {
                    for (int e = -1; e <= 1; e += 2)
                    {
                        points.Add(root + way * (length * t) + side * (.024f * wide * e) + Vector3.down * (.012f * t * t));
                        uvs.Add(new Vector2(u + .015f * e * wide, Mathf.Lerp(.13f, .03f, t)));
                    }
                }
            }
            int cover = points.Count;
            for (int i = 0; i <= Cover; i++)
            {
                float s = i / (float)Cover;
                float front = .045f * Mathf.Sqrt(1 - s * s * s), rear = -.075f * Mathf.Sqrt(1 - s * s) - .004f;
                for (int j = 0; j < 3; j++)
                {
                    float t = j * .5f;
                    points.Add(new Vector3(.19f * s - .01f, .008f + .012f * Mathf.Sin(t * Mathf.PI) * (1 - .6f * s), Mathf.Lerp(front, rear, t)));
                    uvs.Add(new Vector2(Mathf.Lerp(.58f, .88f, s), Mathf.Lerp(.56f, .36f, t)));
                }
            }
            for (int i = 0; i < Cover; i++)
                for (int j = 0; j < 2; j++)
                    Quad(cover + i * 3 + j, cover + i * 3 + j + 1, cover + i * 3 + j + 3, cover + i * 3 + j + 4);
            // 얇은 판이라 아랫면도 따로 만든다(머티리얼은 한 면만 그린다).
            int count = points.Count, corners = faces.Count;
            points.AddRange(points.GetRange(0, count));
            uvs.AddRange(uvs.GetRange(0, count));
            for (int i = 0; i < corners; i += 3) faces.AddRange(new[] { faces[i] + count, faces[i + 2] + count, faces[i + 1] + count });

            var mesh = new Mesh { name = "Chicken wing" };
            mesh.SetVertices(points);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(faces, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;

            // a-b가 뿌리 쪽, c-d가 끝 쪽.
            void Quad(int a, int b, int c, int d) => faces.AddRange(new[] { a, c, b, b, c, d });
        }
    }
}
