using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 섬에 놓는 나무·바위·소품의 충돌을 실제 모양에 맞춥니다.
    /// 12-10 사용자: 나무 콜라이더가 나무와 맞지 않고(에셋 기본 캡슐이 잎까지 덮거나 옆으로 비껴 있음),
    /// 콜라이더가 아예 없는 소품도 있어 섬을 만들 때 한 번에 고친다. 프리팹 에셋은 건드리지 않는다.
    /// - 나무: 기존 막는 콜라이더를 지우고 줄기에만 캡슐을 둔다(기울어진 야자는 기울기 그대로).
    /// - 그 밖(바위·잔해 등): 막는 콜라이더가 하나도 없을 때만 메시 모양대로 넣는다.
    /// 채집물(ResourceNode)은 Awake에서 콜라이더 목록을 모으므로, 꺼진 부모 아래에서 고친 뒤 옮겨야 한다(IslandWorld.Spawn 쪽에서 처리).
    /// </summary>
    public static class ColliderFit
    {
        // Pure Nature·우리 모델 이름 기준. 덤불(Bush)은 지나갈 수 있어야 해서 나무로 보지 않는다.
        private static readonly string[] TreeWords = { "coconut", "palm", "pandan", "oak", "tree", "banana", "bamboo", "trunk" };
        private static readonly string[] TrunkMaterialWords = { "bark", "trunk", "wood", "stem", "stalk" };
        private const string TrunkName = "TrunkCollider";

        // 12-11 사용자: "큰나무 콜라이더 다시" — Pure Nature 나무 메시는 읽을 수 없어(isReadable 0) 줄기 굵기를 못 재고,
        // 줄기 재질이 가지까지 덮어 상자도 커서 반지름이 최소값(세계 0.45m)에 걸렸다. 크게 놓은 나무는 줄기 안으로 들어갔다.
        // 그래서 원본 FBX를 Blender로 재 둔 밑동 반지름(모델 단위, 밑동 3~15% 높이 정점의 평균~최대 사이)을 쓰고 나무 배율을 곱한다.
        private static readonly (string Key, float Radius)[] KnownTrunks =
        {
            ("coconut1", 0.20f), ("coconut2", 0.37f), ("coconut3", 0.50f), ("coconut4", 0.46f), ("coconut5", 0.55f), ("coconut6", 0.55f),
            ("pandanace1", 0.55f), ("pandanace2", 0.45f), ("pandanace3", 0.42f),
            ("oak_broad", 0.40f), ("oak_ridge", 0.33f), ("oak_tall", 0.33f), ("bananatree", 0.26f),
        };
        // 줄기 캡슐 높이: 사람이 부딪히는 아래쪽만 막으면 된다(야자는 위로 갈수록 기울어 길게 세우면 줄기에서 벗어난다).
        private const float KnownTrunkHeight = 3f;

        public static bool LooksLikeTree(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            name = name.ToLowerInvariant();
            if (name.Contains("bush")) return false;
            foreach (var w in TreeWords)
                if (name.Contains(w)) return true;
            return false;
        }

        /// <summary>이름을 보고 나무면 줄기 캡슐, 아니면 빠진 콜라이더만 채웁니다.</summary>
        public static void Fit(GameObject go, string prefabName)
        {
            if (go == null) return;
            if (!LooksLikeTree(prefabName)) EnsureSolid(go);
            else if (!FitKnownTree(go, prefabName)) FitTree(go);
        }

        /// <summary>잰 값이 있는 나무(Pure Nature 야자·판다누스)면 밑동에 그 굵기의 세운 캡슐을 둡니다. 없으면 false.</summary>
        private static bool FitKnownTree(GameObject go, string prefabName)
        {
            string name = prefabName.ToLowerInvariant();
            float modelRadius = 0f;
            string key = null;
            foreach (var known in KnownTrunks)
                if (name.Contains(known.Key)) { modelRadius = known.Radius; key = known.Key; break; }
            if (modelRadius <= 0f) return false;

            var root = go.transform;
            var old = root.Find(TrunkName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) Object.DestroyImmediate(c);

            // 배율은 나무 메시(이름에 모델 이름이 든 LOD) 쪽에서 읽는다(채집 프리팹이 모델을 한 번 더 감싸 배율을 줄 수 있다).
            // 배율이 고르지 않으면 가로 배율의 큰 쪽을 쓴다(줄기보다 작게 막는 것보다 조금 크게 막는 편이 낫다).
            var ls = root.lossyScale;
            var meshScale = ls;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.name.ToLowerInvariant().Contains(key)) continue;
                meshScale = filter.transform.lossyScale;
                break;
            }
            float radius = modelRadius * Mathf.Max(Mathf.Abs(meshScale.x), Mathf.Abs(meshScale.z));
            radius = Mathf.Max(radius, 0.12f);
            // 나무 원점이 땅 높이다(모델 밑은 땅속으로 묻혀 있어 그보다 0.5m 아래부터 세운다).
            float bottomY = root.position.y - 0.5f;
            float height = Mathf.Max(KnownTrunkHeight + 0.5f, radius * 2f + 1f);
            var holder = new GameObject(TrunkName);
            holder.layer = go.layer;
            holder.transform.SetParent(root, false);
            holder.transform.SetPositionAndRotation(new Vector3(root.position.x, bottomY + height * 0.5f, root.position.z), Quaternion.identity);
            holder.transform.localScale = new Vector3(1f / Safe(ls.x), 1f / Safe(ls.y), 1f / Safe(ls.z));
            var capsule = holder.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = Vector3.zero;
            return true;
        }

        /// <summary>막는 콜라이더가 하나도 없으면 메시마다 메시 콜라이더(읽을 수 없으면 상자)를 넣습니다.</summary>
        public static void EnsureSolid(GameObject go)
        {
            if (go == null) return;
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) return;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || filter.GetComponent<Renderer>() == null) continue;
                if (IsDecalLike(mesh)) continue;
                if (mesh.isReadable)
                {
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh;
                }
                else
                {
                    // 빌드에서 읽을 수 없는 메시는 메시 콜라이더를 만들 수 없어 모양을 감싸는 상자로 대신한다.
                    var box = filter.gameObject.AddComponent<BoxCollider>();
                    box.center = mesh.bounds.center;
                    box.size = mesh.bounds.size;
                }
            }
        }

        /// <summary>나무 줄기에만 캡슐을 둡니다. 잎은 지나가고, 줄기는 막습니다.</summary>
        public static void FitTree(GameObject go)
        {
            if (go == null) return;
            var root = go.transform;
            var old = root.Find(TrunkName);
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var points = new List<Vector3>(2048);
            float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
            bool anyReadable = false;
            Bounds trunkBox = default;
            bool hasTrunkBox = false;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null) continue;
                var m = filter.transform.localToWorldMatrix;
                var b = WorldBounds(mesh.bounds, m);
                minY = Mathf.Min(minY, b.min.y);
                maxY = Mathf.Max(maxY, b.max.y);
                if (mesh.isReadable)
                {
                    anyReadable = true;
                    var verts = mesh.vertices;
                    // 줄기를 찾는 데는 줄기 재질의 정점만 쓴다(재질 이름으로 못 찾으면 전부).
                    var trunkSubs = TrunkSubmeshes(mesh, renderer);
                    if (trunkSubs.Count == 0)
                    {
                        foreach (var v in verts) points.Add(m.MultiplyPoint3x4(v));
                    }
                    else
                    {
                        foreach (int s in trunkSubs)
                            foreach (int i in mesh.GetIndices(s)) points.Add(m.MultiplyPoint3x4(verts[i]));
                    }
                }
                else
                {
                    foreach (int s in TrunkSubmeshes(mesh, renderer))
                    {
                        var sb = WorldBounds(mesh.GetSubMesh(s).bounds, m);
                        if (!hasTrunkBox) { trunkBox = sb; hasTrunkBox = true; }
                        else trunkBox.Encapsulate(sb);
                    }
                }
            }
            if (float.IsInfinity(minY)) return;
            float height = maxY - minY;
            if (height < 0.3f) { EnsureSolid(go); return; }

            // 기존 막는 콜라이더는 대개 잎까지 덮는 큰 캡슐이라 지운다(트리거는 상호작용용일 수 있어 둔다).
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) Object.DestroyImmediate(c);

            Vector3 bottom, top;
            float radius;
            if (anyReadable && points.Count > 8)
            {
                // 밑동(바닥~0.8m)과 그 위 두 구간의 가운데를 이어 기울기를 잡는다.
                float band = Mathf.Clamp(height * 0.08f, 0.4f, 0.9f);
                float trunkTop = minY + Mathf.Clamp(height * 0.55f, 1.6f, 7f);
                bottom = BandCenter(points, minY, minY + band, out radius);
                var mid = BandCenter(points, trunkTop - band, trunkTop, out float topRadius);
                if (float.IsNaN(bottom.x)) bottom = new Vector3(root.position.x, minY, root.position.z);
                if (float.IsNaN(mid.x) || topRadius <= 0f) mid = bottom + Vector3.up * (trunkTop - minY);
                else radius = (radius + topRadius) * 0.5f;
                bottom.y = minY;
                top = mid;
                radius = Mathf.Clamp(radius, 0.12f, 0.8f);
            }
            else
            {
                float r = hasTrunkBox ? Mathf.Min(trunkBox.size.x, trunkBox.size.z) * 0.5f : height * 0.03f;
                radius = Mathf.Clamp(r, 0.15f, 0.45f);
                var c = hasTrunkBox ? trunkBox.center : root.position;
                bottom = new Vector3(root.position.x, minY, root.position.z);
                // 줄기 상자가 한쪽으로 치우쳐 있으면 기운 나무로 보고 그쪽으로 기울인다.
                var lean = new Vector3(c.x - bottom.x, 0f, c.z - bottom.z);
                float trunkLen = Mathf.Clamp(height * 0.5f, 1.6f, 5f);
                top = bottom + Vector3.up * trunkLen + lean;
            }

            var axis = top - bottom;
            if (axis.magnitude < 0.5f) axis = Vector3.up * 1.6f;
            var holder = new GameObject(TrunkName);
            holder.layer = go.layer;
            holder.transform.SetParent(root, false);
            holder.transform.SetPositionAndRotation(bottom + axis * 0.5f, Quaternion.FromToRotation(Vector3.up, axis.normalized));
            // 부모 배율을 되돌려 캡슐이 찌그러지지 않게 한다.
            var ls = root.lossyScale;
            holder.transform.localScale = new Vector3(1f / Safe(ls.x), 1f / Safe(ls.y), 1f / Safe(ls.z));
            var capsule = holder.AddComponent<CapsuleCollider>();
            capsule.direction = 1;
            capsule.radius = radius;
            capsule.height = axis.magnitude + radius * 2f;
            capsule.center = Vector3.zero;
        }

        private static float Safe(float v) => Mathf.Abs(v) < 1e-4f ? 1f : v;

        // 줄기로 보이는 서브메시 번호. 재질 이름에 나무껍질 말이 있으면 그것들, 없으면 가로로 가장 좁은 것 하나.
        private static List<int> TrunkSubmeshes(Mesh mesh, Renderer renderer)
        {
            var list = new List<int>();
            var mats = renderer.sharedMaterials;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var mat = s < mats.Length ? mats[s] : null;
                if (mat == null) continue;
                var n = mat.name.ToLowerInvariant();
                foreach (var w in TrunkMaterialWords)
                    if (n.Contains(w)) { list.Add(s); break; }
            }
            if (list.Count > 0 || mesh.subMeshCount < 2) return list;
            int best = -1;
            float bestArea = float.PositiveInfinity;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var b = mesh.GetSubMesh(s).bounds;
                if (b.size.y < 0.5f) continue;
                float area = b.size.x * b.size.z / b.size.y;
                if (area < bestArea) { bestArea = area; best = s; }
            }
            if (best >= 0) list.Add(best);
            return list;
        }

        private static Vector3 BandCenter(List<Vector3> points, float y0, float y1, out float radius)
        {
            var sum = Vector3.zero;
            int n = 0;
            foreach (var p in points)
                if (p.y >= y0 && p.y <= y1) { sum += p; n++; }
            radius = 0f;
            if (n == 0) return new Vector3(float.NaN, 0f, 0f);
            var c = sum / n;
            // 바깥으로 튄 정점(뿌리·잎 끝)에 끌리지 않게 평균 거리를 반지름으로 쓴다.
            float d = 0f;
            foreach (var p in points)
                if (p.y >= y0 && p.y <= y1) d += new Vector2(p.x - c.x, p.z - c.z).magnitude;
            radius = d / n * 1.05f;
            return c;
        }

        private static Bounds WorldBounds(Bounds local, Matrix4x4 m)
        {
            var c = local.center;
            var e = local.extents;
            var b = new Bounds(m.MultiplyPoint3x4(c), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                var corner = c + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                b.Encapsulate(m.MultiplyPoint3x4(corner));
            }
            return b;
        }

        // 바닥에 붙인 얇은 판(그림자·자국)에는 콜라이더를 넣지 않는다.
        private static bool IsDecalLike(Mesh mesh) => mesh.bounds.size.y < 0.02f && mesh.bounds.size.x > 0.2f;
    }
}
