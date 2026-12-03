using UnityEngine;

namespace ProjectCE.Features.Construction
{
    public static class ConstructionSnap
    {
        public const float Tile = 3f;
        public const float WallHeight = 2.3f;
        public const float WallDepth = .2f;
        public static Vector3 LandingPosition(ConstructionSite stairs, float floorThickness) =>
            stairs.transform.TransformPoint(new Vector3(0f, stairs.Blueprint.Height - floorThickness, Tile));

        public static bool TryStairLanding(ConstructionSite site, Vector3 aim, float floorThickness, out Pose pose)
        {
            pose = default;
            if (site == null || !site.IsComplete || site.IsDemolishing || site.Blueprint.Piece != ConstructionPiece.Stairs)
                return false;
            Vector3 local = site.transform.InverseTransformPoint(aim);
            if (local.z < Tile * .2f) return false;
            pose = new Pose(LandingPosition(site, floorThickness), site.transform.rotation);
            return true;
        }
        public static bool IsWall(ConstructionPiece piece) =>
            piece == ConstructionPiece.Wall || piece == ConstructionPiece.Doorway || piece == ConstructionPiece.WindowWall;

        public static bool TryFind(ConstructionPiece piece, float pieceHeight, Vector3 aim, float yaw, out Pose pose, out ConstructionSite support)
        {
            Pose best = default;
            ConstructionSite anchor = null;
            float score = 1.4f * 1.4f;
            foreach (var site in ConstructionSite.All)
            {
                if (site == null || !site.IsComplete || site.IsDemolishing) continue;
                var kind = site.Blueprint.Piece;
                var t = site.transform;
                float top = site.Blueprint.Height;
                if (IsWall(piece) && IsWall(kind))
                    Consider(site, Vector3.up * top, Mathf.Repeat(yaw, 180f) < 90f ? 0f : 180f, Vector3.zero);
                if (kind == ConstructionPiece.Foundation || kind == ConstructionPiece.Floor)
                {
                    if (piece == ConstructionPiece.Stairs)
                        Consider(site, Vector3.up * top, yaw, Vector3.up * .6f);
                    for (int i = 0; i < 4; i++)
                    {
                        float side = 90f * i;
                        Vector3 direction = Quaternion.Euler(0, side, 0) * Vector3.forward;
                        if (IsWall(piece))
                        {
                            // 커서에 가장 가까운 변을 기준으로, R은 다른 변을 선택합니다.
                            Vector3 rotated = Quaternion.Euler(0, yaw, 0) * direction;
                            Consider(site, rotated * (Tile / 2f) + Vector3.up * top, side + yaw,
                                (direction - rotated) * (Tile / 2f));
                        }
                        if (piece == ConstructionPiece.Foundation && kind == ConstructionPiece.Foundation ||
                            piece == ConstructionPiece.Floor && kind == ConstructionPiece.Floor)
                            Consider(site, direction * Tile, yaw,
                                piece == ConstructionPiece.Floor ? -direction * (Tile / 2f + .15f) : Vector3.zero);
                    }
                }
                if ((piece == ConstructionPiece.Floor || piece == ConstructionPiece.Roof) && IsWall(kind))
                {
                    for (int side = -1; side <= 1; side += 2)
                    {
                        float height = piece == ConstructionPiece.Floor ? top - pieceHeight : top;
                        Consider(site, Vector3.forward * (side * Tile / 2f) + Vector3.up * height, yaw,
                            Vector3.forward * (-side * (Tile / 2f - .2f)) + Vector3.up * (top - height));
                    }
                }
            }
            pose = best;
            support = anchor;
            return anchor != null;

            void Consider(ConstructionSite site, Vector3 offset, float rotation, Vector3 aimOffset)
            {
                var t = site.transform;
                float distance = (aim - t.TransformPoint(offset + aimOffset)).sqrMagnitude;
                if (distance >= score) return;
                score = distance;
                anchor = site;
                best = new Pose(t.TransformPoint(offset), t.rotation * Quaternion.Euler(0, rotation, 0));
            }
        }

        public static bool IsWallCorner(Vector3 position, Quaternion rotation, ConstructionSite other)
        {
            if (other == null || !IsWall(other.Blueprint.Piece)) return false;
            var local = Quaternion.Inverse(rotation) * (other.transform.position - position);
            return Mathf.Abs(local.y) < .02f &&
                Mathf.Abs(Vector3.Dot(rotation * Vector3.forward, other.transform.forward)) < .01f &&
                Mathf.Abs(Mathf.Abs(local.x) - Tile / 2f) < .02f &&
                Mathf.Abs(Mathf.Abs(local.z) - Tile / 2f) < .02f;
        }

        public static bool IsFlushFloorJoint(Vector3 floor, float floorHeight, Vector3 wall, Quaternion wallRotation, float wallHeight)
        {
            Vector3 offset = Quaternion.Inverse(wallRotation) * (floor - wall);
            return Mathf.Abs(floor.y + floorHeight - wall.y - wallHeight) < .02f &&
                Mathf.Abs(offset.x) < .02f && Mathf.Abs(Mathf.Abs(offset.z) - Tile / 2f) < .02f;
        }
    }
}
