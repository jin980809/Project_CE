using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 통나무 묶음 놓기(12-10). 묶음은 1m × 1m(12-18, PlacedBoard), 문만 폭 1m·높이 3m. 놓기 화면(FacilityPlacement)이 커서가 가리킨 곳을 주면
    /// 1/3m 격자(12-18, 전에는 1m)와 다른 묶음에 맞춘 자리를 돌려준다. 모든 묶음은 x·z 축에 나란해서(90° 단위) 겹침을 상자로 셀 수 있다.
    /// - 눕히기(기본): 땅을 가리키면 커서 자리 1m×1m를 덮는다. 자리는 통나무 한 개 굵기(1/3m) 격자로 옮겨진다(12-18). 통나무 방향은 R로 90° 돌린다.
    ///   받치는 땅이 평평해야 한다(높낮이 차 <see cref="FlatTolerance"/>m 안, 삽으로 고르면 됨).
    ///   눕힌 묶음의 옆면을 가리키면 그쪽에 맞붙여 같은 높이, 윗면이면 그 위에 한 겹 더, 세운 묶음을 가리키면 그 위 양쪽 중 커서가 있는 쪽에 얹는다(12-18).
    /// - 세우기(T): 통나무가 세로로 선 폭 1m·높이 1m 벽(문은 3m). 땅을 가리키면 가까운 칸 경계선 위에 선다(방향은 나를 가로막는 쪽, R로 90°).
    ///   눕힌 묶음을 가리키면 그 칸 가장자리 위에, 세운 묶음 옆면을 가리키면 커서 쪽 옆에 이어 세우고, 윗면이면 그 위에 쌓는다.
    /// 묶음끼리는 맞닿거나 모서리에서 엇갈려도 되고, 같은 자리를 차지하면 안 된다. 사람·동물·건물·바위와 겹치면 안 된다.
    /// 문(12-10)도 이 클래스로 놓는다(door: true): 세우기 규칙 그대로, T 전환 없음.
    /// ConstructionController가 등록한다(미리보기 재질이 거기 있음).
    /// </summary>
    internal sealed class BoardBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilityPose
    {
        // 받치는 땅의 높낮이 차 허용(m).
        private const float FlatTolerance = .3f;
        // 내 발보다 이만큼(m) 넘게 높은 곳에는 손이 닿지 않는다(3m 벽 위에 덮개를 얹을 수 있게).
        private const float MaxRise = 3.5f;
        // 아랫면이 이보다 낮으면 물가.
        private const float MinBottom = .15f;
        // 묶음끼리 겹침을 볼 때 상자를 이만큼(m) 줄인다. 두께(.33)의 반보다 커서, 맞닿거나 모서리에서 엇갈리는 건 겹침이 아니다.
        private const float Shrink = .18f;
        // 1m 쪽(폭·길이)은 조금만 줄인다. 1/3m 격자라 1/3·2/3m 어긋나게 겹친 것도 잡아야 한다(12-18, 전엔 1m 쪽도 Shrink만큼 줄여 2/3m 겹침을 놓침).
        private const float EdgeShrink = .05f;
        private const float L = PlacedBoard.Length;
        // 이 놓기의 길이(문 3m, 묶음 1m).
        private float Span => PlacedBoard.LengthOf(_door);
        private const float W = PlacedBoard.Width;
        private const float T = PlacedBoard.Thickness;
        private static readonly Collider[] Overlaps = new Collider[32];
        private readonly Material _valid, _invalid;
        // 문(12-10): 늘 세운 모양으로만 놓고(T 전환 없음), 다 지으면 문짝이 달린 묶음이 된다.
        private readonly bool _door;
        private bool _upright;

        public BoardBuilder(Material valid, Material invalid, bool door = false)
        {
            _valid = valid;
            _invalid = invalid;
            _door = door;
            _upright = door;
        }

        public string Name => _door ? "문" : "통나무 묶음";

        public float BuildSeconds => _door ? 3f : 2f;

        public string ToggleHint => _door ? null : _upright ? "[T] 눕히기" : "[T] 세우기";

        public void Toggle()
        {
            if (!_door) _upright = !_upright;
        }

        public GameObject BuildGhost()
        {
            // 놓기 화면이 뿌리의 자리와 방향을 정하므로, 묶음 모양은 자식으로 둔다.
            var ghost = new GameObject("BoardPreview") { layer = 2 }; // Ignore Raycast: 미리보기가 커서 레이캐스트를 막지 않게
            var look = _valid != null ? _valid : PlacedBoard.WoodMaterial();
            var shape = _door ? PlacedBoard.DoorShape(look, look, false, out _) : PlacedBoard.Shape(look, look, false);
            shape.layer = 2;
            foreach (var child in shape.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 2;
            shape.transform.SetParent(ghost.transform, false);
            return ghost;
        }

        public void SetGhostColor(GameObject ghost, Color color)
        {
            var material = color.g > color.r ? _valid : _invalid;
            if (material == null) return;
            foreach (var renderer in ghost.GetComponentsInChildren<Renderer>(true))
                if (renderer.sharedMaterial != material && !OutlineMarker.IsPart(renderer)) WorldPropModels.SetPreviewMaterial(renderer, material);
        }

        // 다 지을 때 다시 보기: 이미 격자에 맞춘 자리 그대로 검사한다.
        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            return Validate(at, rotation, person, _door, out reason);
        }

        public void Build(Vector3 position, Quaternion rotation) => PlacedBoard.Build(position, rotation, _door);

        public bool CheckPose(RaycastHit hit, Quaternion rotation, Transform person, out Pose pose, out string reason)
        {
            // 놓기 화면의 기본 방향은 앞이 나를 본다. 세운 벽은 그 앞을 가로막고, 눕힌 묶음은 나에게서 멀어지는 쪽으로 길다.
            // R로 돌리면 둘 다 90° 돈다.
            float yaw = rotation.eulerAngles.y;
            bool alongX = Mathf.Abs(Mathf.DeltaAngle(yaw, 0f)) < 45f || Mathf.Abs(Mathf.DeltaAngle(yaw, 180f)) < 45f;
            // 못 놓는 곳에서도 미리보기가 지금 모양(눕힘·세움)으로 보이게.
            pose = new Pose(hit.point, _upright ? UprightRotation(alongX) : FlatRotation(!alongX));
            reason = null;
            var board = hit.collider != null ? hit.collider.GetComponentInParent<PlacedBoard>() : null;
            if (board != null) SnapToBoard(board, hit, person, !alongX, out pose);
            else if (!SnapToGround(hit, alongX, out pose, out reason)) return false;
            if (_door) pose.rotation = HingeTowardWall(pose.position, pose.rotation);
            return Validate(pose.position, pose.rotation, person, _door, out reason);
        }

        // ---- 회전·자리

        // 눕힌 묶음: 길이(로컬 z)가 x를 보거나(lengthAlongX) z를 본다.
        internal static Quaternion FlatRotation(bool lengthAlongX) => lengthAlongX ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;

        // 세운 묶음: x축으로 -90° 세워 길이가 위를 보게 한 뒤, 폭(로컬 x)이 x를 보거나(wallAlongX) z를 보게 돈다. 두께는 그와 직각인 수평.
        internal static Quaternion UprightRotation(bool wallAlongX) => wallAlongX ? Quaternion.Euler(-90f, 0f, 0f) : Quaternion.Euler(-90f, 90f, 0f);

        private static Pose Flat(float x, float z, float floor, bool lengthAlongX) =>
            new Pose(new Vector3(x, floor + T * .5f, z), FlatRotation(lengthAlongX));

        private Pose Standing(float x, float z, float floor, bool wallAlongX) =>
            new Pose(new Vector3(x, floor + Span * .5f, z), UprightRotation(wallAlongX));

        // 눕힌 묶음의 반 크기(x, z).
        private static Vector2 FlatHalf(bool lengthAlongX) => lengthAlongX ? new Vector2(L * .5f, W * .5f) : new Vector2(W * .5f, L * .5f);

        // 놓는 격자(12-18 사용자): 통나무 한 개 굵기(1/3m) 단위로 옮긴다. 1m 칸 가운데·경계도 이 격자 위에 있어 예전 자리와 맞물린다.
        private const float Step = 1f / 3f;
        // 윗면에 얹을 때 커서가 이만큼(m) 벗어날 때마다 1/3m씩 더 어긋난다(묶음 반 폭 .5 안에서 0·1/3·2/3).
        private const float TopZone = .25f;

        // 묶음 가운데 자리: 1m 칸 가운데(정수 + 0.5)에서 1/3m씩.
        private static float CellCenter(float v) => Mathf.Round((v - .5f) / Step) * Step + .5f;

        // 세운 벽이 서는 선: 1m 칸 경계(정수)에서 1/3m씩.
        private static float GridLine(float v) => Mathf.Round(v / Step) * Step;

        private bool SnapToGround(RaycastHit hit, bool alongX, out Pose pose, out string reason)
        {
            var p = hit.point;
            pose = new Pose(p, _upright ? UprightRotation(alongX) : FlatRotation(!alongX));
            reason = null;
            if (!(hit.collider is TerrainCollider) && !BuildSurface.Is(hit.collider))
            {
                reason = "평평한 땅이나 통나무 묶음을 가리켜 주세요";
                return false;
            }
            Vector3 center;
            Vector3[] samples;
            if (!_upright)
            {
                // 커서 칸 하나.
                bool lengthAlongX = !alongX;
                center = new Vector3(CellCenter(p.x), 0f, CellCenter(p.z));
                var half = FlatHalf(lengthAlongX) - new Vector2(.1f, .1f);
                samples = new Vector3[9];
                for (int j = 0, n = 0; j < 3; j++)
                    for (int i = 0; i < 3; i++)
                        samples[n++] = center + new Vector3((i - 1) * half.x, 0f, (j - 1) * half.y);
            }
            else
            {
                // 격자선 위, 폭 1m.
                var along = alongX ? Vector3.right : Vector3.forward;
                center = alongX ? new Vector3(CellCenter(p.x), 0f, GridLine(p.z)) : new Vector3(GridLine(p.x), 0f, CellCenter(p.z));
                samples = new[] { center, center + along * .4f, center - along * .4f };
            }
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (var sample in samples)
            {
                var from = new Vector3(sample.x, p.y + 3f, sample.z);
                if (!ConstructionPlacement.TryGround(new Ray(from, Vector3.down), 7f, out var ground))
                {
                    reason = "묶음 전체를 받치는 땅이 필요해요";
                    return false;
                }
                low = Mathf.Min(low, ground.point.y);
                high = Mathf.Max(high, ground.point.y);
            }
            pose = _upright ? Standing(center.x, center.z, high, alongX) : Flat(center.x, center.z, high, !alongX);
            if (high - low > FlatTolerance)
            {
                reason = "더 평평한 땅이 필요해요 (삽으로 파서 고르게)";
                return false;
            }
            return true;
        }

        private void SnapToBoard(PlacedBoard board, RaycastHit hit, Transform person, bool lengthAlongX, out Pose pose)
        {
            var bp = board.transform.position;
            if (!board.Upright)
            {
                bool topFace = hit.normal.y > .7f;
                var boardHalf = FlatHalf(Mathf.Abs(board.transform.forward.x) > .5f);
                if (!_upright)
                {
                    if (topFace)
                    {
                        // 윗면: 그 위에 한 겹 더(지금 방향으로). 12-18 사용자: 아래 묶음에서 1/3m 단위로 2/3m까지 어긋나게 얹을 수 있다.
                        // 2/3m 어긋난 자리는 아래 묶음 밖이라 커서로 가리킬 수 없으니, 윗면을 4등분해 가운데 0 · 안쪽 1/3 · 가장자리 2/3으로 고른다.
                        float ox = Mathf.Clamp(Mathf.Round((hit.point.x - bp.x) / TopZone), -2f, 2f) * Step;
                        float oz = Mathf.Clamp(Mathf.Round((hit.point.z - bp.z) / TopZone), -2f, 2f) * Step;
                        pose = Flat(bp.x + ox, bp.z + oz, board.Top, lengthAlongX);
                        return;
                    }
                    // 옆면: 그쪽에 맞붙인다. 맞붙는 축은 두 묶음 반 크기의 합만큼 떨어지고, 다른 축은 커서 칸.
                    var side = FlatAxis(hit.normal);
                    var half = FlatHalf(lengthAlongX);
                    float x = side.x != 0f ? bp.x + side.x * (boardHalf.x + half.x) : CellCenter(hit.point.x);
                    float z = side.z != 0f ? bp.z + side.z * (boardHalf.y + half.y) : CellCenter(hit.point.z);
                    pose = Flat(x, z, board.Bottom, lengthAlongX);
                    return;
                }
                // 세우기: 묶음(1m×1m)의 가장자리(윗면이면 커서에 가까운 변, 옆면이면 그 변) 위에 선다.
                var cell = new Vector3(bp.x, 0f, bp.z);
                var edge = topFace ? NearestEdge(hit.point - cell) : FlatAxis(hit.normal);
                bool wallAlongX = Mathf.Abs(edge.z) > .5f;
                pose = Standing(cell.x + edge.x * .5f, cell.z + edge.z * .5f, board.Top, wallAlongX);
                return;
            }

            // 세운 묶음: 폭 방향(벽이 이어지는 쪽)과 두께 방향(앞뒤).
            var line = FlatAxis(board.transform.right);
            var normal = FlatAxis(board.transform.up);
            if (_upright)
            {
                if (hit.normal.y > .7f)
                {
                    // 윗면: 그 위에 한 개 더(같은 선, 같은 방향).
                    pose = new Pose(new Vector3(bp.x, board.Top + Span * .5f, bp.z), board.transform.rotation);
                    return;
                }
                // 옆면: 커서가 있는 쪽 옆에 이어 세운다(끝면을 가리키면 그쪽).
                float dir = Mathf.Abs(Vector3.Dot(hit.normal, line)) > .7f
                    ? Mathf.Sign(Vector3.Dot(hit.normal, line))
                    : Mathf.Sign(Vector3.Dot(hit.point - bp, line));
                if (dir == 0f) dir = 1f;
                // 아랫변을 옆 것과 맞춘다(문 3m 옆에 1m 묶음을 세워도 땅에 닿게).
                var next = bp + line * dir * W;
                next.y = board.Bottom + Span * .5f;
                pose = new Pose(next, board.transform.rotation);
                return;
            }
            // 눕히기: 벽 위에 얹는다. 묶음 가장자리가 벽 선에 오게, 벽 양쪽 중 커서가 있는 쪽으로(12-18 사용자).
            // 옆면을 가리키면 그 면 쪽, 윗면을 가리키면 윗면의 어느 반쪽인지로 정한다.
            float away = Mathf.Abs(Vector3.Dot(hit.normal, normal)) > .7f
                ? Mathf.Sign(Vector3.Dot(hit.normal, normal))
                : Mathf.Sign(Vector3.Dot(hit.point - bp, normal));
            if (away == 0f) away = person != null ? Mathf.Sign(Vector3.Dot(bp - person.position, normal)) : 1f;
            if (away == 0f) away = 1f;
            var flatHalf = FlatHalf(lengthAlongX);
            float reach = Mathf.Abs(normal.x) > .5f ? flatHalf.x : flatHalf.y;
            var at = bp + normal * away * reach;
            pose = Flat(at.x, at.z, board.Top, lengthAlongX);
        }

        // 문(12-18 사용자): 한쪽 옆에만 벽(묶음)이 붙어 있으면 경첩(로컬 -x 변)이 그 벽 쪽에 오게 y축으로 180° 돌린다.
        // 양쪽 다 있거나 다 없으면 그대로.
        private static Quaternion HingeTowardWall(Vector3 center, Quaternion rotation)
        {
            var right = rotation * Vector3.right;
            right.y = 0f;
            right.Normalize();
            // 문 아래쪽 1m 높이에서, 옆 칸 안쪽을 본다.
            float y = center.y - PlacedBoard.DoorLength * .5f + .5f;
            bool wallRight = WallAt(new Vector3(center.x, y, center.z) + right * (W * .75f));
            bool wallLeft = WallAt(new Vector3(center.x, y, center.z) - right * (W * .75f));
            return wallRight && !wallLeft ? Quaternion.Euler(0f, 180f, 0f) * rotation : rotation;
        }

        private static bool WallAt(Vector3 point)
        {
            foreach (var board in PlacedBoard.All)
            {
                if (board == null || !board.Upright) continue;
                var t = board.transform;
                var half = HalfSize(t.rotation, board.IsDoor) + Vector3.one * .05f;
                var d = point - t.position;
                if (Mathf.Abs(d.x) <= half.x && Mathf.Abs(d.y) <= half.y && Mathf.Abs(d.z) <= half.z) return true;
            }
            return false;
        }

        // 수평 방향을 가장 가까운 x·z 축 단위 벡터로.
        private static Vector3 FlatAxis(Vector3 v) =>
            Mathf.Abs(v.x) >= Mathf.Abs(v.z) ? new Vector3(Mathf.Sign(v.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(v.z));

        private static Vector3 NearestEdge(Vector3 local)
        {
            local.y = 0f;
            return FlatAxis(local.sqrMagnitude > 1e-6f ? local : Vector3.forward);
        }

        // ---- 검사

        // 묶음이 차지하는 월드 상자의 반 크기(축에 나란한 회전만 쓰므로 회전한 크기의 절댓값).
        internal static Vector3 HalfSize(Quaternion rotation, bool door = false)
        {
            var size = rotation * new Vector3(W, T, PlacedBoard.LengthOf(door));
            return new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)) * .5f;
        }

        // 두 묶음이 같은 자리를 차지하는지: 두께 축은 Shrink, 1m 이상인 축은 EdgeShrink만큼 줄인 상자끼리 겹치는지.
        internal static bool Overlap(Vector3 a, Vector3 aHalf, Vector3 b, Vector3 bHalf)
        {
            for (int i = 0; i < 3; i++)
            {
                float ra = Mathf.Max(0f, aHalf[i] - ShrinkOf(aHalf[i])), rb = Mathf.Max(0f, bHalf[i] - ShrinkOf(bHalf[i]));
                if (Mathf.Abs(a[i] - b[i]) > ra + rb + 1e-3f) return false;
            }
            return true;
        }

        // 두께 축(반 크기가 두께의 반 .165)만 크게 줄여, 맞닿거나 모서리에서 엇갈리는 건 겹침이 아니게.
        private static float ShrinkOf(float half) => half < T ? Shrink : EdgeShrink;

        private static bool Validate(Vector3 center, Quaternion rotation, Transform person, bool door, out string reason)
        {
            reason = null;
            var half = HalfSize(rotation, door);
            float bottom = center.y - half.y;
            if (bottom < MinBottom)
            {
                reason = "물가에서는 놓을 수 없어요";
                return false;
            }
            if (person != null && bottom > person.position.y + MaxRise)
            {
                reason = "너무 높아요";
                return false;
            }
            foreach (var other in PlacedBoard.All)
            {
                if (other == null) continue;
                var t = other.transform;
                if (Overlap(center, half, t.position, HalfSize(t.rotation, other.IsDoor)))
                {
                    reason = "이미 통나무 묶음이 있어요";
                    return false;
                }
            }
            // 묶음보다 조금 작은 상자로 다른 물체와의 겹침을 본다.
            reason = BlockedBy(center, new Vector3(W * .5f - .06f, T * .5f - .01f, PlacedBoard.LengthOf(door) * .5f - .06f), rotation);
            return reason == null;
        }

        /// <summary>상자 안에 묶음·땅·물건(Rigidbody)·허리 끈이 아닌 것이 있으면 그 까닭, 없으면 null(집 설계도도 쓴다).</summary>
        internal static string BlockedBy(Vector3 center, Vector3 extents, Quaternion rotation)
        {
            int count = Physics.OverlapBoxNonAlloc(center, extents, Overlaps, rotation, ~(1 << 2), QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = Overlaps[i];
                if (hit == null || hit is TerrainCollider || hit.attachedRigidbody != null) continue;
                if (hit.GetComponentInParent<PlacedBoard>() != null) continue;
                if (hit.gameObject.layer == WorldLayers.Carried) continue;
                if (hit is CharacterController || hit.GetComponentInParent<CharacterController>() != null || hit.GetComponentInParent<Animator>() != null)
                    return "사람·동물과 겹쳐요";
                return "다른 물체와 겹쳐요";
            }
            return null;
        }
    }
}
