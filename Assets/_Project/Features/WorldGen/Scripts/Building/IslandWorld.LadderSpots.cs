using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    // 사다리는 사람이 벽 앞에서 바로 찾아 놓는다(Core LadderFitter). 섬은 사다리를 놓지 않을 나무만 알려 준다.
    // 전에는 돌산·바위마다 자리를 미리 계산해 예비로 두었는데, 섬 여는 시간을 1.6초 쓰고도 벽에서 못 찾는 곳을 채운 적이 없어 지웠다(12-22 측정: 60곳 중 0곳).
    public sealed partial class IslandWorld
    {
        private void ShareTreesWithLadders()
        {
            if (!Application.isPlaying || _generated == null) return;
            // 방금 놓은 표지판·구조물의 충돌을 반영한다. 이 뒤에 시작 자리를 잡는 단계가 있다.
            Physics.SyncTransforms();
            LadderFitter.SetTrees(FindTreeColliders());
        }

        // 나무 줄기(큰 나무의 발판 포함). 큰 나무의 통은 베어 쓰러뜨려 얻는다(L01 5-3).
        private List<Collider> FindTreeColliders()
        {
            var trees = new List<Collider>();
            foreach (var collider in _generated.GetComponentsInChildren<Collider>(true))
                for (var t = collider.transform; t != null && t != _generated; t = t.parent)
                {
                    if (!ColliderFit.LooksLikeTree(t.name)) continue;
                    trees.Add(collider);
                    break;
                }
            return trees;
        }
    }
}
