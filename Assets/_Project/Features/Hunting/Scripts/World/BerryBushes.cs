using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 섬의 덤불(지형 나무로 심은 Bush 프로토타입)에서 열매를 딴 기록. 맨손으로 E를 누르면 IslandField가 묻는다.
    /// 덤불은 지형 나무라 콜라이더도 오브젝트도 없어서, 지형 데이터에서 위치를 읽어 둔다.
    /// 딴 덤불은 RegrowSeconds 뒤에 다시 열린다. 저장하지 않으므로 씬을 다시 열면 모두 열려 있다.
    /// </summary>
    public sealed class BerryBushes
    {
        // 다시 열리는 시간(초, 임시값), 덤불 반지름 = 지형 나무 가로 크기 × 이 값(m, Bush 모델 기준 임시값).
        public const float RegrowSeconds = 300f;
        const float RadiusPerScale = .45f;
        // 프리팹 이름이 이것으로 시작하는 지형 나무를 덤불로 본다(WorldGen의 Bush1~3).
        const string BushPrefix = "Bush";

        readonly List<Vector3> centers = new List<Vector3>();
        readonly List<float> radii = new List<float>();
        // 덤불 위치(반올림) → 다시 열리는 시각. 섬을 다시 만들어 순서가 바뀌어도 같은 덤불을 찾게 위치로 기억한다.
        readonly Dictionary<Vector3Int, float> pickedUntil = new Dictionary<Vector3Int, float>();
        Terrain source;
        int sourceCount = -1;

        /// <summary>position에서 덤불 가장자리까지 reach(m) 안인 가장 가까운 덤불 번호. 없으면 -1.</summary>
        public int Find(Vector3 position, float reach)
        {
            Refresh();
            int best = -1;
            float bestGap = reach;
            for (int i = 0; i < centers.Count; i++)
            {
                var c = centers[i];
                if (Mathf.Abs(c.y - position.y) > 3f) continue;
                float dx = c.x - position.x, dz = c.z - position.z;
                float gap = Mathf.Sqrt(dx * dx + dz * dz) - radii[i];
                if (gap > bestGap) continue;
                bestGap = gap;
                best = i;
            }
            return best;
        }

        public Vector3 Center(int bush) => centers[bush];
        public float Radius(int bush) => radii[bush];
        public bool Ready(int bush) => RegrowLeft(bush) <= 0;

        public float RegrowLeft(int bush) =>
            pickedUntil.TryGetValue(Key(bush), out var until) ? Mathf.Max(0, until - Time.time) : 0;

        public void Pick(int bush) => pickedUntil[Key(bush)] = Time.time + RegrowSeconds;

        Vector3Int Key(int bush) => Vector3Int.RoundToInt(centers[bush] * 4f);

        // 지형이 바뀌었거나(섬을 다시 만듦) 나무 수가 바뀌었을 때만 다시 읽는다.
        void Refresh()
        {
            var terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null)
            {
                centers.Clear();
                radii.Clear();
                source = null;
                return;
            }
            var data = terrain.terrainData;
            if (terrain == source && data.treeInstanceCount == sourceCount) return;
            source = terrain;
            sourceCount = data.treeInstanceCount;
            centers.Clear();
            radii.Clear();

            var prototypes = data.treePrototypes;
            var isBush = new bool[prototypes.Length];
            for (int p = 0; p < prototypes.Length; p++)
                isBush[p] = prototypes[p].prefab != null && prototypes[p].prefab.name.StartsWith(BushPrefix, System.StringComparison.OrdinalIgnoreCase);

            var origin = terrain.GetPosition();
            var size = data.size;
            foreach (var tree in data.treeInstances)
            {
                if (tree.prototypeIndex < 0 || tree.prototypeIndex >= isBush.Length || !isBush[tree.prototypeIndex]) continue;
                centers.Add(origin + Vector3.Scale(tree.position, size));
                radii.Add(RadiusPerScale * tree.widthScale);
            }
        }
    }
}
