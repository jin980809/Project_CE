using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 비스듬히 놓는 통나무 묶음(12-29 사용자: T로 대각 설치). 비탈 지붕과 오르막에 쓴다.
    /// 한 칸(1m × 1m) 안에서 1m를 45°로 오르고, 칸의 모서리에서 모서리까지 닿게 길이만 √2m로 늘린다(드는 묶음은 그대로 1개).
    /// 판의 가운데 면이 아래 끝(Base 높이)에서 위 끝(Base + 1m)까지 지나가므로 바닥·벽 모서리·다른 경사와 끝이 맞는다.
    /// 회전만 보면 경사인지 알 수 있어 저장·멀티에 따로 담지 않는다. 다른 부품과 달리 축에 나란하지 않아 겹침을 기울어진 상자로 센다.
    /// 마주 보는 두 경사가 한 칸으로 떨어지지 않으면 사이에 맞춘 판(길이가 자유, 12-29 사용자)을 놓는다. 이것만 길이를 따로 담는다.
    /// Rotation 말고는 물리·엔진 호출이 없는 계산만 둔다.
    /// </summary>
    internal static class BoardSlope
    {
        public const float Length = 1.41421356f;
        public const float Rise = 1f;
        private const float T = PlacedBoard.Thickness;
        private const float Unit = 1f / 3f;
        // 끝이 칸 모서리에 걸쳐 옆 부품 속으로 조금(.12m) 들어가는 것은 겹침으로 치지 않는다.
        private const float ShrinkThick = .12f, ShrinkEdge = .05f, ShrinkOther = .02f, ShrinkFit = .15f;
        // 허공을 지나는 조준선으로 고를 때, 내가 보는 쪽으로 오르지 않을 때 더하는 값.
        private const float RayBias = .25f, TurnedBias = .3f;
        // 맞춘 판: 이 틈은 다른 자리로 메울 수 없는 일이 많아 먼저 고른다. 끝끼리 만난 것으로 보는 거리, 놓을 수 있는 가장 좁은 틈·먼 틈·높이 차·짧은 길이.
        private const float FitBias = -.15f, Same = .06f, FitGap = .25f, FitReach = 1.9f, FitRise = 1.05f, FitShort = .3f;
        // 두 끝 높이가 이만큼 안이면 평평하게 잇는다. 끝을 잘라도 판이 이만큼은 남아야 한다.
        private const float FitLevel = .2f, TrimLeft = .35f;
        // 모서리에서 만나는 두 끝의 어긋남(높은 쪽에 조금 못 미치게 곧게 이은 판까지).
        private const float JointNear = .19f;
        // 두 판이 이보다 크게 꺾이는 꼭대기만(약 35°) 통나무로 채운다. 판이 곧게 이어지는 곳에는 넣지 않는다(12-29 사용자).
        private const float StraightCos = .82f;
        private const float SlideWeight = .5f, ShiftBias = SlideWeight * Unit * .5f;

        /// <summary>이미 놓인 경사. Base는 칸 가운데의 아래 끝 높이, Run은 오르는 쪽(수평 축).</summary>
        public struct Piece
        {
            public Vector3 Base, Run;
        }

        /// <summary>45°로 오르는 판의 위 끝(가운데 점)과 길이. 맞춘 판도 곧게 이은 것이면 여기에 든다.</summary>
        public struct Tip
        {
            public Vector3 Point, Run;
            public float Length;
        }

        /// <summary>기울어진 상자(가운데, 세 축, 반 크기).</summary>
        public struct Box
        {
            public Vector3 Center, X, Y, Z, Half;
            // 맞춘 판인지. 다른 판 끝과 좁은 각으로 만나므로 끝을 더 봐준다.
            public bool Fit;
        }

        // ---- 모양

        /// <summary>run(수평 축)쪽으로 오르는 회전. 로컬 z(통나무)가 오르막을 따라간다.</summary>
        public static Quaternion Rotation(Vector3 run) => Quaternion.LookRotation(run + Vector3.up, Vector3.up - run);

        /// <summary>along(오르는 쪽 단위 벡터)을 따라 눕는 회전. run은 그 수평 축.</summary>
        public static Quaternion Rotation(Vector3 along, Vector3 run) => Quaternion.LookRotation(along, Normal(along, run));

        private static Vector3 Normal(Vector3 along, Vector3 run) => Vector3.up * Vector3.Dot(along, run) - run * along.y;

        public static bool Is(Quaternion rotation)
        {
            float up = Mathf.Abs((rotation * Vector3.up).y);
            return up > .5f && up < .9f;
        }

        public static Vector3 RunOf(Quaternion rotation)
        {
            var along = rotation * Vector3.forward;
            if (along.y < 0f) along = -along;
            return Axis(along);
        }

        /// <summary>수평 방향을 가장 가까운 x·z 축으로.</summary>
        public static Vector3 Axis(Vector3 v) =>
            Mathf.Abs(v.x) >= Mathf.Abs(v.z) ? new Vector3(v.x < 0f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, v.z < 0f ? -1f : 1f);

        /// <summary>위에서 보아 시계 방향으로 90°.</summary>
        public static Vector3 Turned(Vector3 run) => new Vector3(run.z, 0f, -run.x);

        // ---- 겹침

        public static Box BoxOf(Vector3 center, Quaternion rotation, Vector3 half, bool fit = false) =>
            new Box { Fit = fit, Center = center, X = rotation * Vector3.right, Y = rotation * Vector3.up, Z = rotation * Vector3.forward, Half = half };

        /// <summary>둘 중 하나 이상이 경사일 때 같은 자리를 차지하는지.</summary>
        public static bool Overlap(Box a, bool aSloped, Box b, bool bSloped)
        {
            // 나란히 겹쳐 놓인 두 경사는 두께를 그대로 본다. 줄여서 보면 1칸 어긋난 경사가 겹친 채 놓인다.
            bool parallel = aSloped && bSloped && Mathf.Abs(Vector3.Dot(a.Z, b.Z)) > .9f;
            Shrink(ref a, aSloped, parallel);
            Shrink(ref b, bSloped, parallel);
            return Intersects(a, b);
        }

        private static void Shrink(ref Box box, bool sloped, bool parallel)
        {
            box.Half -= sloped ? new Vector3(ShrinkEdge, parallel ? ShrinkOther : ShrinkThick, box.Fit ? ShrinkFit : ShrinkEdge) : Vector3.one * ShrinkOther;
            box.Half.z = Mathf.Max(.01f, box.Half.z);
        }

        /// <summary>두 상자가 닿거나 겹치는지(분리축 검사).</summary>
        public static bool Intersects(in Box a, in Box b)
        {
            for (int i = 0; i < 3; i++)
            {
                if (Separated(a, b, AxisOf(a, i)) || Separated(a, b, AxisOf(b, i))) return false;
                for (int j = 0; j < 3; j++)
                {
                    var cross = Vector3.Cross(AxisOf(a, i), AxisOf(b, j));
                    if (cross.sqrMagnitude > 1e-4f && Separated(a, b, cross.normalized)) return false;
                }
            }
            return true;
        }

        private static Vector3 AxisOf(in Box box, int i) => i == 0 ? box.X : i == 1 ? box.Y : box.Z;

        private static bool Separated(in Box a, in Box b, Vector3 axis) =>
            Mathf.Abs(Vector3.Dot(b.Center - a.Center, axis)) > Radius(a, axis) + Radius(b, axis);

        private static float Radius(in Box box, Vector3 axis) =>
            box.Half.x * Mathf.Abs(Vector3.Dot(box.X, axis)) + box.Half.y * Mathf.Abs(Vector3.Dot(box.Y, axis)) + box.Half.z * Mathf.Abs(Vector3.Dot(box.Z, axis));

        // ---- 자리 뽑기

        /// <summary>
        /// 경사가 붙을 자리: 바닥 변에서 오르기·내리기, 가리킨 바닥 위, 맨 위 벽의 윗변에서 양쪽으로 오르기(지붕)·내려가기(처마),
        /// 놓인 경사에 이어 오르기·내리기·옆으로 넓히기·마주 보고 용마루 만들기.
        /// </summary>
        /// <param name="ends">놓인 모든 경사와 맞춘 판의 양 끝(가운데 점).</param>
        public static void Collect(List<BoardSlots.Piece> pieces, List<Piece> slopes, List<Tip> tips, List<Vector3> ends, in BoardSlots.Aim aim, List<BoardSlots.Slot> slots)
        {
            slots.Clear();
            for (int i = 0; i < tips.Count; i++)
                for (int j = i + 1; j < tips.Count; j++)
                {
                    if (tips[i].Point.y <= tips[j].Point.y) AddFit(tips[i], tips[j], ends, slots);
                    else AddFit(tips[j], tips[i], ends, slots);
                }
            foreach (var p in pieces)
            {
                if (!p.Upright)
                {
                    bool pointed = BoardSlots.PointsAtTop(p, aim);
                    var run = Vector3.right;
                    for (int i = 0; i < 4; i++, run = Turned(run))
                    {
                        if (pointed)
                        {
                            Add(slots, p.Center, p.Top, run, .1f, false, aim);
                            var slot = slots[slots.Count - 1];
                            slot.Layer = slot.HitOnly = true;
                            slots[slots.Count - 1] = slot;
                        }
                        Add(slots, p.Center + run, p.Top, run, 0f, !pointed, aim);
                        Add(slots, p.Center + run, p.Top - Rise, -run, .1f, !pointed, aim);
                    }
                    continue;
                }
                if (BoardSlots.HasWallAt(pieces, p, p.Top, true)) continue;
                var normal = BoardSlots.Normal(p.AlongX);
                bool tall = BoardSlots.HasWallAt(pieces, p, p.Bottom, false);
                bool front = FloorUnder(pieces, p, normal), back = FloorUnder(pieces, p, -normal);
                for (int s = 0; s < 2; s++)
                {
                    var away = s == 0 ? normal : -normal;
                    // 바닥이 깔린 쪽이 집 안이다. 지붕은 안쪽으로 오르고 처마는 바깥으로 내려간다.
                    bool inside = s == 0 ? front : back, otherInside = s == 0 ? back : front;
                    var at = p.Center + away * BoardSlots.Beside;
                    Add(slots, at, p.Top, away, inside ? -.1f : otherInside ? .45f : .1f, true, aim);
                    // 집 안에서 여러 단 벽의 위쪽을 가리키면 지붕을 얹으려는 것이다. 1단 벽이면 올라가는 오르막일 수 있다.
                    Add(slots, at, p.Top - Rise, -away, !inside ? .1f : tall ? .7f : .2f, true, aim);
                }
            }
            foreach (var q in slopes)
            {
                var side = Turned(q.Run);
                Add(slots, q.Base + q.Run, q.Base.y + Rise, q.Run, 0f, false, aim);
                Add(slots, q.Base - q.Run, q.Base.y - Rise, q.Run, 0f, false, aim);
                Add(slots, q.Base + side, q.Base.y, q.Run, 0f, false, aim);
                Add(slots, q.Base - side, q.Base.y, q.Run, 0f, false, aim);
                Add(slots, q.Base + q.Run, q.Base.y, -q.Run, .05f, false, aim);
                Add(slots, q.Base - q.Run, q.Base.y, -q.Run, .2f, false, aim);
            }
        }

        // 마주 보는 두 경사의 위 끝 사이. 낮은 쪽에서 45° 그대로 곧게 이어(12-29 사용자: 꺾이지 않게) 맞은편 판과 만나는 데까지 놓는다.
        // 맞은편이 그보다 길게 나와 있으면 남는 끝은 Trim이 자른다. 두 끝 높이가 거의 같으면 평평하게 잇는다.
        private static void AddFit(in Tip low, in Tip high, List<Vector3> ends, List<BoardSlots.Slot> slots)
        {
            if (Vector3.Dot(low.Run, high.Run) > -.5f) return;
            var way = high.Point - low.Point;
            float gap = Vector3.Dot(way, low.Run), rise = way.y;
            if (Mathf.Abs(Vector3.Dot(way, Turned(low.Run))) > Same || rise > FitRise || gap > FitReach) return;
            if (!Open(ends, low.Point) || !Open(ends, high.Point)) return;
            if (rise > FitLevel || gap < FitGap)
            {
                // 맞은편에 못 미치면 높은 쪽과 같은 높이까지만 곧게 올린다(남은 틈은 다시 평평하게 잇는다).
                bool meets = gap - rise < FitGap;
                float climb = meets ? (gap + rise) * .5f : rise, over = meets ? (rise - gap) * .5f : 0f;
                // 보통 경사가 그대로 들어가면 그 자리가 따로 있다.
                if (climb * Length < FitShort || Mathf.Abs(climb - Rise) < Same && over < Same) return;
                if (climb > FitRise || over * Length > high.Length - TrimLeft) return;
                way = (low.Run + Vector3.up) * climb;
            }
            slots.Add(new BoardSlots.Slot
            {
                Base = low.Point + low.Run * (Vector3.Dot(way, low.Run) * .5f), Sloped = true, Run = low.Run, AlongX = Mathf.Abs(low.Run.x) > .5f,
                Height = way.y, Courses = 1, Bias = FitBias, Length = way.magnitude, Along = way.normalized,
            });
        }

        /// <summary>
        /// 맞은편에서 온 판이 이 판의 가운데 면에서 끝나면, 그 너머로 튀어나온 위 끝의 길이(m). 없으면 0.
        /// 배치에서만 나오므로 모든 PC가 같은 결과를 내고 따로 보내지 않는다. ends는 판마다 두 점(아래, 위)씩.
        /// </summary>
        public static float Trim(List<Vector3> ends, List<Vector3> alongs, int board)
        {
            Vector3 tip = ends[board * 2 + 1], along = alongs[board];
            float most = (tip - ends[board * 2]).magnitude - TrimLeft, trim = 0f;
            if (along.y < .3f) return 0f;
            for (int i = 0; i < alongs.Count; i++)
            {
                // 위로 오르며 마주 오는 판만.
                if (i == board || alongs[i].y < .3f || alongs[i].x * along.x + alongs[i].z * along.z > -.1f) continue;
                var back = tip - ends[i * 2 + 1];
                float over = Vector3.Dot(back, along);
                if (over > .02f && over <= most && (back - along * over).sqrMagnitude < Same * Same) trim = Mathf.Max(trim, over);
            }
            return trim;
        }
        // 이 끝에 아직 다른 판이 이어지지 않았는지(자기 끝 하나만 있음).
        private static bool Open(List<Vector3> ends, Vector3 at)
        {
            int count = 0;
            foreach (var end in ends)
                if ((end - at).sqrMagnitude < Same * Same) count++;
            return count == 1;
        }

        /// <summary>
        /// 꼭대기처럼 크게 꺾이며 만나는 판 끝을 채울 가로 통나무(보이기만 함). ends는 판마다 두 점씩, alongs는 판마다 하나.
        /// 통나무 굵기가 판 두께와 같아 두 판의 겉면에 꼭 닿고 튀어나오지 않는다.
        /// </summary>
        public static void CollectJoints(List<Vector3> ends, List<Vector3> alongs, List<BoardJoints.Joint> joints)
        {
            joints.Clear();
            for (int i = 0; i < ends.Count; i++)
                for (int j = i + 1; j < ends.Count; j++)
                {
                    if (i / 2 == j / 2 || (ends[i] - ends[j]).sqrMagnitude > JointNear * JointNear) continue;
                    Vector3 a = alongs[i / 2], b = alongs[j / 2];
                    // 바깥으로 나가는 방향끼리 거의 정반대면 이어진 것.
                    float bend = Vector3.Dot((i & 1) == 0 ? -a : a, (j & 1) == 0 ? -b : b);
                    var side = Turned(Axis(new Vector3(a.x, 0f, a.z)));
                    if (bend < -StraightCos || Mathf.Abs(Vector3.Dot(side, b)) > .1f) continue;
                    joints.Add(new BoardJoints.Joint { Owner = i / 2, From = ends[i] - side * .5f, To = ends[i] + side * .5f });
                    break;
                }
        }

        // 딱 맞는 자리와, slide면 오르는 쪽의 옆으로 조준을 따라 1칸씩 민 자리.
        private static void Add(List<BoardSlots.Slot> slots, Vector3 at, float bottom, Vector3 run, float bias, bool slide, in BoardSlots.Aim aim)
        {
            at.y = bottom;
            var slot = new BoardSlots.Slot
            {
                Base = at, Sloped = true, Run = run, AlongX = Mathf.Abs(run.x) > .5f, Height = Rise, Courses = 1, Bias = bias,
                SlideX = slide && Mathf.Abs(run.z) > .5f, SlideZ = slide && Mathf.Abs(run.x) > .5f,
            };
            slots.Add(slot);
            if (!slide || !aim.HasHit) return;
            var side = Turned(run);
            int n = BoardSlots.Units(Vector3.Dot(aim.Hit - at, side));
            if (n == 0) return;
            slot.Base += side * (n * Unit);
            slot.Bias += ShiftBias;
            slot.HitOnly = true;
            slots.Add(slot);
        }

        private static bool FloorUnder(List<BoardSlots.Piece> pieces, in BoardSlots.Piece wall, Vector3 away)
        {
            var at = wall.Center + away * BoardSlots.Beside;
            foreach (var o in pieces)
                if (!o.Upright && o.Top < wall.Top - .1f && Mathf.Abs(o.Center.x - at.x) < .6f && Mathf.Abs(o.Center.z - at.z) < .6f) return true;
            return false;
        }

        // ---- 점수(작을수록 조준에 가까움, m)

        /// <summary>run은 지금 원하는 오르막 방향(내가 보는 쪽이거나 R로 고른 쪽).</summary>
        public static float Score(in BoardSlots.Slot slot, in BoardSlots.Aim aim, Vector3 run)
        {
            float best = float.PositiveInfinity;
            if (aim.HasHit) best = Distance(slot, aim.Hit) + OffCenter(slot, aim.Hit);
            if (!slot.HitOnly && Cross(slot, aim, out var at)) best = Mathf.Min(best, Distance(slot, at) + OffCenter(slot, at) + RayBias);
            var away = slot.Base - aim.Person;
            away.y = 0f;
            return best + slot.Bias + (slot.Length > 0f || Vector3.Dot(slot.Run, run) > .5f ? 0f : TurnedBias) + away.magnitude * .01f;
        }

        private static float OffCenter(in BoardSlots.Slot slot, Vector3 p) =>
            SlideWeight * ((slot.SlideX ? Mathf.Min(.5f, Mathf.Abs(p.x - slot.Base.x)) : 0f) + (slot.SlideZ ? Mathf.Min(.5f, Mathf.Abs(p.z - slot.Base.z)) : 0f));

        // 점에서 비스듬한 면까지 거리. 바닥 위 자리는 네 방향이 같은 칸이라 칸까지의 거리로 같게 친다.
        private static float Distance(in BoardSlots.Slot slot, Vector3 p)
        {
            var d = p - slot.Base;
            if (slot.Layer)
            {
                float x = Mathf.Max(0f, Mathf.Abs(d.x) - .5f), z = Mathf.Max(0f, Mathf.Abs(d.z) - .5f);
                return Mathf.Sqrt(x * x + z * z) + Mathf.Abs(d.y);
            }
            d.y -= slot.Height * .5f;
            float along = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, AlongOf(slot))) - (slot.Length > 0f ? slot.Length : Length) * .5f);
            float side = Mathf.Max(0f, Mathf.Abs(Vector3.Dot(d, Turned(slot.Run))) - .5f);
            float off = Vector3.Dot(d, Normal(AlongOf(slot), slot.Run));
            return Mathf.Sqrt(along * along + side * side + off * off);
        }

        private static Vector3 Along(Vector3 run) => (run + Vector3.up) / Length;

        private static Vector3 AlongOf(in BoardSlots.Slot slot) => slot.Length > 0f ? slot.Along : Along(slot.Run);

        // 조준선이 가리킨 표면에 닿기 전에 비스듬한 면을 지나는 점.
        private static bool Cross(in BoardSlots.Slot slot, in BoardSlots.Aim aim, out Vector3 at)
        {
            at = default;
            if (!BoardSlots.CrossPlane(aim, slot.Base + Vector3.up * (slot.Height * .5f), Normal(AlongOf(slot), slot.Run), out at, out float t)) return false;
            // 한참 아래를 가리키고 있으면 그 위를 지나는 조준선으로 지붕을 고르지 않는다(쿼터뷰). 틈은 그 너머가 가리켜지므로 틈 안을 지나면 고른다.
            if (aim.HasHit && aim.Hit.y < slot.Base.y - .6f && !(slot.Length > 0f && Distance(slot, at) < .35f)) return false;
            if (aim.HasHit && t > (aim.Hit - aim.Origin).magnitude + .05f) return false;
            if (!aim.Centered) return true;
            var forward = new Vector3(aim.Direction.x, 0f, aim.Direction.z);
            return Vector3.Dot(slot.Base - aim.Person, forward) > -.6f * forward.magnitude;
        }
    }
}
