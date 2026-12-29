using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>통나무 묶음을 비스듬히 놓기(12-29 사용자: T로 대각 설치). 자리 계산은 BoardSlope, 고르기와 검사는 바닥·벽과 같은 Pick·Check를 쓴다.</summary>
    internal sealed partial class BoardBuilder
    {
        // 땅에 처음 놓을 때 아래 끝에서 땅을 보는 자리(가운데에서 .4m 아래쪽, 받침 판정과 같은 곳).
        private const float FootReach = .4f;
        // 비탈이 판 가운데 면보다 이만큼(m) 넘게 올라오면 묻힌 것.
        private const float BuryLimit = .3f;

        private bool FindSlope(in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            UpdateRun(aim);
            var look = AimOf(aim);
            BoardSlope.Collect(_pieces, _slopes, _tips, _ends, look, _slots);
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var slot = _slots[i];
                slot.Score = BoardSlope.Score(slot, look, _run);
                if (_hasCurrent && _currentSnapped && SameSpot(slot, _current)) slot.Score -= .03f;
                if (slot.Score > BoardSlots.Limit || TooFar(slot, aim)) _slots.RemoveAt(i);
                else _slots[i] = slot;
            }
            _slots.Sort(ByScore);
            // R로 고른 방향이 이 근처에 없으면 아무 방향이나.
            if (_runFixed && Pick(aim, null, out pose, out count, out reason, _run)) return true;
            if (Pick(aim, null, out pose, out count, out reason)) return true;
            if (count > 0) return false;
            return FindSlopeGround(aim, out pose, out count, out reason);
        }

        // 근처에 부품이 없으면 땅에: 아래 끝을 땅에 대고 _run 쪽으로 오른다.
        private bool FindSlopeGround(in FacilityAim aim, out Pose pose, out int count, out string reason)
        {
            pose = default;
            count = 0;
            _hasCurrent = false;
            if (!aim.HasHit)
            {
                reason = "땅이나 통나무 묶음 근처를 가리켜 주세요";
                return false;
            }
            if (!(aim.Hit.collider is TerrainCollider) && !BuildSurface.Is(aim.Hit.collider))
            {
                reason = "평평한 땅이나 통나무 묶음을 가리켜 주세요";
                return false;
            }
            var p = aim.Hit.point;
            var center = new Vector3(CellCenter(p.x), p.y, CellCenter(p.z));
            var foot = center - _run * FootReach;
            var side = BoardSlope.Turned(_run) * FootReach;
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            for (int i = -1; i <= 1; i++)
            {
                if (!ConstructionPlacement.TryGround(new Ray(foot + side * i + Vector3.up * 3f, Vector3.down), 7f, out var ground))
                {
                    reason = "경사 아래 끝을 받치는 땅이 필요해요";
                    return false;
                }
                low = Mathf.Min(low, ground.point.y);
                high = Mathf.Max(high, ground.point.y);
            }
            center.y = high;
            var slot = new BoardSlots.Slot { Base = center, Sloped = true, Run = _run, AlongX = Mathf.Abs(_run.x) > .5f, Height = BoardSlope.Rise, Courses = 1 };
            pose = PoseOf(slot);
            if (TooFar(slot, aim))
            {
                reason = FarReason;
                return false;
            }
            SetCurrent(slot, false);
            if (high - low > FlatTolerance)
            {
                count = 1;
                reason = "더 평평한 땅이 필요해요 (삽으로 파서 고르게)";
                return false;
            }
            if (Check(slot, aim, out count, out _, out reason)) return true;
            count = 1;
            return false;
        }

        // R: 90°씩. 근처 자리에 없는 방향은 건너뛴다(벽 위에는 두 방향만 있음).
        private void TurnSlope()
        {
            var run = _runFixed || !_hasCurrent ? _run : _current.Run;
            for (int i = 0; i < 4; i++)
            {
                run = BoardSlope.Turned(run);
                if (!_hasCurrent || !_currentSnapped || HasRun(run)) break;
            }
            _run = run;
            _runSet = _runFixed = true;
        }

        private bool HasRun(Vector3 run)
        {
            foreach (var slot in _slots)
                if (Vector3.Dot(slot.Run, run) > .5f && Planar(slot.Base - _current.Base) <= 1.5f) return true;
            return false;
        }

        // 오르는 쪽은 내가 보는 쪽. 45° 근처에서 왔다 갔다 하지 않게 확실히 기울어야 바꾼다.
        private void UpdateRun(in FacilityAim aim)
        {
            if (_runFixed) return;
            var to = aim.HasHit ? aim.Hit.point - aim.Person.position : aim.Ray.direction;
            to.y = 0f;
            if (to.sqrMagnitude < 1e-4f) return;
            var next = BoardSlope.Axis(to);
            if (_runSet && next != _run && Vector3.Dot(to, next) < Mathf.Abs(Vector3.Dot(to, BoardSlope.Turned(next))) * 1.4f) return;
            _run = next;
            _runSet = true;
        }

        // 미리보기 길이를 지금 자리에 맞춘다. 개수가 그대로면 놓기 화면이 미리보기를 다시 만들지 않는다.
        private void SizeGhost()
        {
            if (_slopeShape != null) _slopeShape.localScale = new Vector3(1f, 1f, _fit > 0f ? _fit / BoardSlope.Length : 1f);
        }

        // 아래 끝은 땅에 닿아도 되고, 어디서든 비탈이 판 위로 올라오면 안 된다.
        private static bool BuriedSlope(in BoardSlots.Slot slot)
        {
            // 맞춘 판은 두 경사의 위 끝 사이라 땅과 만나지 않는다.
            if (slot.Length > 0f) return false;
            for (int i = -1; i <= 1; i++)
            {
                var from = slot.Base + slot.Run * (i * FootReach) + Vector3.up * (BoardSlope.Rise * .5f + i * FootReach + 4f);
                if (ConstructionPlacement.TryGround(new Ray(from, Vector3.down), 4f - BuryLimit, out _)) return true;
            }
            return false;
        }
    }
}