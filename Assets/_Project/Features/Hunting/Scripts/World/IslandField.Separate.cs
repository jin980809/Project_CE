using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 살아 있는 땅 동물끼리 몸이 겹치면 서로 밀려나게 한다(12-23 사용자). 멧돼지·늑대·새끼 늑대·사슴·토끼·쥐·닭.
    // 단단한 충돌체로 막지 않는 까닭은 사람끼리와 같다(IslandField.Crowd): 좁은 곳에서 서로 길을 막아 끼지 않게.
    // 방장(혼자면 이 PC)만 동물을 움직이므로 방장만 민다. 참가자는 방장이 보낸 자리를 따라간다.
    public sealed partial class IslandField
    {
        // 몸 하나를 앞(가슴)·뒤(엉덩이) 원 두 개로 본다. 네발짐승은 길어서 원 하나로는 앞뒤가 겹치거나 옆이 너무 벌어진다.
        struct AnimalDisc
        {
            public object Animal;
            public Transform Body;
            public Vector3 Front, Back;
            public float Radius, Mass, Span;
            public bool Fixed, Small;
            public Vector3 Push;
        }

        // 몸통 반폭(m). 늑대·사슴은 몸 크기(배율)에 곱한다.
        const float BoarGirth = .36f, WolfGirth = .22f, DeerGirth = .21f, PupGirth = .2f, HareGirth = .13f, RatGirth = .1f, ChickenGirth = .17f;
        // 겹친 깊이를 푸는 빠르기(1/초)와 가장 빨리 밀리는 속도(m/s). 달려드는 늑대끼리도 풀리되 순간이동처럼 보이지 않을 만큼.
        const float ApartRate = 8f, ApartSpeed = 2.5f;
        // 사람에게서 이보다(m) 먼 동물은 보이지 않으므로 재지 않는다.
        const float ApartRange = 70f;
        // 높이가 이보다(m) 다르면 겹치지 않은 것으로 본다.
        const float ApartHeight = 1f;

        readonly List<AnimalDisc> discs = new List<AnimalDisc>();

        void SeparateAnimals(float dt)
        {
            if (dt <= 0) return;
            CollectDiscs();
            for (int i = 0; i < discs.Count; i++)
                for (int j = i + 1; j < discs.Count; j++)
                    PushPair(i, j);
            float most = ApartSpeed * dt;
            for (int i = 0; i < discs.Count; i++)
            {
                var d = discs[i];
                if (d.Fixed || d.Push.sqrMagnitude < 1e-8f) continue;
                Shove(d, Vector3.ClampMagnitude(d.Push * Mathf.Min(1, ApartRate * dt), most));
            }
        }

        void CollectDiscs()
        {
            discs.Clear();
            foreach (var b in boars)
                if (!b.Dead) AddDisc(b, b.Body, b.Nose, BoarGirth, !b.Yields, false);
            foreach (var w in wolves)
                if (!w.Dead && !w.Lurking && !w.Emerging && !w.Airborne) AddDisc(w, w.Body, w.Nose, WolfGirth * w.Body.lossyScale.z, !w.Yields, false);
            foreach (var d in deer)
                if (!d.Dead) AddDisc(d, d.Body, d.Nose, DeerGirth * d.Body.lossyScale.z, false, false);
            foreach (var p in pups)
                if (!p.Dead) AddDisc(p, p.Body, p.Body.position, PupGirth, !p.Yields, false);
            foreach (var h in hares)
                if (h.state != HareState.Dead && h.state != HareState.Leap) AddDisc(h, h.body, h.body.position, HareGirth, h.perched, true);
            foreach (var r in rats)
                if (!r.Dead) AddDisc(r, r.Body, r.Body.position, RatGirth, false, true);
            if (critters == null) return;
            foreach (var c in critters.All)
                if (c.chicken && !c.Dead && !c.carried) AddDisc(c, c.root, c.root.position, ChickenGirth, false, true);
        }

        void AddDisc(object animal, Transform body, Vector3 nose, float radius, bool stays, bool small)
        {
            var at = body.position;
            if (FlatGap(NearestPlayer(at), at) > ApartRange * ApartRange) return;
            nose.y = at.y;
            // 앞 원은 코끝까지, 뒤 원은 같은 길이만큼 뒤로.
            var half = Flat(body.forward) * Mathf.Max(0, (nose - at).magnitude - radius);
            discs.Add(new AnimalDisc
            {
                Animal = animal, Body = body, Front = at + half, Back = at - half, Radius = radius, Mass = radius * radius,
                Span = half.magnitude + radius, Fixed = stays, Small = small
            });
        }

        void PushPair(int i, int j)
        {
            var a = discs[i];
            var b = discs[j];
            if (a.Fixed && b.Fixed) return;
            var between = a.Body.position - b.Body.position;
            if (Mathf.Abs(between.y) > ApartHeight) return;
            between.y = 0;
            float reach = a.Span + b.Span;
            if (between.sqrMagnitude >= reach * reach) return;
            float gap = Closest(a.Front, a.Back, b.Front, b.Back, out var away);
            float depth = a.Radius + b.Radius - gap;
            if (depth <= 0) return;
            // 몸 가운데 줄이 엇갈렸거나 똑같은 자리면 가운데끼리 멀어지는 쪽으로, 그것도 없으면 옆으로 민다.
            if (gap < .02f) away = between.sqrMagnitude > 1e-4f ? between : a.Body.right;
            away.y = 0;
            away.Normalize();
            // 무거운 쪽은 덜 밀린다. 버티는 쪽은 상대가 모두 비킨다.
            float share = a.Fixed ? 0 : b.Fixed ? 1 : b.Mass / (a.Mass + b.Mass);
            a.Push += away * (depth * share);
            b.Push -= away * (depth * (1 - share));
            discs[i] = a;
            discs[j] = b;
        }

        // 평면에서 두 선분의 가장 가까운 거리. away: b에서 a로 가는 벡터.
        static float Closest(Vector3 a0, Vector3 a1, Vector3 b0, Vector3 b1, out Vector3 away)
        {
            a0.y = a1.y = b0.y = b1.y = 0;
            Vector3 da = a1 - a0, db = b1 - b0, r = a0 - b0;
            float cross = da.x * db.z - da.z * db.x;
            if (Mathf.Abs(cross) > 1e-6f)
            {
                float s = (db.x * r.z - db.z * r.x) / cross, t = (da.x * r.z - da.z * r.x) / cross;
                if (s >= 0 && s <= 1 && t >= 0 && t <= 1)
                {
                    away = Vector3.zero;
                    return 0;
                }
            }
            away = a0 - OnSegment(a0, b0, b1);
            Nearer(a1 - OnSegment(a1, b0, b1), ref away);
            Nearer(OnSegment(b0, a0, a1) - b0, ref away);
            Nearer(OnSegment(b1, a0, a1) - b1, ref away);
            return away.magnitude;
        }

        static void Nearer(Vector3 other, ref Vector3 best)
        {
            if (other.sqrMagnitude < best.sqrMagnitude) best = other;
        }

        static Vector3 OnSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a;
            float length = ab.sqrMagnitude;
            return length < 1e-8f ? a : a + ab * Mathf.Clamp01(Vector3.Dot(p - a, ab) / length);
        }

        // 그 동물이 걸을 수 있는 곳으로만 민다(벽·바위·물 속으로 밀려 들어가지 않게). 막혔으면 비스듬히 밀어 본다.
        void Shove(AnimalDisc d, Vector3 push)
        {
            PennedStep = TameOf(d.Animal) != null;
            ShoveOpen(d, push);
            PennedStep = false;
        }

        void ShoveOpen(AnimalDisc d, Vector3 push)
        {
            float step = push.magnitude;
            var way = push / step;
            for (int i = 0; i < 3; i++)
            {
                var turned = i == 0 ? way : Quaternion.Euler(0, i == 1 ? 60 : -60, 0) * way;
                bool open;
                Vector3 next;
                if (d.Animal is Hare) open = CanHareMove(d.Body.position, turned, step, out next);
                else if (d.Small) open = RatStep(d.Body.position, turned, step, out next, out _);
                else open = BoarStep(d.Body.position, turned, step, out next, out _);
                if (!open) continue;
                d.Body.position = EaseStep(d.Body, next);
                return;
            }
        }
    }
}
