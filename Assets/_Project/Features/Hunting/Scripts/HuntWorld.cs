using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // The level as the hunting code sees it: what is walkable ground and what blocks the way, chosen by physics layers.
    // On the island the Shore mesh is put on the ground layer and the trees and rocks on the obstacle layer
    // (see IslandField.Start). In another level, put its ground (a Terrain too) and its trees and rocks on these layers,
    // or point groundLayers and obstacleLayers in the Inspector at the layers it already uses.
    public sealed class HuntWorld
    {
        readonly int ground, obstacles;

        // 지면 레이어 마스크. 생존자가 디딘 것이 지형인지 가릴 때 쓴다.
        public int GroundMask => ground;

        // 장애물(나무·바위) 레이어 마스크. 카메라를 가리는 것을 찾을 때 쓴다.
        public int ObstacleMask => obstacles;

        // Covers every ground collider. Spawn points are sampled inside it and ground rays start above it.
        public Bounds Area { get; }

        public HuntWorld(LayerMask ground, LayerMask obstacles)
        {
            this.ground = ground;
            this.obstacles = obstacles;
            bool any = false;
            var area = new Bounds();
            foreach (var c in Object.FindObjectsByType<Collider>(FindObjectsSortMode.None))
            {
                if (c.isTrigger || (ground & (1 << c.gameObject.layer)) == 0) continue;
                if (any) area.Encapsulate(c.bounds);
                else area = c.bounds;
                any = true;
            }
            if (!any) throw new System.InvalidOperationException("HuntWorld: no colliders on the ground layers");
            Area = area;
        }

        public bool Ground(Ray ray, out RaycastHit hit, float distance) =>
            Physics.Raycast(ray, out hit, distance, ground, QueryTriggerInteraction.Ignore);

        public bool Obstacle(Ray ray, out RaycastHit hit, float distance) =>
            Physics.Raycast(ray, out hit, distance, obstacles, QueryTriggerInteraction.Ignore);

        public bool Obstacle(Ray ray, float distance) =>
            Physics.Raycast(ray, distance, obstacles, QueryTriggerInteraction.Ignore);
    }
}
