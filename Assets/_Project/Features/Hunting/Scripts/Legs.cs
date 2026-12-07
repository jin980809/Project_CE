using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // Kneels the survivor: left foot planted in front with the knee at a right angle, right knee on the ground.
    public sealed class Legs
    {
        // Height of the right knee joint when the trousers touch the ground, and of its ankle with the toes tucked under.
        const float KneeHeight = .095f, TuckedAnkle = .185f;
        // Where the hips go, and how far they tip forward, in degrees.
        const float HipsForward = .12f, HipsTip = 26;
        // Where the left foot is planted to the side, and how high it is lifted on the way.
        const float FootAside = .23f, StepHeight = .12f;
        // Height of the hip above the right knee, as a share of the thigh. Below 1 the survivor sits back a little.
        const float TuckedFoot = 62, ThighHeight = .95f;

        sealed class Leg
        {
            public Transform upper, lower, foot, toes;
            public Quaternion upperFrame, lowerFrame;
            public float thigh, shin;
        }

        readonly Transform player, hips;
        readonly Leg left, right;

        // Every bone this class turns, so its rest pose can be restored before the clips run.
        public readonly List<Transform> Bones = new List<Transform>();

        public Legs(Transform player)
        {
            this.player = player;
            var bones = new Dictionary<string, Transform>();
            foreach (var t in player.GetComponentsInChildren<Transform>()) bones[t.name] = t;
            Transform Bone(string name)
            {
                if (!bones.TryGetValue(name, out var bone)) throw new System.InvalidOperationException("Missing survivor bone: " + name);
                return bone;
            }
            Leg Limb(string side)
            {
                var leg = new Leg
                {
                    upper = Bone(side + "UpperLeg"), lower = Bone(side + "LowerLeg"),
                    foot = Bone(side + "Foot"), toes = Bone(side + "Toes")
                };
                Vector3 first = leg.lower.position - leg.upper.position, second = leg.foot.position - leg.lower.position;
                Bones.AddRange(new[] { leg.upper, leg.lower, leg.foot, leg.toes });
                leg.thigh = first.magnitude;
                leg.shin = second.magnitude;
                // Knees bend around the left-right axis.
                leg.upperFrame = Quaternion.Inverse(leg.upper.rotation) * Quaternion.LookRotation(first, player.right);
                leg.lowerFrame = Quaternion.Inverse(leg.lower.rotation) * Quaternion.LookRotation(second, player.right);
                return leg;
            }
            hips = Bone("Hips");
            left = Limb("Left");
            right = Limb("Right");
        }

        // Call after the clips are evaluated and before the upper body is posed.
        public void Kneel(float weight)
        {
            if (weight <= 0) return;
            Vector3 up = Vector3.up, forward = player.forward, side = player.right;
            float ground = player.position.y;
            Vector3 leftFrom = left.foot.position, rightFrom = right.foot.position;
            Quaternion leftFlat = left.foot.rotation, rightFlat = right.foot.rotation, toesFlat = right.toes.rotation;

            // Low enough for the right knee to reach the ground with a nearly upright thigh.
            hips.rotation = Quaternion.AngleAxis(HipsTip * weight, side) * hips.rotation;
            float drop = right.upper.position.y - (ground + KneeHeight + right.thigh * ThighHeight);
            hips.position += (forward * HipsForward - up * drop) * weight;

            // A right angle at the left knee fixes how far the foot is from the hip.
            var hip = left.upper.position;
            float ankle = leftFrom.y;
            var aside = player.position - side * FootAside;
            float across = Vector3.Dot(aside - hip, side), height = hip.y - ankle;
            float ahead = Mathf.Sqrt(Mathf.Max(0, left.thigh * left.thigh + left.shin * left.shin - across * across - height * height));
            var planted = hip + side * across + forward * ahead;
            planted.y = ankle;
            var step = Vector3.Lerp(leftFrom, planted, weight) + up * (StepHeight * 4 * weight * (1 - weight));
            Bend(left, step, forward - side * (.35f * weight), weight);
            left.foot.rotation = leftFlat;

            // The right shin lies back along the ground, resting on the toes.
            var knee = right.upper.position;
            float fall = knee.y - ground - KneeHeight;
            knee += forward * Mathf.Sqrt(Mathf.Max(0, right.thigh * right.thigh - fall * fall)) - up * fall;
            float rise = TuckedAnkle - KneeHeight;
            var tucked = knee - forward * Mathf.Sqrt(right.shin * right.shin - rise * rise) + up * rise;
            Bend(right, Vector3.Lerp(rightFrom, tucked, weight), forward - up * weight, weight);
            right.foot.rotation = Quaternion.AngleAxis(TuckedFoot * weight, side) * rightFlat;
            right.toes.rotation = toesFlat;
        }

        public void Rest(float seated, float reclined)
        {
            Vector3 forward = player.forward, side = player.right, up = Vector3.up;
            float length = left.thigh + left.shin;
            Vector3 leftStart = left.foot.position, rightStart = right.foot.position;
            Quaternion leftFlat = left.foot.rotation, rightFlat = right.foot.rotation;

            // 엉덩이를 먼저 발뒤꿈치 뒤로 내린 다음, 등을 바닥으로 기울인다.
            float height = length * Mathf.Lerp(.22f, .19f, reclined);
            hips.position += seated * (up * (player.position.y + height - hips.position.y) - forward * (.39f * length));
            hips.rotation = Quaternion.AngleAxis(9f * seated - 95f * reclined, side) * hips.rotation;

            RestFoot(left, -1f, leftStart, leftFlat);
            RestFoot(right, 1f, rightStart, rightFlat);

            void RestFoot(Leg leg, float sign, Vector3 start, Quaternion flat)
            {
                float reach = Mathf.Lerp(.49f, .93f, reclined) * (leg.thigh + leg.shin);
                var target = leg.upper.position + forward * reach + side * (sign * length * .08f);
                target.y = Mathf.Lerp(start.y, player.position.y + length * .13f, reclined);
                Bend(leg, Vector3.Lerp(start, target, seated), up + forward + side * (sign * .3f), seated);
                leg.foot.rotation = Quaternion.AngleAxis(-72f * reclined, side) * flat;
            }
        }

        public void SwimKick(float weight, float drive, float angle)
        {
            Kick(left, Mathf.Sin(2f * angle));
            Kick(right, -Mathf.Sin(2f * angle));

            void Kick(Leg leg, float beat)
            {
                Vector3 side = player.right;
                float swing = -12f + Mathf.Lerp(13f, 23f, drive) * beat;
                leg.upper.rotation = Quaternion.AngleAxis(swing * weight, side) * leg.upper.rotation;
                leg.lower.rotation = Quaternion.AngleAxis((20f - 16f * beat) * weight, side) * leg.lower.rotation;
                leg.foot.rotation = Quaternion.AngleAxis(18f * weight, side) * leg.foot.rotation;
            }
        }

        static void Bend(Leg leg, Vector3 ankle, Vector3 toward, float weight)
        {
            var root = leg.upper.position;
            var line = ankle - root;
            float distance = Mathf.Clamp(line.magnitude, Mathf.Abs(leg.thigh - leg.shin) + .02f, leg.thigh + leg.shin - .0005f);
            var along = line.normalized;
            var bend = Vector3.ProjectOnPlane(toward, along).normalized;
            float x = (leg.thigh * leg.thigh - leg.shin * leg.shin + distance * distance) / (2 * distance);
            var knee = root + along * x + bend * Mathf.Sqrt(Mathf.Max(0, leg.thigh * leg.thigh - x * x));
            var end = root + along * distance;
            var hinge = Vector3.Cross(bend, along);
            // Eases in from the clip, whose knees are never exactly where the solution puts them.
            float blend = Mathf.SmoothStep(0, 1, weight * 5);
            Quaternion upper = leg.upper.rotation, lower = leg.lower.rotation;
            leg.upper.rotation = Quaternion.Slerp(upper, Quaternion.LookRotation(knee - root, hinge) * Quaternion.Inverse(leg.upperFrame), blend);
            leg.lower.rotation = Quaternion.Slerp(lower, Quaternion.LookRotation(end - knee, hinge) * Quaternion.Inverse(leg.lowerFrame), blend);
        }
    }
}
