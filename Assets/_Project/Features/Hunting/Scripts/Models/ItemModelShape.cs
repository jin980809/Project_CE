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
            // 나머지 두 축 중 높이가 더 크다(등지느러미). 등지느러미가 배보다 더 튀어나와 있다.
            int a1 = (axis + 1) % 3, a2 = (axis + 2) % 3;
            int upAxis = box.size[a1] >= box.size[a2] ? a1 : a2;
            var head = Vector3.zero;
            head[axis] = HeadSign(root, box, axis, upAxis == a1 ? a2 : a1);
            var up = Vector3.zero;
            up[upAxis] = Mathf.Abs(box.max[upAxis]) >= Mathf.Abs(box.min[upAxis]) ? 1 : -1;
            var turn = Quaternion.Inverse(Quaternion.LookRotation(head, up));
            visual.localRotation = turn * visual.localRotation;
            visual.localPosition = turn * (visual.localPosition - box.center);
            root.localScale = Vector3.one * scale;
            return root;
        }

        /// <summary>방향을 바꾸지 않고 몸 한가운데만 원점에 맞춘 모델(통게).</summary>
        public static Transform Whole(ResourceType item, string name, Transform parent)
        {
            var visual = Spawn(item, out var root, name, parent);
            if (visual == null) return null;
            visual.localPosition -= LocalBox(root).center;
            return root;
        }

        /// <summary>가장 긴 쪽이 size(m)가 되게 맞추고 바닥 가운데를 원점에 둔 모델(프라이팬 위 재료).</summary>
        public static Transform Resting(ResourceType item, string name, Transform parent, float size)
        {
            var visual = Spawn(item, out var root, name, parent);
            if (visual == null) return null;
            var box = LocalBox(root);
            visual.localPosition -= new Vector3(box.center.x, box.min.y, box.center.z);
            float longest = box.size[Longest(box.size)];
            if (longest > .001f) root.localScale = Vector3.one * (size / longest);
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

        // 물고기 머리 쪽(+1이면 길이 축 +쪽). 꼬리지느러미는 얇은 판이라, 양 끝 HeadEnd(길이 비율)의 몸 두께(widthAxis 폭)가 두꺼운 쪽이 머리다.
        // 예전에는 "원점(몸 가운데)에서 더 가까운 끝이 머리"로 봤는데, 날생선 모델을 팩 농어(PackFishItem)로 바꾸며 몸 한가운데를 원점으로
        // 옮기고 앞으로 조금 밀어(Nudge) 둬서 머리가 더 멀어졌다. 그래서 헤엄치는 물고기·작살·낚싯바늘 물고기가 모두 뒤를 보고 있었다(12-18 사용자).
        // 메시를 읽을 수 없으면 예전 방식으로 본다.
        const float HeadEnd = .15f;
        private static float HeadSign(Transform root, Bounds box, int axis, int widthAxis)
        {
            float length = box.size[axis], lowEnd = box.min[axis] + length * HeadEnd, highEnd = box.max[axis] - length * HeadEnd;
            float lowMin = float.MaxValue, lowMax = float.MinValue, highMin = float.MaxValue, highMax = float.MinValue;
            var vertices = new System.Collections.Generic.List<Vector3>();
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                mesh.GetVertices(vertices);
                foreach (var v in vertices)
                {
                    var p = root.InverseTransformPoint(filter.transform.TransformPoint(v));
                    float w = p[widthAxis];
                    if (p[axis] <= lowEnd) { lowMin = Mathf.Min(lowMin, w); lowMax = Mathf.Max(lowMax, w); }
                    else if (p[axis] >= highEnd) { highMin = Mathf.Min(highMin, w); highMax = Mathf.Max(highMax, w); }
                }
            }
            if (lowMax >= lowMin && highMax >= highMin) return highMax - highMin >= lowMax - lowMin ? 1 : -1;
            return Mathf.Abs(box.max[axis]) <= Mathf.Abs(box.min[axis]) ? 1 : -1;
        }

        private static int Longest(Vector3 size) => size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
    }
}
