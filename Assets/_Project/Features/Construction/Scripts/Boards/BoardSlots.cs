using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Construction
{
    /// <summary>
    /// 통나무 묶음·문이 붙을 수 있는 자리 계산(12-23, 러스트처럼). 이미 놓인 부품마다 정해진 자리를 모두 뽑고, 조준한 곳에서 얼마나 먼지 점수를 매긴다.
    /// 표면을 정확히 가리키지 않아도(빈 문틀, 지붕이 없는 허공) 가까운 자리가 잡히게 하려는 것.
    /// 격자(12-23 사용자, 마인크래프트처럼): 통나무 하나가 1칸을 온전히 차지한다. 벽은 바닥 바로 바깥 칸 줄에 서고, 꺾는 벽은 통나무 하나에 맞춰 면에 붙어서 어디서도 겹치지 않는다.
    /// 물리를 쓰지 않는 계산만 둔다. 겹침·막힘 검사는 BoardBuilder가 한다. 모든 부품은 x·z 축에 나란하다.
    /// </summary>
    internal static class BoardSlots
    {
        /// <summary>조준점에서 이만큼(m) 안의 자리에만 붙는다.</summary>
        public const float Limit = .9f;
        private const float T = PlacedBoard.Thickness;
        private const float Near = .06f;
        // 허공을 지나는 조준선으로 고를 때 더하는 값. 직접 가리킨 표면 근처 자리가 있으면 그쪽이 먼저다.
        private const float WallRayBias = .62f, FlatRayBias = .2f, RoofRayBias = .12f;
        // 이미 깐 바닥 위에 한 겹 더: 옆에 넓힐 자리가 가까우면(최대 .5m) 그쪽이 먼저가 되게.
        private const float LayerBias = .55f;
        // 바닥 위에 선 벽의 밑동을 가리키면 그 앞 바닥에 얹는다. 1단 벽이면 아래 절반이 바닥, 위 절반이 지붕이 되는 값.
        private const float FootBias = .13f;
        // 양옆이 막힌 틈은 조준선이 지나가기만 하면 무엇보다 먼저 고른다.
        private const float GapBias = -1f, GapReach = .35f;
        // 윗단 벽 옆의 빈칸(12-28 사용자: 창문을 비워 두고 그 위를 막기). 쌓기와 같은 값이라 두 칸의 경계에서 갈리고, 조준선이 칸을 지나면 지붕 위 벽보다 먼저다.
        private const float HangBias = .1f, HangRayBias = .2f;
        // 1칸 = 통나무 굵기 하나(묶음은 3 × 3 × 1칸). 자리는 1칸 단위로 밀 수 있다(12-23 사용자).
        private const float Unit = 1f / 3f;
        // 밀 수 있는 자리는 가운데가 조준에 가까운 쪽을 고르되, 딱 맞는 자리는 조준이 .25m 벗어날 때까지 지킨다(밀린 자리에 붙는 값).
        private const float SlideWeight = .5f, ShiftBias = SlideWeight * Unit * .5f;
        // 묶음 가운데에서, 옆면에 맞닿은 통나무 1칸의 가운데까지.
        public const float Beside = .5f + Unit * .5f;
        // 바닥 안쪽 칸막이: 바깥 가장자리에서 1/3m 넘게 안쪽을 가리켜야 나온다.
        private const float InnerBias = .37f;
        // 벽 끝을 돌아가는 모서리와, 통나무 하나에 맞춰 꺾기. 꺾기를 더 미뤄 벽 윗부분을 가리키면 쌓기가 먼저 잡히게 한다.
        private const float CornerBias = .15f, TurnBias = .4f;
        // 벽면에 넓은 면으로 나란히 덧대기(12-23 사용자). 벽면을 가리키면 꺾기보다 먼저 잡히고 R로 꺾기로 바꾼다. 맨 윗단의 위쪽 TopZone은 쌓기 자리로 남긴다.
        private const float AgainstBias = .05f, TopZone = .3f;
        // 벽 중간 높이에 붙는 바닥(선반·다락): 벽 꼭대기나 밑동을 가리킨 게 아닐 때만.
        private const float MidBias = .5f;

        /// <summary>이미 놓인 부품 하나.</summary>
        public struct Piece
        {
            public Vector3 Center;
            public bool Upright;
            // 세운 것은 벽이 이어지는 방향, 눕힌 것은 통나무 방향이 x인지.
            public bool AlongX;
            public float Height;
            public float Bottom => Center.y - Height * .5f;
            public float Top => Center.y + Height * .5f;
        }

        /// <summary>붙일 수 있는 자리 하나. Base는 아랫면 가운데.</summary>
        public struct Slot
        {
            public Vector3 Base;
            public bool Upright;
            public bool AlongX;
            public float Height;
            // 위로 쌓는 단 수(눕힌 것·문은 1).
            public int Courses;
            public float Bias;
            public bool Stack, Roof, Gap;
            // 밑이 빈 채 윗단 벽 옆에 붙는 자리.
            public bool Hang;
            // 조준을 따라 1칸씩 밀 수 있는 축.
            public bool SlideX, SlideZ;
            // 가리킨 표면으로만 고르는 자리(밀린 자리 등). 허공의 조준선으로는 딱 맞는 자리만 고른다.
            public bool HitOnly;
            // 비스듬한 자리(BoardSlope)와 오르는 쪽. Layer는 바닥 위에 바로 놓는 자리.
            public bool Sloped, Layer;
            public Vector3 Run;
            // 두 경사 사이에 맞춘 판(12-29)의 길이와 기울기. 0이면 정해진 크기.
            public float Length;
            public Vector3 Along;
            public float Score;
        }

        /// <summary>조준. Centered면 화면 가운데로 겨누는 3인칭이라 내 뒤쪽 자리는 조준선으로 고르지 않는다.</summary>
        public struct Aim
        {
            public Vector3 Origin, Direction, Hit, Person;
            public bool HasHit, Centered;
        }

        public static Vector3 Line(bool alongX) => alongX ? Vector3.right : Vector3.forward;

        public static Vector3 Normal(bool alongX) => alongX ? Vector3.forward : Vector3.right;

        // ---- 자리 뽑기

        /// <summary>눕히기: 바닥 옆 네 칸, 둘레가 다 찬 바닥의 위 한 겹, 벽의 밑 양쪽, 맨 위 벽의 윗변 양쪽(지붕), 가리킨 벽의 중간 높이. 변을 따라 1칸씩 밀린 자리도 넣는다.</summary>
        public static void CollectFlat(List<Piece> pieces, in Aim aim, List<Slot> slots)
        {
            slots.Clear();
            foreach (var p in pieces)
            {
                if (!p.Upright)
                {
                    bool pointed = PointsAtTop(p, aim);
                    // 이 바닥 위를 가리킨 채로는 옆에 딱 맞게만 잇는다. 바깥을 가리키면 변을 따라 민다.
                    for (int i = 0; i < 4; i++) AddFlatSlide(slots, p.Center + Side(i), p.Bottom, p.AlongX, false, 0f, i >= 2, i < 2, !pointed, aim);
                    AddLayer(slots, p, pointed);
                    continue;
                }
                var normal = Normal(p.AlongX);
                bool top = !HasWallAt(pieces, p, p.Top, true), ground = !HasWallAt(pieces, p, p.Bottom, false);
                bool facing = PointsAtFace(p, aim, out float face);
                float foot = !ground || !OnFloor(pieces, p) ? 0f : facing ? FootBias : LayerBias;
                for (int s = -1; s <= 1; s += 2)
                {
                    var at = p.Center + normal * (s * Beside);
                    if (top) AddFlatSlide(slots, at, p.Top, !p.AlongX, true, 0f, p.AlongX, !p.AlongX, false, aim);
                    if (ground) AddFlatSlide(slots, at, p.Bottom, !p.AlongX, false, foot, p.AlongX, !p.AlongX, foot > 0f, aim);
                }
                if (facing)
                {
                    float up = Mathf.Round((aim.Hit.y - p.Bottom - T * .5f) / Unit) * Unit;
                    // 맨 아랫단의 밑동은 땅 자리가 따로 있다. 윗단의 밑동(단 사이)은 여기서 잡는다.
                    if ((up > Near || HasWallAt(pieces, p, p.Bottom, false)) && up < p.Height - Near)
                        slots.Add(new Slot { Base = new Vector3(p.Center.x, p.Bottom + up, p.Center.z) + normal * (face * Beside), AlongX = !p.AlongX, Height = T, Courses = 1, Bias = MidBias, SlideX = p.AlongX, SlideZ = !p.AlongX, HitOnly = true });
                }
            }
        }

        /// <summary>경사의 위 끝에 이어지는 바닥. 윗면이 경사 끝 높이와 같다. CollectFlat 뒤에 부른다.</summary>
        public static void AddFlatOnSlopes(List<BoardSlope.Piece> slopes, in Aim aim, List<Slot> slots)
        {
            foreach (var q in slopes)
            {
                bool alongX = Mathf.Abs(q.Run.x) > .5f;
                AddFlatSlide(slots, q.Base + q.Run, q.Base.y + BoardSlope.Rise - T, alongX, true, .05f, !alongX, alongX, true, aim);
            }
        }

        /// <summary>
        /// 세우기(문 포함): 바닥 네 변의 바로 바깥 칸 줄, 벽 양옆으로 잇기(1단이면 밑이 빈 윗단 옆에도), 벽면에 나란히 덧대기, 벽 끝을 돌아가는 모서리(빈 모서리 칸은 BoardJoints가 기둥으로 채움), 통나무마다 직각으로 꺾기, 벽 위로 쌓기(문은 쌓지 않음).
        /// courses가 3이면 이미 있는 단을 세어 3단을 채울 만큼만 쌓는다.
        /// </summary>
        public static void CollectUpright(List<Piece> pieces, in Aim aim, int courses, bool door, List<Slot> slots)
        {
            slots.Clear();
            float height = door ? PlacedBoard.DoorLength : PlacedBoard.Length;
            foreach (var p in pieces)
            {
                if (!p.Upright)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        var side = Side(i);
                        // 옆에 바닥이 이어져 있으면 그 바닥의 안쪽 줄이라 칸막이로 고른다.
                        if (!HasFloor(pieces, p.Center + side, p.Bottom)) AddWallSlide(pieces, slots, p.Center + side * Beside, p.Top, i >= 2, height, courses, 0f, false, -side * Unit, aim);
                    }
                    if (PointsAtTop(p, aim)) AddInner(pieces, slots, p, height, courses, aim);
                    continue;
                }
                if (!HasWallAt(pieces, p, p.Bottom, false))
                {
                    var line = Line(p.AlongX);
                    var normal = Normal(p.AlongX);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        AddWall(pieces, slots, p.Center + line * s, p.Bottom, p.AlongX, height, courses, 0f, false);
                        bool goesOn = WallCovers(pieces, p.Center + line * s);
                        for (int n = -1; n <= 1 && !goesOn; n += 2)
                            AddWall(pieces, slots, p.Center + line * (s * Beside) + normal * (n * Beside), p.Bottom, !p.AlongX, height, courses, CornerBias, false);
                        for (int k = -1; k <= 1; k++)
                            AddWall(pieces, slots, p.Center + line * (k * Unit) + normal * (s * Beside), p.Bottom, !p.AlongX, height, courses, TurnBias, false);
                    }
                }
                if (door) continue;
                if (courses == 1 && HasWallAt(pieces, p, p.Bottom, false)) AddHanging(pieces, slots, p, height);
                bool capped = HasWallAt(pieces, p, p.Top, true);
                int below = CoursesUpTo(pieces, p), full = below % 3;
                if (PointsAtFace(p, aim, out float face) && (capped || aim.Hit.y < p.Top - TopZone))
                {
                    // 여러 단이면 벽 밑동부터, 1단이면 가리킨 단 높이에. 밀 때 받침은 뒤에 있는 벽으로 본다.
                    var out1 = Normal(p.AlongX) * (face * Unit);
                    int first = slots.Count;
                    AddWallSlide(pieces, slots, p.Center + out1, courses > 1 ? p.Top - below : p.Bottom, p.AlongX, height, courses, AgainstBias, false, Vector3.up * .2f - out1, aim);
                    for (int k = first; k < slots.Count; k++)
                    {
                        var slot = slots[k];
                        slot.HitOnly = true;
                        slot.Gap = false;
                        slots[k] = slot;
                    }
                }
                if (capped) continue;
                int add = courses > 1 ? 3 - full : 1;
                AddWallSlide(pieces, slots, p.Center, p.Top, p.AlongX, height, add, courses > 1 && full == 0 ? .4f : .1f, true, Vector3.zero, aim);
            }
        }

        // 윗단 벽의 양옆 칸. 바로 밑에 벽이 있으면 쌓기 자리가 이미 있으므로 밑이 빈 칸만 넣는다.
        private static void AddHanging(List<Piece> pieces, List<Slot> slots, in Piece p, float height)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                var next = p;
                next.Center += Line(p.AlongX) * s;
                if (HasWallAt(pieces, next, p.Bottom, false)) continue;
                AddWall(pieces, slots, next.Center, p.Bottom, p.AlongX, height, 1, HangBias, false);
                var slot = slots[slots.Count - 1];
                slot.Hang = true;
                slot.SlideX = p.AlongX;
                slot.SlideZ = !p.AlongX;
                slots[slots.Count - 1] = slot;
            }
        }

        // 바닥 위 한 겹. 가리킨 바닥이면 1칸씩 민 자리를 모두 넣어, 일부를 벽이 차지했어도 비켜서 놓을 수 있게 한다(가까운 자리가 먼저).
        private static void AddLayer(List<Slot> slots, in Piece p, bool pointed)
        {
            int reach = pointed ? 2 : 0;
            for (int x = -reach; x <= reach; x++)
                for (int z = -reach; z <= reach; z++)
                    slots.Add(new Slot
                    {
                        Base = new Vector3(p.Center.x + x * Unit, p.Top, p.Center.z + z * Unit), AlongX = p.AlongX, Height = T, Courses = 1,
                        Bias = LayerBias + (x != 0 ? ShiftBias : 0f) + (z != 0 ? ShiftBias : 0f), SlideX = true, SlideZ = true, HitOnly = x != 0 || z != 0,
                    });
        }

        // 딱 맞는 자리와, shift면 조준 쪽으로 1칸씩 민 자리(축마다 최대 2칸 = 1칸은 맞닿게).
        private static void AddFlatSlide(List<Slot> slots, Vector3 at, float bottom, bool alongX, bool roof, float bias, bool slideX, bool slideZ, bool shift, in Aim aim)
        {
            var slot = new Slot { Base = new Vector3(at.x, bottom, at.z), AlongX = alongX, Height = T, Courses = 1, Roof = roof, Bias = bias, SlideX = slideX, SlideZ = slideZ };
            slots.Add(slot);
            if (!shift || !aim.HasHit) return;
            int nx = slideX ? Units(aim.Hit.x - at.x) : 0, nz = slideZ ? Units(aim.Hit.z - at.z) : 0;
            slot.HitOnly = true;
            for (int k = 1; k <= 3; k++)
            {
                int x = (k & 1) != 0 ? nx : 0, z = (k & 2) != 0 ? nz : 0;
                if ((k & 1) != 0 && nx == 0 || (k & 2) != 0 && nz == 0) continue;
                slot.Base = new Vector3(at.x + x * Unit, bottom, at.z + z * Unit);
                slot.Bias = bias + (x != 0 ? ShiftBias : 0f) + (z != 0 ? ShiftBias : 0f);
                slots.Add(slot);
            }
        }

        public static int Units(float d) => Mathf.Clamp(Mathf.RoundToInt(d / Unit), -2, 2);

        // under: 벽 밑을 받치는 것이 벽 바로 아래가 아니라 옆(바닥)일 때 그쪽으로 옮겨 볼 거리.
        // 벽: 딱 맞는 자리와 선을 따라 1칸씩 민 자리. 밑이 비는 쪽으로는 그 끝을 넘어서 가리켜야 밀린다(모서리에서 저절로 튀어나오지 않게).
        private static void AddWallSlide(List<Piece> pieces, List<Slot> slots, Vector3 at, float bottom, bool alongX, float height, int courses, float bias, bool stack, Vector3 under, in Aim aim)
        {
            AddWall(pieces, slots, at, bottom, alongX, height, courses, bias, stack);
            var slot = slots[slots.Count - 1];
            slot.SlideX = alongX;
            slot.SlideZ = !alongX;
            slots[slots.Count - 1] = slot;
            if (!aim.HasHit) return;
            float d = alongX ? aim.Hit.x - at.x : aim.Hit.z - at.z;
            int n = Units(d);
            if (n == 0) return;
            slot.Base += Line(alongX) * (n * Unit);
            var end = slot.Base + Line(alongX) * (Mathf.Sign(n) * .45f) + Vector3.down * .1f + under;
            if (Mathf.Abs(d) <= .5f && !Holds(pieces, end)) return;
            slot.HitOnly = true;
            slot.Gap = false;
            slot.Bias += ShiftBias;
            slots.Add(slot);
        }

        // 가리킨 바닥 안쪽에 1칸 단위로 서는 칸막이. 같은 거리면 나를 가로막는 방향이 먼저.
        private static void AddInner(List<Piece> pieces, List<Slot> slots, Piece p, float height, int courses, in Aim aim)
        {
            bool facing = Mathf.Abs(aim.Direction.z) >= Mathf.Abs(aim.Direction.x);
            int first = slots.Count;
            for (int i = 0; i < 6; i++)
            {
                bool alongX = i >= 3;
                AddWallSlide(pieces, slots, p.Center + Normal(alongX) * ((i % 3 - 1) * Unit), p.Top, alongX, height, courses, InnerBias + (alongX == facing ? 0f : .04f), false, Vector3.zero, aim);
            }
            for (int k = first; k < slots.Count; k++)
            {
                var slot = slots[k];
                slot.HitOnly = true;
                slot.Gap = false;
                slots[k] = slot;
            }
        }

        public static bool PointsAtTop(in Piece p, in Aim aim) =>
            aim.HasHit && Mathf.Abs(aim.Hit.y - p.Top) < Near && Mathf.Abs(aim.Hit.x - p.Center.x) <= .5f && Mathf.Abs(aim.Hit.z - p.Center.z) <= .5f;

        // 벽의 앞뒤 면을 가리키는지. side는 어느 면인지(두께 방향 ±1).
        private static bool PointsAtFace(in Piece p, in Aim aim, out float side)
        {
            side = 0f;
            if (!aim.HasHit) return false;
            var d = aim.Hit - p.Center;
            float along = p.AlongX ? d.x : d.z, across = p.AlongX ? d.z : d.x;
            side = Mathf.Sign(across);
            return Mathf.Abs(along) <= .5f && Mathf.Abs(d.y) < p.Height * .5f - .01f && Mathf.Abs(Mathf.Abs(across) - T * .5f) < Near;
        }

        // 이 점을 채우는 부품이 있는지(벽 밑을 받치는지).
        private static bool Holds(List<Piece> pieces, Vector3 point)
        {
            foreach (var o in pieces)
            {
                var d = point - o.Center;
                float x = o.Upright && !o.AlongX ? T * .5f : .5f, z = o.Upright && o.AlongX ? T * .5f : .5f;
                if (Mathf.Abs(d.x) <= x + .02f && Mathf.Abs(d.z) <= z + .02f && Mathf.Abs(d.y) <= o.Height * .5f + .02f) return true;
            }
            return false;
        }

        private static void AddWall(List<Piece> pieces, List<Slot> slots, Vector3 at, float bottom, bool alongX, float height, int courses, float bias, bool stack)
        {
            at.y = bottom;
            var half = Line(alongX) * .5f;
            var up = Vector3.up * .5f;
            slots.Add(new Slot
            {
                Base = at, Upright = true, AlongX = alongX, Height = height, Courses = courses, Bias = bias, Stack = stack,
                Gap = !stack && WallCovers(pieces, at + half + up) && WallCovers(pieces, at - half + up),
            });
        }

        // 0·1 = ±x, 2·3 = ±z. 2 이상인 변에 서는 벽은 x로 이어진다.
        private static Vector3 Side(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.left : i == 2 ? Vector3.forward : Vector3.back;

        private static bool Close(float a, float b) => Mathf.Abs(a - b) < Near;

        // p와 같은 자리에서 아랫변(above) 또는 윗변(!above)이 y에 닿은 벽이 있는지.
        public static bool HasWallAt(List<Piece> pieces, Piece p, float y, bool above)
        {
            foreach (var o in pieces)
                if (o.Upright && o.AlongX == p.AlongX && Close(o.Center.x, p.Center.x) && Close(o.Center.z, p.Center.z) && Close(above ? o.Bottom : o.Top, y)) return true;
            return false;
        }

        private static bool OnFloor(List<Piece> pieces, Piece wall)
        {
            foreach (var o in pieces)
                if (!o.Upright && Close(o.Top, wall.Bottom) && Mathf.Abs(o.Center.x - wall.Center.x) < 1f && Mathf.Abs(o.Center.z - wall.Center.z) < 1f) return true;
            return false;
        }

        private static bool HasFloor(List<Piece> pieces, Vector3 at, float bottom)
        {
            foreach (var o in pieces)
                if (!o.Upright && Close(o.Bottom, bottom) && Close(o.Center.x, at.x) && Close(o.Center.z, at.z)) return true;
            return false;
        }

        // p까지 아래로 몇 단인지(문은 2단으로 센다). 1칸씩 어긋나게 쌓은 단도 센다.
        private static int CoursesUpTo(List<Piece> pieces, Piece p)
        {
            int count = 0;
            float top = p.Top;
            for (int guard = 0; guard < 16; guard++)
            {
                bool found = false;
                foreach (var o in pieces)
                {
                    if (!o.Upright || o.AlongX != p.AlongX || !Close(o.Top, top)) continue;
                    float dx = Mathf.Abs(o.Center.x - p.Center.x), dz = Mathf.Abs(o.Center.z - p.Center.z);
                    if ((p.AlongX ? dx : dz) > .5f || (p.AlongX ? dz : dx) > Near) continue;
                    count += Mathf.RoundToInt(o.Height);
                    top = o.Bottom;
                    found = true;
                    break;
                }
                if (!found) break;
            }
            return count;
        }

        /// <summary>세운 부품이 이 점을 덮는지(5cm 여유).</summary>
        public static bool WallCovers(List<Piece> pieces, Vector3 point)
        {
            foreach (var o in pieces)
            {
                if (!o.Upright) continue;
                var d = point - o.Center;
                float along = o.AlongX ? d.x : d.z, across = o.AlongX ? d.z : d.x;
                if (Mathf.Abs(along) <= .55f && Mathf.Abs(across) <= T * .5f + .05f && Mathf.Abs(d.y) <= o.Height * .5f + .05f) return true;
            }
            return false;
        }

        // ---- 점수(작을수록 조준에 가까움, m)

        public static float Score(in Slot slot, in Aim aim)
        {
            float best = float.PositiveInfinity;
            if (aim.HasHit) best = Distance(slot, aim.Hit) + OffCenter(slot, aim.Hit);
            if (!slot.HitOnly && Cross(slot, aim, out var at))
            {
                float d = Distance(slot, at);
                // 윗단의 틈은 그 칸 안을 지날 때만: 조금 벗어나도 잡으면 바로 밑 칸(창문 자리)을 고를 수 없다.
                if (slot.Gap && d < (slot.Hang ? .001f : GapReach)) return GapBias + d;
                float ray = slot.Hang && d < .001f ? HangRayBias : slot.Upright ? WallRayBias : slot.Roof ? RoofRayBias : FlatRayBias;
                best = Mathf.Min(best, d + OffCenter(slot, at) + ray);
            }
            // 거의 같은 점수면 나에게 가까운 쪽.
            var away = slot.Base - aim.Person;
            away.y = 0f;
            return best + slot.Bias + away.magnitude * .01f;
        }

        // 밀 수 있는 축에서 조준이 가운데를 벗어난 만큼. 이 값으로 1칸 단위 자리들 가운데 하나를 고른다.
        private static float OffCenter(in Slot slot, Vector3 p) =>
            SlideWeight * ((slot.SlideX ? Mathf.Min(.5f, Mathf.Abs(p.x - slot.Base.x)) : 0f) + (slot.SlideZ ? Mathf.Min(.5f, Mathf.Abs(p.z - slot.Base.z)) : 0f));

        // 점에서 자리(벽은 세로 면, 바닥은 가로 면)까지 거리.
        private static float Distance(in Slot slot, Vector3 p)
        {
            var d = p - slot.Base;
            if (!slot.Upright)
            {
                // 벽 윗부분이나 지붕 밑을 가리켜도 위쪽 자리가 잡히게 가까운 높이 차는 적게, 그보다 멀면 그대로 친다(아래를 보면 아래, 위를 보면 위).
                float x = Mathf.Max(0f, Mathf.Abs(d.x) - .5f), z = Mathf.Max(0f, Mathf.Abs(d.z) - .5f);
                float rise = Mathf.Abs(d.y - T * .5f);
                return Mathf.Sqrt(x * x + z * z) + rise * .2f + Mathf.Max(0f, rise - .6f);
            }
            float along = Mathf.Max(0f, Mathf.Abs(slot.AlongX ? d.x : d.z) - .5f), across = slot.AlongX ? d.z : d.x;
            float height = slot.Height * slot.Courses;
            float vertical = d.y < 0f ? -d.y : Mathf.Max(0f, d.y - height);
            if (slot.Stack) vertical = Mathf.Min(vertical, 1f) * .3f + Mathf.Max(0f, vertical - 1f);
            return Mathf.Sqrt(along * along + across * across + vertical * vertical);
        }

        // 조준선이 가리킨 표면에 닿기 전에 자리의 면을 지나는 점.
        private static bool Cross(in Slot slot, in Aim aim, out Vector3 at)
        {
            at = default;
            // 한참 아래를 가리키고 있으면 그 위를 지나는 조준선으로 지붕·윗단을 고르지 않는다(쿼터뷰).
            if (aim.HasHit && (!slot.Upright || slot.Stack || slot.Hang) && aim.Hit.y < slot.Base.y - .6f) return false;
            if (!CrossPlane(aim, slot.Base + (slot.Upright ? Vector3.zero : Vector3.up * (T * .5f)), slot.Upright ? Normal(slot.AlongX) : Vector3.up, out at, out float t)) return false;
            if (aim.HasHit && t > (aim.Hit - aim.Origin).magnitude + .05f) return false;
            if (!aim.Centered) return true;
            var forward = new Vector3(aim.Direction.x, 0f, aim.Direction.z);
            return Vector3.Dot(slot.Base - aim.Person, forward) > -.6f * forward.magnitude;
        }

        public static bool CrossPlane(in Aim aim, Vector3 point, Vector3 normal, out Vector3 at, out float t)
        {
            at = default;
            t = 0f;
            float speed = Vector3.Dot(aim.Direction, normal);
            if (Mathf.Abs(speed) < 1e-3f) return false;
            t = Vector3.Dot(point - aim.Origin, normal) / speed;
            at = aim.Origin + aim.Direction * t;
            return t > 0f;
        }
    }
}
