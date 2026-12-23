using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 집 설계도(12-10). 평평한 땅에 놓고 망치질하면 6m×6m 통나무 집이 통나무 묶음·문 부품(PlacedBoard)으로 한 번에 선다.
    /// - 바닥: 눕힌 1m 묶음 36개(6×6). 벽: 세운 1m 묶음 세 단(70개, 문 위 한 개 포함) + 문 1개, 높이 3m. 지붕: 눕힌 묶음 36개(벽 위).
    /// - 부품이라 하나씩 회수·여닫기·받침(떨어지기)·로컬 멀티 동기화가 낱개로 놓은 것과 똑같다.
    /// - 가운데는 1m 격자 교점에 맞추고, 방향은 90° 단위. 문은 나를 보는 쪽 벽 가운데쯤에 달린다(R로 돌리면 다른 벽으로).
    /// - 땅 7×7 군데를 재서 가장 높은 곳에 바닥을 깐다. 높낮이 차가 크면 못 놓는다(삽으로 고르게).
    /// ConstructionController가 등록한다.
    /// </summary>
    internal sealed class HouseBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilityPose, IFacilityReach
    {
        // 집 한 변(m)과 칸 수(1m 묶음 기준).
        private const float Side = 6f;
        private const int Cells = 6;
        // 벽은 1m 묶음 세 단. 문은 아래 두 단 자리.
        private const int Levels = 3;
        private const float WallHeight = Levels * PlacedBoard.Length;
        private const float HalfSide = Side * .5f;
        // 벽은 바닥 바로 바깥 통나무 칸 줄에 선다. 모서리 칸은 BoardJoints가 기둥으로 채운다.
        private const float WallLine = HalfSide + PlacedBoard.Thickness * .5f;
        // 받치는 땅 높낮이 차 허용(m). 6m 칸이라 묶음 하나보다 넉넉하게.
        private const float FlatTolerance = .5f;
        private const float MinBottom = .15f;
        private const float L = PlacedBoard.Length;
        private const float T = PlacedBoard.Thickness;

        private struct Piece
        {
            public Vector3 Position; // 집 가운데·바닥 높이 기준, 집 방향(회전 없음) 기준
            public Quaternion Rotation;
            public bool Door;
        }

        private static List<Piece> _pieces;
        private readonly Material _valid, _invalid;

        public HouseBuilder(Material valid, Material invalid)
        {
            _valid = valid;
            _invalid = invalid;
        }

        public string Name => "통나무 집";

        public float BuildSeconds => 20f;

        // 가운데가 3m 안쪽이라 가장자리에 손이 닿게 넉넉히.
        public float Reach => 9f;

        public string ToggleHint => null;

        public void Toggle() { }

        // 집 방향 기준 부품 배치. 앞(문 쪽)은 +z.
        private static List<Piece> Pieces()
        {
            if (_pieces != null) return _pieces;
            _pieces = new List<Piece>();
            // 12-18: 묶음이 1m×1m라 바닥·지붕은 6×6칸, 벽은 1m 묶음을 세 단 쌓는다(문 칸은 2m 문 위에 한 단).
            var flat = BoardBuilder.FlatRotation(true);
            for (int row = 0; row < Cells; row++)
                for (int col = 0; col < Cells; col++)
                {
                    float x = -HalfSide + .5f + col, z = -HalfSide + .5f + row;
                    _pieces.Add(new Piece { Position = new Vector3(x, T * .5f, z), Rotation = flat });
                    _pieces.Add(new Piece { Position = new Vector3(x, T + WallHeight + T * .5f, z), Rotation = flat });
                }
            for (int i = 0; i < Cells; i++)
            {
                float along = -HalfSide + .5f + i;
                // 앞 벽(+z)의 가운데 왼쪽 칸이 문.
                if (i == 2) _pieces.Add(new Piece { Position = new Vector3(along, T + PlacedBoard.DoorLength * .5f, WallLine), Rotation = BoardBuilder.UprightRotation(true), Door = true });
                for (int level = 0; level < Levels; level++)
                {
                    float y = T + L * (level + .5f);
                    if (i != 2 || y > T + PlacedBoard.DoorLength) _pieces.Add(new Piece { Position = new Vector3(along, y, WallLine), Rotation = BoardBuilder.UprightRotation(true) });
                    _pieces.Add(new Piece { Position = new Vector3(along, y, -WallLine), Rotation = BoardBuilder.UprightRotation(true) });
                    _pieces.Add(new Piece { Position = new Vector3(WallLine, y, along), Rotation = BoardBuilder.UprightRotation(false) });
                    _pieces.Add(new Piece { Position = new Vector3(-WallLine, y, along), Rotation = BoardBuilder.UprightRotation(false) });
                }
            }
            return _pieces;
        }

        public GameObject BuildGhost()
        {
            // 뿌리는 바닥 가운데.
            var ghost = new GameObject("HousePreview") { layer = 2 }; // Ignore Raycast
            var look = _valid != null ? _valid : PlacedBoard.WoodMaterial();
            foreach (var piece in Pieces())
            {
                var shape = piece.Door ? PlacedBoard.DoorShape(look, look, false, out _) : PlacedBoard.Shape(look, look, false);
                shape.transform.SetParent(ghost.transform, false);
                shape.transform.localPosition = piece.Position;
                shape.transform.localRotation = piece.Rotation;
                foreach (var child in shape.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 2;
            }
            return ghost;
        }

        public void SetGhostColor(GameObject ghost, Color color)
        {
            var material = color.g > color.r ? _valid : _invalid;
            if (material == null) return;
            foreach (var renderer in ghost.GetComponentsInChildren<Renderer>(true))
                if (renderer.sharedMaterial != material && !OutlineMarker.IsPart(renderer)) WorldPropModels.SetPreviewMaterial(renderer, material);
        }

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason)
        {
            floor = at;
            return Validate(at, rotation, out reason);
        }

        public void Build(Vector3 position, Quaternion rotation)
        {
            foreach (var piece in Pieces())
                PlacedBoard.Build(position + rotation * piece.Position, rotation * piece.Rotation, piece.Door);
        }

        public bool CheckPose(RaycastHit hit, Quaternion rotation, Transform person, out Pose pose, out string reason)
        {
            var p = hit.point;
            // 놓기 화면의 기본 방향은 앞(+z)이 나를 본다 → 문이 내 쪽. 90° 단위로 맞춘다.
            var yaw = Quaternion.Euler(0f, Mathf.Round(rotation.eulerAngles.y / 90f) * 90f, 0f);
            var center = new Vector3(Mathf.Round(p.x), p.y, Mathf.Round(p.z));
            pose = new Pose(center, yaw);
            reason = null;
            if (!(hit.collider is TerrainCollider) && !BuildSurface.Is(hit.collider))
            {
                reason = "평평한 땅을 가리켜 주세요";
                return false;
            }
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            float edge = HalfSide - .1f;
            for (int j = 0; j <= 6; j++)
                for (int i = 0; i <= 6; i++)
                {
                    float x = Mathf.Clamp(i - 3f, -edge, edge), z = Mathf.Clamp(j - 3f, -edge, edge);
                    var from = new Vector3(center.x + x, p.y + 4f, center.z + z);
                    if (!ConstructionPlacement.TryGround(new Ray(from, Vector3.down), 10f, out var ground))
                    {
                        reason = "집 전체를 받치는 땅이 필요해요";
                        return false;
                    }
                    low = Mathf.Min(low, ground.point.y);
                    high = Mathf.Max(high, ground.point.y);
                }
            pose = new Pose(new Vector3(center.x, high, center.z), yaw);
            if (high - low > FlatTolerance)
            {
                reason = "더 평평한 땅이 필요해요 (삽으로 파서 고르게)";
                return false;
            }
            return Validate(pose.position, yaw, out reason);
        }

        private static bool Validate(Vector3 position, Quaternion rotation, out string reason)
        {
            reason = null;
            if (position.y < MinBottom)
            {
                reason = "물가에서는 지을 수 없어요";
                return false;
            }
            foreach (var piece in Pieces())
            {
                var at = position + rotation * piece.Position;
                var half = BoardBuilder.HalfSize(rotation * piece.Rotation, piece.Door);
                foreach (var other in PlacedBoard.All)
                {
                    if (other == null) continue;
                    var t = other.transform;
                    if (!BoardBuilder.Overlap(at, half, t.position, BoardBuilder.HalfSize(t.rotation, other.IsDoor))) continue;
                    reason = "이미 통나무 묶음이 있어요";
                    return false;
                }
            }
            // 집 전체 부피(바닥 아래 조금은 빼고)에 바위·나무·건물·사람이 있으면 안 된다.
            float height = T + WallHeight + T;
            var center = position + Vector3.up * (height * .5f + .05f);
            reason = BoardBuilder.BlockedBy(center, new Vector3(HalfSide + T, height * .5f - .05f, HalfSide + T), rotation);
            return reason == null;
        }
    }
}
