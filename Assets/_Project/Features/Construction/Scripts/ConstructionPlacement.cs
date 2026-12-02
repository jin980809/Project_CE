using UnityEngine;

namespace ProjectCE.Features.Construction
{
    public static class ConstructionPlacement
    {
        private static readonly Collider[] Overlaps = new Collider[128];
        private static readonly RaycastHit[] Hits = new RaycastHit[128];
        private const int Mask = ~(1 << 2);

        public static bool TryGround(Ray ray, float distance, out RaycastHit ground)
        {
            ground = default;
            float nearest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(ray, Hits, distance, Mask, QueryTriggerInteraction.Ignore);
            if (count == Hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].distance >= nearest || Hits[i].collider.GetComponentInParent<BuildSurface>() == null) continue;
                ground = Hits[i];
                nearest = Hits[i].distance;
            }
            return nearest < float.PositiveInfinity;
        }

        public static bool CanPlace(ConstructionBlueprint blueprint, Vector3 position, Quaternion rotation, out string reason)
        {
            reason = "설치할 수 있습니다";
            Vector2 half = blueprint.Footprint * .5f;
            for (int i = 0; i < 5; i++)
            {
                Vector3 offset = i == 0 ? Vector3.zero : new Vector3((i <= 2 ? -1 : 1) * half.x, 0, (i % 2 == 0 ? -1 : 1) * half.y);
                Vector3 sample = position + rotation * offset;
                if (!TryGround(new Ray(sample + Vector3.up * 5f, Vector3.down), 10f, out var ground))
                {
                    reason = "구조물 전체가 땅 위에 있어야 합니다";
                    return false;
                }
                if (ground.point.y < .2f)
                {
                    reason = "물가에서는 건설할 수 없습니다";
                    return false;
                }
                if (ground.normal.y < .94f || Mathf.Abs(ground.point.y - position.y) > .26f)
                {
                    reason = "더 평평한 곳을 선택하세요";
                    return false;
                }
            }
            Vector3 center = position + Vector3.up * (blueprint.Height * .5f + .08f);
            Vector3 extents = new Vector3(Mathf.Max(.06f, half.x - .02f), blueprint.Height * .5f - .02f, Mathf.Max(.06f, half.y - .02f));
            int count = Physics.OverlapBoxNonAlloc(center, extents, Overlaps, rotation, Mask, QueryTriggerInteraction.Ignore);
            if (count == Overlaps.Length)
            {
                reason = "주변 공간이 부족합니다";
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (Overlaps[i].GetComponentInParent<BuildSurface>() != null) continue;
                reason = "다른 물체나 캐릭터와 겹칩니다";
                return false;
            }
            return true;
        }
    }
}
