using System;
using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>통나무 묶음·문이 붙을 자리 고르기(12-23). 자리 계산은 BoardSlots, 겹침·막힘 검사는 BoardBuilder.Validate.</summary>
    internal sealed partial class BoardBuilder
    {
        private const string FarReason = "너무 멀어요 (조금 더 다가가기)";

        // 세울 때 한 번에 쌓는 단 수(3 또는 1).
        private int _courses = 3;
        // 미리보기에 그릴 단 수.
        private int _ghostCount = 1;

        // 땅에 처음 놓을 때의 벽 방향. R을 누르기 전에는 나를 가로막는 쪽을 따라간다.
        private bool _alongX, _alongSet, _alongFixed;
        // 눕힌 묶음의 통나무 방향을 R로 정했으면 그 값(없으면 옆 묶음을 따라감).
        private bool? _flatAlongX;
        // 벽을 이어 놓을 때 R로 고른 방향과 그때 자리. 다른 곳을 보면 풀린다.
        private bool? _turnAlongX;
        private Vector3 _turnAt;

        // 경사가 오르는 쪽. R을 누르기 전에는 내가 보는 쪽으로 오른다.
        private Vector3 _run = Vector3.forward;
        private bool _runSet, _runFixed;

        private BoardSlots.Slot _current;
        private bool _hasCurrent, _currentSnapped;
        private Transform _person;
        private readonly List<BoardSlots.Piece> _pieces = new List<BoardSlots.Piece>();
        private readonly List<BoardSlope.Piece> _slopes = new List<BoardSlope.Piece>();
        private readonly List<BoardSlope.Tip> _tips = new List<BoardSlope.Tip>();
        private readonly List<Vector3> _ends = new List<Vector3>();
        private readonly List<BoardSlots.Slot> _slots = new List<BoardSlots.Slot>();
        private static readonly Comparison<BoardSlots.Slot> ByScore = (a, b) => a.Score.CompareTo(b.Score);

        public string ShapeName => _door ? "문" : _slope ? _fit > 0f ? "통나무 맞춤 판" : "통나무 경사" : !_upright ? "통나무 바닥" : _courses > 1 ? "통나무 벽 3단" : "통나무 벽 1단";

        public string ToggleHint => _door ? null : _slope ? "[T] 눕히기" : !_upright ? "[T] 벽 3단" : _courses > 1 ? "[T] 벽 1단" : "[T] 경사";

        public void Toggle()
        {
            if (_door) return;
            if (_slope) _slope = false;
            else if (!_upright)
            {
                _upright = true;
                _courses = 3;
            }
            else if (_courses > 1) _courses = 1;
            else
            {
                _upright = false;
                _slope = true;
                _runSet = _runFixed = false;
            }
            _turnAlongX = null;
            _hasCurrent = false;
        }

        public void Begin()
        {
            _alongSet = _alongFixed = false;
            _runSet = _runFixed = false;
            _flatAlongX = null;
            _turnAlongX = null;
            _hasCurrent = false;
        }

        public void Turn()
        {
            if (_slope)
            {
                TurnSlope();
                return;
            }
            if (!_upright)
            {
                _flatAlongX = !(_hasCurrent ? _current.AlongX : _flatAlongX ?? !_alongX);
                return;
            }
            bool next = !(_hasCurrent ? _current.AlongX : _alongX);
            _alongX = next;
            _alongSet = _alongFixed = true;
            _turnAlongX = _hasCurrent ? next : (bool?)null;
            _turnAt = _current.Base;
        }

        public void BuildSlot(Pose pose, int count)
        {
            if (!_upright && !_slope && _person != null && UnderFeet(pose.position, _person)) LiftPerson(_person, pose.position.y + T * .5f + .02f);
            for (int i = 0; i < count; i++) PlacedBoard.Build(pose.position + Vector3.up * (i * L), pose.rotation, _door, _fit);
        }

        public bool FindSlot(in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            _person = aim.Person;
            UpdateAlong(aim);
            CollectPieces(aim);
            // 경사는 붙을 자리가 정해져 있어 세밀하게 놓기가 없다.
            bool found = _slope ? FindSlope(aim, out pose, out count, out reason)
                : aim.Fine ? FindFine(aim, out pose, out count, out reason) : FindSnapped(aim, out pose, out count, out reason);
            _ghostCount = Mathf.Max(1, count);
            _fit = _slope && _hasCurrent ? _current.Length : 0f;
            SizeGhost();
            return found;
        }

        private bool FindSnapped(in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            var look = AimOf(aim);
            if (_upright) BoardSlots.CollectUpright(_pieces, look, _door ? 1 : _courses, _door, _slots);
            else
            {
                BoardSlots.CollectFlat(_pieces, look, _slots);
                BoardSlots.AddFlatOnSlopes(_slopes, look, _slots);
            }
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var slot = _slots[i];
                if (!_upright && _flatAlongX.HasValue) slot.AlongX = _flatAlongX.Value;
                slot.Score = BoardSlots.Score(slot, look);
                // 비슷한 두 자리 사이에서 깜빡이지 않게 지금 자리를 조금 봐준다.
                if (_hasCurrent && _currentSnapped && SameSpot(slot, _current)) slot.Score -= .03f;
                if (slot.Score > BoardSlots.Limit || TooFar(slot, aim)) _slots.RemoveAt(i);
                else _slots[i] = slot;
            }
            _slots.Sort(ByScore);
            if (_turnAlongX.HasValue && _slots.Count > 0 && Planar(_slots[0].Base - _turnAt) > 1.5f) _turnAlongX = null;
            if (_turnAlongX.HasValue && Pick(aim, _turnAlongX, out pose, out count, out reason)) return true;
            if (Pick(aim, null, out pose, out count, out reason)) return true;
            // 막힌 자리(사람·바위와 겹침 등)를 가리킨 것이면 그 자리와 까닭을 보여 준다.
            if (count > 0) return false;
            return FindGround(aim, out pose, out count, out reason);
        }

        // 가까운 순서로 놓을 수 있는 첫 자리. 이미 찬 자리는 조용히 건너뛰고, 다른 까닭으로 막혔으면 비슷하게 가까운 자리로만 넘어간다.
        private bool Pick(in FacilityAim aim, bool? alongX, out Pose pose, out int count, out string reason, Vector3? run = null)
        {
            pose = default;
            count = 0;
            reason = null;
            bool blocked = false;
            BoardSlots.Slot blockedSlot = default;
            string blockedReason = null;
            foreach (var slot in _slots)
            {
                if (alongX.HasValue && slot.AlongX != alongX.Value) continue;
                if (run.HasValue && slot.Length <= 0f && Vector3.Dot(slot.Run, run.Value) < .5f) continue;
                if (blocked && slot.Score > blockedSlot.Score + .3f) break;
                if (Check(slot, aim, out count, out bool taken, out reason))
                {
                    pose = PoseOf(slot);
                    SetCurrent(slot, true);
                    return true;
                }
                if (taken || blocked) continue;
                blocked = true;
                blockedSlot = slot;
                blockedReason = reason;
            }
            count = blocked ? 1 : 0;
            reason = blockedReason;
            if (!blocked) return false;
            pose = PoseOf(blockedSlot);
            SetCurrent(blockedSlot, true);
            return false;
        }

        private bool FindGround(in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            pose = default;
            count = 0;
            _hasCurrent = false;
            if (!aim.HasHit)
            {
                reason = "땅이나 통나무 묶음 근처를 가리켜 주세요";
                return false;
            }
            bool alongX = _upright ? _alongX : _flatAlongX ?? !_alongX;
            // SnapToGround는 벽 방향을 받는다(눕힌 묶음의 통나무는 그와 직각).
            if (!SnapToGround(aim.Hit, _upright ? alongX : !alongX, out var at, out reason))
            {
                bool far = Planar(at.position - aim.Person.position) > aim.Reach;
                if (far) reason = FarReason;
                pose = at;
                count = far ? 0 : 1;
                return false;
            }
            return Finish(at, alongX, aim, out pose, out count, out reason);
        }

        // 세밀하게 놓기: 가리킨 표면에 맞춘다.
        private bool FindFine(in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            var board = aim.HasHit && aim.Hit.collider != null ? aim.Hit.collider.GetComponentInParent<PlacedBoard>() : null;
            if (board == null) return FindGround(aim, out pose, out count, out reason);
            if (board.Sloped) return FindSnapped(aim, out pose, out count, out reason);
            SnapToBoard(board, aim.Hit, aim.Person, _flatAlongX ?? !_alongX, out var at);
            var axis = at.rotation * (_upright ? Vector3.right : Vector3.forward);
            return Finish(at, Mathf.Abs(axis.x) > .5f, aim, out pose, out count, out reason);
        }

        private bool Finish(Pose at, bool alongX, in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            float height = _upright ? Span : T;
            var slot = new BoardSlots.Slot
            {
                Base = at.position - Vector3.up * (height * .5f),
                Upright = _upright,
                AlongX = alongX,
                Height = height,
                Courses = _upright && !_door ? _courses : 1,
            };
            pose = PoseOf(slot);
            count = 0;
            if (TooFar(slot, aim))
            {
                reason = FarReason;
                return false;
            }
            SetCurrent(slot, false);
            if (Check(slot, aim, out count, out _, out reason)) return true;
            count = 1;
            return false;
        }

        // 자리에 몇 단까지 놓을 수 있는지. 맨 아랫단이 안 되면 false(taken = 이미 다른 묶음이 있음).
        private bool Check(in BoardSlots.Slot slot, in FacilityAim aim, out int count, out bool taken, out string reason)
        {
            count = 0;
            taken = false;
            var pose = PoseOf(slot);
            int want = Mathf.Min(slot.Courses, Mathf.Max(1, aim.Have));
            for (; count < want; count++)
            {
                if (Validate(pose.position + Vector3.up * (count * L), pose.rotation, aim.Person, _door, out var why, out bool occupied, slot.Length)) continue;
                if (count > 0) break;
                reason = why;
                taken = occupied;
                return false;
            }
            if (Buried(slot))
            {
                count = 0;
                // 땅 위 바닥에서 내려가는 자리는 늘 묻힌다. 막힌 자리로 보여 주지 않고 다음 자리로 넘어간다.
                taken = slot.Sloped;
                reason = "땅에 묻혀요 (삽으로 파서 고르게)";
                return false;
            }
            reason = null;
            return true;
        }

        // 내가 선 자리에 바닥을 깔면 몸을 그 위로 올린다(그대로 두면 바닥에 끼인다).
        private static void LiftPerson(Transform person, float feet)
        {
            var body = person.GetComponent<CharacterController>();
            bool enabled = body != null && body.enabled;
            if (enabled) body.enabled = false;
            var at = person.position;
            person.position = new Vector3(at.x, Mathf.Max(at.y, feet), at.z);
            if (enabled) body.enabled = true;
            Physics.SyncTransforms();
        }

        // 옆 부품 높이에 맞추면 비탈에서 땅속에 들어갈 수 있다: 바닥은 윗면까지, 벽은 반 단까지만 묻혀도 된다.
        private static bool Buried(in BoardSlots.Slot slot)
        {
            if (slot.Sloped) return BuriedSlope(slot);
            float limit = slot.Upright ? .5f : T;
            return ConstructionPlacement.TryGround(new Ray(slot.Base + Vector3.up * 4f, Vector3.down), 4f - limit, out _);
        }

        private Pose PoseOf(in BoardSlots.Slot slot)
        {
            var rotation = slot.Length > 0f ? BoardSlope.Rotation(slot.Along, slot.Run) : slot.Sloped ? BoardSlope.Rotation(slot.Run) : slot.Upright ? UprightRotation(slot.AlongX) : FlatRotation(slot.AlongX);
            var center = slot.Base + Vector3.up * (slot.Height * .5f);
            return new Pose(center, _door ? HingeTowardWall(center, rotation) : rotation);
        }

        private void SetCurrent(in BoardSlots.Slot slot, bool snapped)
        {
            _current = slot;
            _hasCurrent = true;
            _currentSnapped = snapped;
        }

        private static bool SameSpot(in BoardSlots.Slot a, in BoardSlots.Slot b) =>
            a.Upright == b.Upright && a.AlongX == b.AlongX && a.Run == b.Run && Mathf.Abs(a.Length - b.Length) < .01f && (a.Base - b.Base).sqrMagnitude < 1e-3f;

        private static float Planar(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        private static bool TooFar(in BoardSlots.Slot slot, in FacilityAim aim) => Planar(slot.Base - aim.Person.position) > aim.Reach;

        private static BoardSlots.Aim AimOf(in FacilityAim aim) => new BoardSlots.Aim
        {
            Origin = aim.Ray.origin,
            Direction = aim.Ray.direction,
            HasHit = aim.HasHit,
            Hit = aim.Hit.point,
            Person = aim.Person.position,
            Centered = aim.Centered,
        };

        // 벽 방향은 나를 가로막는 쪽. 45° 근처에서 왔다 갔다 하지 않게 확실히 기울어야 바꾼다.
        private void UpdateAlong(in FacilityAim aim)
        {
            if (_alongFixed) return;
            var to = aim.HasHit ? aim.Hit.point - aim.Person.position : aim.Ray.direction;
            float x = Mathf.Abs(to.x), z = Mathf.Abs(to.z);
            if (!_alongSet) _alongX = z >= x;
            else if (_alongX ? x > z * 1.4f : z > x * 1.4f) _alongX = !_alongX;
            _alongSet = true;
        }

        private void CollectPieces(in FacilityAim aim)
        {
            _pieces.Clear();
            _slopes.Clear();
            _tips.Clear();
            _ends.Clear();
            foreach (var board in PlacedBoard.All)
            {
                if (board == null || Planar(board.transform.position - aim.Person.position) > aim.Reach + 2.5f) continue;
                if (!board.Sloped)
                {
                    _pieces.Add(board.Piece);
                    continue;
                }
                if (board.Fit <= 0f) _slopes.Add(board.Slope);
                if (Mathf.Abs(board.transform.forward.y - 1f / BoardSlope.Length) < .02f)
                    _tips.Add(new BoardSlope.Tip { Point = board.EndPoint(1f), Run = BoardSlope.RunOf(board.transform.rotation), Length = board.Span });
                _ends.Add(board.EndPoint(-1f));
                _ends.Add(board.EndPoint(1f));
            }
        }
    }
}
