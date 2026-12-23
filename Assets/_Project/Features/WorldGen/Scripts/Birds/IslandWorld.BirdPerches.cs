using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 심은 나무마다 새가 앉을 가지 자리(BirdPerchTable)를 월드 좌표로 모아 사냥 쪽에 내준다(Core IBirdPerches).
    // 씬에는 아무것도 저장하지 않아서, 씬에 미리 배치된 섬도 다시 굽지 않고 쓸 수 있다.
    public sealed partial class IslandWorld : IBirdPerches
    {
        private List<BirdPerch> _birdPerches;

        public IReadOnlyList<BirdPerch> BirdPerches => _birdPerches;

        private void BuildBirdPerches()
        {
            if (!Application.isPlaying) return;
            var perches = new List<BirdPerch>();
            int trees = 0;
            foreach (var go in _objects.Values)
            {
                if (go == null) continue;
                string name = go.name;
                int mark = name.LastIndexOf('#');
                if (mark > 0) name = name.Substring(0, mark);
                if (!BirdPerchTable.TryGet(name, out var seats)) continue;
                var lods = go.GetComponentInChildren<LODGroup>();
                var tree = lods != null ? lods.GetLODs()[0].renderers[0] : null;
                if (tree == null) continue;
                trees++;
                foreach (var seat in seats) perches.Add(new BirdPerch(go.transform.TransformPoint(seat), tree));
            }
            _birdPerches = perches;
            Debug.Log($"[IslandWorld] 새 자리: 판다누스 {trees}그루에 {perches.Count}곳", this);
        }
    }
}
