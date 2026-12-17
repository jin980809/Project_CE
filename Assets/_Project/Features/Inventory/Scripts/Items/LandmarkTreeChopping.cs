using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Inventory
{
    /// <summary>
    /// 큰 나무 기믹(GDD 4-1): 섬 생성이 Core <see cref="ChoppableLandmarks"/>로 내놓은 나무를 벨 수 있는 채집물로 만든다.
    /// 찍기·쓰러뜨리기·멀티·저장은 보통 나무와 같은 <see cref="ResourceNode"/>를 그대로 쓴다. 여럿이 찍으면 횟수가 합쳐지고,
    /// 마지막 일격을 넣은 사람의 반대쪽으로 쓰러지며, 그루터기가 남는다.
    /// 쓰러지면 Core로 알려 섬 생성이 꼭대기의 연료통을 떨어뜨린다.
    /// </summary>
    internal static class LandmarkTreeChopping
    {
        private static readonly HashSet<ResourceNode> Trees = new HashSet<ResourceNode>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Register()
        {
            Trees.Clear();
            ChoppableLandmarks.Prepare = Prepare;
            ResourceNode.Fallen -= OnFallen;
            ResourceNode.Fallen += OnFallen;
        }

        private static bool Prepare(GameObject tree, int strikes, int logPieces, float radius)
        {
            if (tree.GetComponent<ResourceNode>() != null) return false;
            Trees.RemoveWhere(t => t == null);
            var node = ResourceNode.AddLandmarkTree(tree, strikes, logPieces, radius);
            Trees.Add(node);
            // 줄기 모양 충돌체는 모델 레이어(기본)를 따라가므로, 길 찾기·건축이 알아보게 장애물 레이어로 옮긴다.
            foreach (var c in tree.GetComponentsInChildren<Collider>(true))
                if (!c.isTrigger) c.gameObject.layer = WorldLayers.Obstacle;
            return true;
        }

        private static void OnFallen(ResourceNode node, float yaw, bool animate)
        {
            if (node != null && Trees.Contains(node)) ChoppableLandmarks.RaiseFelled(node.gameObject, yaw, animate);
        }
    }
}
