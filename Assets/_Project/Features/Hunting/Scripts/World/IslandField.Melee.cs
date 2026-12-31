using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 근접 공격의 방향과 판정(12-29 사용자).
    // - 방향: 백뷰에서는 공격하는 동안 몸 전체가 카메라 쪽을 본다. 무기가 닿기 시작하면 그 방향을 지킨다. 탑뷰는 예전처럼 가던 쪽을 본다.
    // - 판정: 화면에 그려진 무기(쥔 손 → 끝)가 지난 프레임부터 지금까지 지나간 자리를 짐승 몸통(화살과 같은 캡슐)과 견준다.
    //   칼을 가슴 높이에서 옆으로 베어도 발밑의 토끼·쥐를 잡을 수 있게 위에서 내려다본 자리로만 재고, 높이는 MeleeHeight 안이면 맞는다.
    // 입력과 휘두르는 시간은 IslandField.UpdateMelee가 맡는다.
    public sealed partial class IslandField
    {
        // 공격할 때 몸이 도는 빠르기(도/초). 뒤를 보고 있어도 무기가 닿기 전에 다 돈다.
        const float SwingTurn = 1080;
        // 무기가 닿는 구간: 맞는 순간(AttackHitAt)의 이 비율부터, 그 뒤로 진행도가 이만큼 더 갈 때까지. 젖히거나 거두는 동안은 맞지 않는다.
        const float SweepFrom = .7f, SweepAfter = .2f;
        // 지나간 자리를 이 간격(m)으로 나눠 본다. 프레임이 낮아도 사이의 짐승을 건너뛰지 않게 한다.
        const float SweepStep = .1f;
        const int SweepMostSteps = 24;
        // 발 높이 차이(m)가 이 안이어야 맞는다.
        const float MeleeHeight = 1.5f;
        // 몸에 붙은 짐승은 무기가 그 위로 지나가므로, 앞쪽 이 거리(m) 안이면 맞은 것으로 본다.
        const float MeleeClose = .5f;
        // 이보다 먼 짐승은 자세히 재지 않는다(m).
        const float MeleeFar = 5;
        // 상어는 물속에 있어 창이 지나간 자리로 재지 않고, 찌르는 쪽으로 이 거리(m)까지 본다.
        const float SharkReach = 2.3f;
        // 무기를 휘두르는 높이(m).
        const float SwingHeight = 1.1f;

        // 옆·뒤로 달리며 공격할 때 걷는 빠르기까지 줄어드는 시간(초).
        const float SwingSlowSeconds = .15f;

        // 공격하는 동안 몸이 볼 방향(도)과, 옆·뒤로 가느라 느려진 정도(0~1).
        float swingYaw, swingSlow;
        // LateUpdate에서 자세를 다 잡은 뒤 무기가 놓인 선과, 그때의 휘두르기(횟수·진행도·프레임).
        Vector3 lineGrip, lineTip;
        int lineSwing = -1, lineFrame = -1;
        float linePhase;
        // 지난번에 본 선. 이번 휘두르기에서 아직 본 적이 없으면 sweepKnown이 false.
        Vector3 sweepGrip, sweepTip;
        bool sweepKnown, sharkChecked, swingLanded;
        // 이번 휘두르기에 이미 맞은 짐승. 한 번 휘둘러 같은 짐승을 두 번 맞히지 않는다.
        readonly HashSet<object> swingStruck = new HashSet<object>();

        /// <summary>공격하느라 몸이 카메라 쪽을 보는 중.</summary>
        bool SwingFacing => SwingPhase >= 0 && !Resting && cam != null && cam.ThirdPerson && (!cam.TopView || cam.Indoor);

        void BeginSweep()
        {
            sweepKnown = sharkChecked = swingLanded = swingCut = false;
            swingStruck.Clear();
        }

        // 무기가 닿기 전까지는 카메라를 따라 돌고, 그 뒤로는 휘두르던 방향을 지킨다.
        void AimSwing()
        {
            if (cam != null && SwingPhase < SurvivorMotion.AttackHitAt(swingMove) * SweepFrom) swingYaw = cam.Yaw;
        }

        /// <summary>이번 프레임에 그려진 무기의 선(쥔 손 → 끝). 도구는 HeldItemView가, 창은 TickSpear가 알린다.</summary>
        internal void SetWeaponLine(Vector3 grip, Vector3 tip)
        {
            if (SwingPhase < 0) return;
            lineGrip = grip;
            lineTip = tip;
            lineSwing = swings;
            linePhase = SwingPhase;
            lineFrame = Time.frameCount;
        }

        // 지난 프레임에 그려진 무기를 본다. 판정이 화면에 보인 모습 그대로가 되고, 짐승을 죽이거나 무기가 부서지는 일도 Update에서만 일어난다.
        void SweepWeapon()
        {
            if (lineSwing != swings || lineFrame != Time.frameCount - 1) return;
            float hitAt = SurvivorMotion.AttackHitAt(swingMove);
            if (linePhase >= hitAt * SweepFrom && linePhase <= hitAt + SweepAfter)
            {
                if (!sweepKnown)
                {
                    sweepGrip = lineGrip;
                    sweepTip = lineTip;
                }
                bool landed = swingLanded || swingCut;
                StrikeSwept(linePhase >= hitAt);
                CutBush();
                // 짐승을 맞혔거나 덤불을 벴을 때만 한 번 닳는다. 무기가 부서질 수 있어, 방장에게 맞힌 소식이 모두 간 뒤에 둔다.
                if (!landed && (swingLanded || swingCut) && heldWear != null && heldItem.TryGetHeld(out var weapon))
                    heldWear.Wear(weapon, swingWeapon is MeleeWeapon.Spear or MeleeWeapon.Knife ? ItemDurability.WeaponHit : ItemDurability.ToolHit);
            }
            sweepGrip = lineGrip;
            sweepTip = lineTip;
            sweepKnown = true;
        }

        // 무기가 지나간 자리의 짐승을 맞힌다. 토끼·쥐는 한 번에 죽고, 멧돼지·늑대·사슴은 무기 데미지만큼 깎인다.
        // 큰 짐승은 머리 판정에 걸리지 않게 몸통 쪽 점으로 맞힌다(근접은 무기 데미지 그대로).
        void StrikeSwept(bool close)
        {
            foreach (var h in hares)
                if (h.state != HareState.Dead && Swept(h, h.body.TransformPoint(0, .10f, -.10f), h.body.TransformPoint(0, .12f, .15f),
                        .10f * h.body.lossyScale.z, h.body.position, close, out var at))
                    Land(h, h.body.position + Vector3.up * .1f, at);
            for (int i = 0; i < rats.Count; i++)
            {
                var r = rats[i];
                if (!r.Dead && Swept(r, r.Tail, r.Nose, r.Radius, r.Body.position, close, out var at)) Land(r, r.Body.position + Vector3.up * .05f, at);
            }
            for (int i = 0; i < boars.Count; i++)
            {
                var b = boars[i];
                if (!b.Dead && Swept(b, b.Tail, b.Nose, b.Radius, b.Body.position, close, out var at)) Land(b, b.Body.position + Vector3.up * .45f, at);
            }
            // 땅의 닭과, 손 닿는 높이의 새·다람쥐.
            foreach (var c in critters.All)
            {
                if (c.Dead) continue;
                var center = TreeCritters.Center(c);
                if (Swept(c, center, center, TreeCritters.Radius(c), c.Root.position, close, out var at)) Land(c, center, at);
            }
            for (int i = 0; i < wolves.Count; i++)
            {
                var w = wolves[i];
                if (!w.Dead && Swept(w, w.HitTail, w.HitNose, w.Radius, w.Body.position, close, out var at)) Land(w, w.Body.position + Vector3.up * .4f, at);
            }
            for (int i = 0; i < deer.Count; i++)
            {
                var d = deer[i];
                if (!d.Dead && Swept(d, d.Tail, d.Nose, d.Radius, d.Body.position, close, out var at)) Land(d, d.Body.position + Vector3.up * .7f, at);
            }
            for (int i = 0; i < pups.Count; i++)
            {
                var p = pups[i];
                if (!p.Dead && Swept(p, p.Tail, p.Nose, p.Radius, p.Body.position, close, out var at)) Land(p, p.Body.position + Vector3.up * .15f, at);
            }
            if (!close || sharkChecked) return;
            sharkChecked = true;
            var struck = Vector3.zero;
            if (MeleeHitShark(_player.position, SwingAhead, SwingBlow, ref struck)) Landed(struck);
        }

        Vector3 SwingBlow => SwingAhead * swingStats.push + Vector3.up * swingStats.lift;

        // point: 방장에게 알리는 맞은 자리(몸통), at: 효과가 터질 자리(무기가 닿은 몸 겉).
        void Land(object animal, Vector3 point, Vector3 at)
        {
            swingStruck.Add(animal);
            HitAnimal(animal, SwingBlow, point);
            Landed(at);
        }

        void Landed(Vector3 at)
        {
            Startle(at);
            hitBurst ??= new HitBurst(_player);
            hitBurst.Play(at, SwingAhead, swingStats.burst);
            // 여럿을 맞혀도 멈칫·흔들림·내구도는 한 번 휘두를 때 한 번이다.
            if (swingLanded) return;
            swingLanded = true;
            hitStop = swingStats.stop;
            cam?.Shake(swingStats.shake);
        }

        // 무기가 지나간 자리에 tail~nose를 잇는 굵기 radius의 몸이 닿았는지. at: 닿은 몸 겉.
        bool Swept(object animal, Vector3 tail, Vector3 nose, float radius, Vector3 feet, bool close, out Vector3 at)
        {
            at = tail;
            var origin = _player.position;
            if (Mathf.Abs(feet.y - origin.y) > MeleeHeight || FlatGap(feet, origin) > MeleeFar * MeleeFar || swingStruck.Contains(animal)) return false;
            Vector2 a = Above(tail), b = Above(nose);
            float reach = radius + swingStats.width, along = 0;
            Vector2 from = Above(origin);
            bool hit = false;
            if (close)
            {
                along = Along(from, a, b);
                var gap = Vector2.Lerp(a, b, along) - from;
                hit = gap.sqrMagnitude < MeleeClose * MeleeClose && Vector2.Dot(gap, Above(SwingAhead)) >= 0;
            }
            if (!hit && !BladeOver(a, b, reach, out along)) return false;
            var body = Vector3.Lerp(tail, nose, along);
            if (SwingBlocked(origin, new Vector3(body.x, feet.y, body.z))) return false;
            // 효과는 몸속이 아니라 때린 사람 쪽 겉에서 터지게 한다.
            var toward = origin + Vector3.up * SwingHeight - body;
            at = body + toward.normalized * Mathf.Min(radius, toward.magnitude);
            return true;
        }

        // 위에서 봤을 때 지난 프레임부터 지금까지 무기가 지나간 자리가 선분 a~b에서 reach 안에 들었는지. along: a~b에서 닿은 곳(0~1).
        bool BladeOver(Vector2 a, Vector2 b, float reach, out float along)
        {
            along = 0;
            float travel = Mathf.Max((lineTip - sweepTip).magnitude, (lineGrip - sweepGrip).magnitude);
            int steps = Mathf.Clamp(Mathf.CeilToInt(travel / SweepStep), 1, SweepMostSteps);
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                var grip = Vector3.Lerp(sweepGrip, lineGrip, t);
                // 무기는 손을 중심으로 돌므로 끝도 원을 그리게 잇는다.
                var tip = grip + Vector3.Slerp(sweepTip - sweepGrip, lineTip - lineGrip, t);
                if (Gap(Above(grip), Above(tip), a, b, out along) <= reach) return true;
            }
            return false;
        }

        // 나무·바위·벽이 사이에 있으면 맞지 않는다. 바위에 기대거나 가지에 앉은 짐승까지 막히지 않게 짐승 바로 앞(.25m)은 보지 않는다.
        bool SwingBlocked(Vector3 origin, Vector3 target)
        {
            var from = origin + Vector3.up * SwingHeight;
            var way = target + Vector3.up * .2f - from;
            float length = way.magnitude - .25f;
            return length > 0 && world.Obstacle(new Ray(from, way), length) || WallBetween(origin, target);
        }

        static Vector2 Above(Vector3 p) => new Vector2(p.x, p.z);

        // 선분 a~b에서 p에 가장 가까운 곳(0~1).
        static float Along(Vector2 p, Vector2 a, Vector2 b)
        {
            var way = b - a;
            float length = way.sqrMagnitude;
            return length < 1e-8f ? 0 : Mathf.Clamp01(Vector2.Dot(p - a, way) / length);
        }

        // 위에서 본 두 선분(무기 a~b, 몸 c~d) 사이의 거리. 엇갈리면 0. along: 몸에서 가장 가까운 곳(0~1).
        static float Gap(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float along)
        {
            static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
            Vector2 weapon = b - a, body = d - c;
            float turn = Cross(weapon, body);
            if (Mathf.Abs(turn) > 1e-8f)
            {
                float t = Cross(c - a, body) / turn;
                along = Cross(c - a, weapon) / turn;
                if (t >= 0 && t <= 1 && along >= 0 && along <= 1) return 0;
            }
            // 엇갈리지 않으면 네 끝 중 하나에서 가장 가깝다.
            along = Along(a, c, d);
            float best = Vector2.Distance(a, Vector2.Lerp(c, d, along));
            float other = Along(b, c, d), gap = Vector2.Distance(b, Vector2.Lerp(c, d, other));
            if (gap < best)
            {
                best = gap;
                along = other;
            }
            gap = Vector2.Distance(c, Vector2.Lerp(a, b, Along(c, a, b)));
            if (gap < best)
            {
                best = gap;
                along = 0;
            }
            gap = Vector2.Distance(d, Vector2.Lerp(a, b, Along(d, a, b)));
            if (gap < best)
            {
                best = gap;
                along = 1;
            }
            return best;
        }
    }
}
