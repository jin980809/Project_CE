using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 인벤토리 아이템 모델(Core ItemModels)을 사냥 쪽 코드가 쓰던 축에 맞춰 감싼다.
    /// 모델마다 가져오기 축이 달라도 같게 나오도록 회전을 정해 두지 않고 모양(상자)에서 방향을 찾는다.
    /// - 물고기: 머리 +z, 등 +y, 몸 한가운데가 원점(FishSchool.BuildMesh와 같은 축).
    /// - 창: 자루 끝이 원점, 촉이 +z, 길이는 원하는 길이로 맞춤(SurvivorBlade와 같은 축).
    /// 모델이 없으면 null을 돌려주고, 부르는 쪽은 예전 코드 모양을 쓴다.
    /// </summary>
    public static class ItemModelShape
    {
        /// <summary>물고기 모델. 원본 길이(약 .35m)에 scale을 곱한다.</summary>
        public static Transform Fish(ResourceType item, string name, Transform parent, float scale = 1f)
        {
            var visual = Spawn(item, out var root, name, parent);
            if (visual == null) return null;
            var box = LocalBox(root);
            int axis = Longest(box.size);
            // 꼬리지느러미가 길게 뻗어 있어서, 원점(몸 가운데)에서 더 가까운 끝이 머리다.
            var head = Vector3.zero;
            head[axis] = Mathf.Abs(box.max[axis]) <= Mathf.Abs(box.min[axis]) ? 1 : -1;
            // 나머지 두 축 중 높이가 더 크다(등지느러미). 등지느러미가 배보다 더 튀어나와 있다.
            int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
            int upAxis = box.size[a1] >= box.size[a2] ? a1 : a2;
            var up = Vector3.zero;
            up[upAxis] = Mathf.Abs(box.max[upAxis]) >= Mathf.Abs(box.min[upAxis]) ? 1 : -1;
            var turn = Quaternion.Inverse(Quaternion.LookRotation(head, up));
            visual.localRotation = turn * visual.localRotation;
            visual.localPosition = turn * (visual.localPosition - box.center);
            root.localScale = Vector3.one * scale;
            return root;
        }

        /// <summary>창 모델. 자루 끝이 원점, 촉이 +z, 전체 길이가 length(m).</summary>
        public static Transform Spear(string name, Transform parent, float length)
        {
            var visual = Spawn(ResourceType.Spear, out var root, name, parent);
            if (visual == null) return null;
            var box = LocalBox(root);
            int axis = Longest(box.size);
            // 촉 쪽이 원점(쥐는 곳)에서 더 멀다.
            var tip = Vector3.zero;
            tip[axis] = Mathf.Abs(box.max[axis]) >= Mathf.Abs(box.min[axis]) ? 1 : -1;
            int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
            var up = Vector3.zero;
            up[box.size[a1] >= box.size[a2] ? a2 : a1] = 1; // 돌촉의 납작한 면이 옆을 보게
            var turn = Quaternion.Inverse(Quaternion.LookRotation(tip, up));
            float size = box.size[axis];
            float fit = size > .01f ? length / size : 1f;
            // 자루 끝(촉 반대쪽)을 원점으로, 자루 가운데 선을 z축으로.
            var butt = box.center - tip * (size * .5f);
            visual.localRotation = turn * visual.localRotation;
            visual.localPosition = turn * (visual.localPosition - butt) * fit;
            visual.localScale *= fit;
            return root;
        }

        private static Transform Spawn(ResourceType item, out Transform root, string name, Transform parent)
        {
            root = null;
            var prefab = ItemModels.Prefab(item);
            if (prefab == null) return null;
            root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var visual = Object.Instantiate(prefab, root, false).transform;
            visual.localPosition = Vector3.zero;
            visual.localRotation = Quaternion.identity;
            // 보이기만 하는 모양이라 부딪힘과 그림자는 끈다(작은 소품이라 그림자가 거의 안 보임).
            foreach (var collider in visual.GetComponentsInChildren<Collider>()) Object.Destroy(collider);
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return visual;
        }

        // root 기준 모든 메시 꼭짓점 상자(메시 bounds 여덟 모서리로 어림).
        private static Bounds LocalBox(Transform root)
        {
            bool any = false;
            var box = new Bounds();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null) continue;
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    var p = root.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) box = new Bounds(p, Vector3.zero);
                    else box.Encapsulate(p);
                    any = true;
                }
            }
            return box;
        }

        private static int Longest(Vector3 size) => size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
    }
}
