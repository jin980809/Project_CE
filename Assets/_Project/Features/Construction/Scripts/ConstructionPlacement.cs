using UnityEngine;

namespace ProjectCE.Features.Construction
{
    public static class ConstructionPlacement
    {
        private static readonly Collider[] Overlaps = new Collider[128];
        private static readonly RaycastHit[] Hits = new RaycastHit[128];
        private const int Mask = ~(1 << 2);
        private const float MaxFoundationDrop = 2.05f;
        private static readonly float FoundationNormal = Mathf.Cos(25f * Mathf.Deg2Rad);

        public static bool TryFoundation(ref Pose pose, bool snapped, out float skirt, out string reason)
        {
            skirt = 0f;
            reason = "토대 전체를 받치는 지면이 필요합니다";
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int z = -2; z <= 2; z++)
                for (int x = -2; x <= 2; x++)
                {
                    Vector3 sample = pose.position + pose.rotation * new Vector3(x * .74f, 0, z * .74f);
                    if (!TryGround(new Ray(sample + Vector3.up * 4f, Vector3.down), 8f, out var hit)) return false;
                    if (hit.normal.y < FoundationNormal)
                    {
                        reason = "경사가 25°를 넘는 지면에는 토대를 놓을 수 없어요";
                        return false;
                    }
                    low = Mathf.Min(low, hit.point.y);
                    high = Mathf.Max(high, hit.point.y);
                }
            float level = snapped ? pose.position.y : high + .025f;
            if (high > level + .025f || level - low > MaxFoundationDrop)
            {
                reason = "지면과 높이 차이가 너무 큽니다";
                return false;
            }
            pose.position.y = level;
            skirt = Mathf.Max(.04f, level - low + .06f);
            return true;
        }

        public static bool TryGround(Ray ray, float distance, out RaycastHit ground)
        {
            ground = default;
            float nearest = float.PositiveInfinity;
            int count = Physics.RaycastNonAlloc(ray, Hits, distance, Mask, QueryTriggerInteraction.Ignore);
            if (count == Hits.Length) return false;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].distance >= nearest || !BuildSurface.Is(Hits[i].collider)) continue;
                ground = Hits[i];
                nearest = Hits[i].distance;
            }
            return nearest < float.PositiveInfinity;
        }

        // 통나무 묶음 윗면을 찾을 때 자리에서 위아래로 보는 거리(m). 위층 바닥을 잡지 않게 짧게 본다.
        private const float DeckLook = .3f;

        /// <summary>자리 바로 아래의 평평한 통나무 묶음 윗면(바닥, 벽 윗변). 문과 경사는 아니다.</summary>
        internal static bool TryDeck(Vector3 at, out Vector3 top, out PlacedBoard board)
        {
            top = at;
            board = null;
            int count = Physics.RaycastNonAlloc(new Ray(at + Vector3.up * DeckLook, Vector3.down), Hits, DeckLook * 2f, Mask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].normal.y < .94f || board != null && Hits[i].point.y <= top.y) continue;
                var found = Hits[i].collider.GetComponentInParent<PlacedBoard>();
                if (found == null || found.IsDoor) continue;
                top = Hits[i].point;
                board = found;
            }
            return board != null;
        }

        /// <summary>목책을 통나무 묶음 위(deck은 TryDeck이 찾은 윗면)에 세울 수 있는지. 벽 윗변이면 벽 가운데 선에 맞춘다.</summary>
        internal static bool CanPlaceOnDeck(ConstructionBlueprint blueprint, ref Vector3 deck, PlacedBoard board, Quaternion rotation, out string reason)
        {
            if (board.Upright)
            {
                var across = board.transform.up;
                across.y = 0f;
                across.Normalize();
                deck -= across * Vector3.Dot(deck - board.transform.position, across);
            }
            // 기둥 굵기의 절반까지는 바닥 끝에 걸쳐도 된다.
            Vector2 half = blueprint.Footprint * .25f;
            for (int i = 0; i < 4; i++)
            {
                var sample = deck + rotation * new Vector3((i < 2 ? -1 : 1) * half.x, 0f, (i % 2 == 0 ? -1 : 1) * half.y);
                if (TryDeck(sample, out var top, out _) && Mathf.Abs(top.y - deck.y) < .05f) continue;
                reason = "바닥 끝에서 조금 안쪽에 세워 주세요";
                return false;
            }
            return CanPlace(blueprint, deck, rotation, out reason, false);
        }

        public static bool CanPlace(ConstructionBlueprint blueprint, Vector3 position, Quaternion rotation, out string reason,
            bool groundRequired = true, float skirt = 0f)
        {
            reason = "설치할 수 있어요";
            Vector2 half = blueprint.Footprint * .5f;
            for (int i = 0; groundRequired && i < 5; i++)
            {
                Vector3 offset = i == 0 ? Vector3.zero : new Vector3((i <= 2 ? -1 : 1) * half.x, 0, (i % 2 == 0 ? -1 : 1) * half.y);
                Vector3 sample = position + rotation * offset;
                if (!TryGround(new Ray(sample + Vector3.up * 5f, Vector3.down), 10f, out var ground))
                {
                    reason = "구조물 전체가 땅 위에 있어야 해요";
                    return false;
                }
                if (blueprint.Piece == ConstructionPiece.Legacy && ground.point.y < .2f)
                {
                    reason = "물가에서는 건설할 수 없어요";
                    return false;
                }
                if (blueprint.Piece == ConstructionPiece.Legacy && (ground.normal.y < .94f || Mathf.Abs(ground.point.y - position.y) > .26f))
                {
                    reason = "더 평평한 곳을 선택하세요";
                    return false;
                }
            }
            Vector3 center = position + Vector3.up * ((blueprint.Height - skirt) * .5f + (blueprint.Piece == ConstructionPiece.Legacy ? .08f : 0f));
            Vector3 extents = new Vector3(Mathf.Max(.02f, half.x - .02f), (blueprint.Height + skirt) * .5f - .02f, Mathf.Max(.02f, half.y - .02f));
            Quaternion collisionRotation = rotation;
            if (blueprint.Piece == ConstructionPiece.Roof &&
                blueprint.CompletedPrefab.GetComponentInChildren<BoxCollider>() is BoxCollider roofPanel)
            {
                // 지붕 아래 빈 공간을 배치 검사에서 제외하고 실제 경사판만 검사합니다.
                Transform root = blueprint.CompletedPrefab.transform;
                center = position + rotation * root.InverseTransformPoint(roofPanel.transform.TransformPoint(roofPanel.center));
                collisionRotation *= Quaternion.Inverse(root.rotation) * roofPanel.transform.rotation;
                Vector3 size = Vector3.Scale(roofPanel.size, roofPanel.transform.lossyScale);
                extents = size * .5f - Vector3.one * .02f;
            }
            int count = Physics.OverlapBoxNonAlloc(center, extents, Overlaps, collisionRotation, Mask, QueryTriggerInteraction.Collide);
            if (count == Overlaps.Length)
            {
                reason = "주변 공간이 부족합니다";
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                var collider = Overlaps[i];
                var site = collider.GetComponentInParent<ConstructionSite>();
                if (collider.isTrigger && (site == null || !site.IsReservation(collider))) continue;
                if (site != null)
                {
                    var other = site.Blueprint;
                    if (blueprint.Piece == ConstructionPiece.Floor && ConstructionSnap.IsWall(other.Piece) &&
                        ConstructionSnap.IsFlushFloorJoint(position, blueprint.Height, site.transform.position, site.transform.rotation, other.Height))
                        continue;
                    if (ConstructionSnap.IsWall(blueprint.Piece) && other.Piece == ConstructionPiece.Floor &&
                        ConstructionSnap.IsFlushFloorJoint(site.transform.position, other.Height, position, rotation, blueprint.Height))
                        continue;
                }
                if (blueprint.Piece == ConstructionPiece.Floor && site != null &&
                    site.IsComplete && site.Blueprint.Piece == ConstructionPiece.Stairs)
                {
                    // 계단 경사로 끝과 층 바닥이 만나는 작은 접촉은 허용합니다.
                    if ((position - ConstructionSnap.LandingPosition(site, blueprint.Height)).sqrMagnitude < .0004f) continue;
                    Vector3 local = Quaternion.Inverse(rotation) * (site.transform.position - position);
                    if (Mathf.Abs(local.x) < half.x && Mathf.Abs(local.z) < half.y)
                    {
                        reason = "계단 위는 비워 두고 위쪽 끝에 조준해 2층 바닥을 연결하세요";
                        return false;
                    }
                }
                if (ConstructionSnap.IsWall(blueprint.Piece) && ConstructionSnap.IsWallCorner(position, rotation, site)) continue;
                if (BuildSurface.Is(collider))
                {
                    if (blueprint.Piece == ConstructionPiece.Legacy || blueprint.Piece == ConstructionPiece.Foundation) continue;
                    reason = "지형과 겹칩니다";
                    return false;
                }
                reason = "다른 물체나 캐릭터와 겹칩니다";
                return false;
            }
            return true;
        }
    }
}
