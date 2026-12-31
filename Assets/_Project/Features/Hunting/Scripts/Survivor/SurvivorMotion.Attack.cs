using ProjectCE.Core;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace ProjectCE.Features.Hunting
{
    // 근접 공격 동작(12-23 사용자): 무기마다 다른 클립을 쓴다. 서 있으면 온몸(내딛기·숙이기까지)으로, 걷거나 달리면 오른팔만 덮어 움직이면서 휘두른다.
    // 팔만 덮을 때 몸통은 클립에 맡기지 않는다. Humanoid는 몸통을 비틀면 골반(다리)이 반대로 돌아서, 클립에서 잰 회전(turn)을 Archer가 척추 뼈에 직접 얹는다.
    // 진행도는 밖(IslandField·SurvivorGear)에서 받는다. 그래야 맞는 순간 판정·멈칫과 동작이 어긋나지 않는다.
    public sealed partial class SurvivorMotion
    {
        /// <summary>근접 공격 동작.</summary>
        public enum AttackMove : byte { None, Stab, SlashIn, SlashOut, Cleave, Smash, Sweep }

        const int AttackLayer = 5, AttackBodyLayer = 6;
        // 팔이 공격 동작으로 들어가는·빠지는 시간, 이어지는 공격끼리 겹치는 시간(초).
        const float AttackIn = .08f, AttackOut = .25f, AttackCross = .12f;
        // 온몸 동작과 팔만 동작 사이를 바꾸는 시간(초).
        const float AttackStand = .12f;

        struct AttackAct
        {
            public AttackMove move;
            public string clip;
            // 클립에서 쓰는 구간과 그 안에서 무기가 닿는 때(초).
            public float from, hit, to;
            // 한 번 휘두르는 시간(초)과 맞는 순간(그 비율).
            public float seconds, hitAt;
            // 두 손으로 쥐는 도구: 휘두르는 동안 손잡이를 아래로 밀어 오른손이 위쪽을 쥐는 거리, 왼손이 쥐는 곳(오른손에서 머리 쪽으로, m). 0이면 클립 그대로.
            public float slide, left;
            // 가슴이 옆·뒤로 기울 수 있는 각도(도). 0이면 클립 그대로.
            public float sway;
            // 걷거나 달리며 휘두를 때 쓰는 한 손 동작. 팔과 몸통을 클립보다 작게 움직인다. 시간과 맞는 순간은 원래 것을 따른다. None(창)이면 클립 그대로.
            public AttackMove moving;
            // 구간을 12등분한 자리마다 가슴이 몸 앞에서 돌아간 각도(숙임, 오른쪽, 왼쪽 기울임). 서기 클립과 비교해 쟀다.
            public Vector3[] turn;
        }

        static readonly AttackAct[] AttackActs =
        {
            // 창: 두 손으로 뒤로 당겼다가 한 발 내디디며 찌른다.
            new AttackAct { move = AttackMove.Stab, clip = "HumanM@AttackPolearm01", from = .16f, hit = .42f, to = .82f, seconds = .6f, hitAt = .4f, turn = new[]
            {
                new Vector3(6, -10, -4), new Vector3(-3, 0, -10), new Vector3(-8, 14, -19), new Vector3(-5, 28, -19), new Vector3(15, 31, 6),
                new Vector3(32, 31, 21), new Vector3(37, 28, 18), new Vector3(38, 27, 17), new Vector3(38, 26, 15),
                new Vector3(37, 23, 13), new Vector3(36, 21, 11), new Vector3(35, 17, 9), new Vector3(33, 14, 7),
            } },
            // 돌칼 첫 번째: 오른쪽 위에서 왼쪽으로.
            new AttackAct { move = AttackMove.SlashIn, clip = "HumanM@Attack1H02_R", from = .24f, hit = .43f, to = .90f, seconds = .52f, hitAt = .4f, moving = AttackMove.SlashIn, turn = new[]
            {
                new Vector3(12, -7, -10), new Vector3(14, -1, -6), new Vector3(18, 3, -4), new Vector3(21, -10, -5), new Vector3(23, -50, -13),
                new Vector3(25, -71, -17), new Vector3(28, -79, -17), new Vector3(30, -80, -16), new Vector3(32, -77, -13),
                new Vector3(34, -71, -10), new Vector3(36, -64, -7), new Vector3(37, -58, -5), new Vector3(38, -52, -3),
            } },
            // 돌칼 두 번째: 왼쪽에서 오른쪽으로 되받아.
            new AttackAct { move = AttackMove.SlashOut, clip = "HumanM@Attack1H04_R", from = .24f, hit = .425f, to = .84f, seconds = .52f, hitAt = .4f, moving = AttackMove.SlashOut, turn = new[]
            {
                new Vector3(-3, -60, 10), new Vector3(-3, -65, 9), new Vector3(5, -61, 3), new Vector3(16, -52, -5), new Vector3(11, -39, -7),
                new Vector3(0, -25, -6), new Vector3(-4, -18, -5), new Vector3(-5, -14, -5), new Vector3(-5, -10, -4),
                new Vector3(-3, -9, -4), new Vector3(-1, -8, -3), new Vector3(3, -7, -3), new Vector3(6, -7, -3),
            } },
            // 도끼: 오른쪽 뒤에서 왼쪽으로 크게 옆으로. 클립은 젖힐 때 가슴이 옆으로 56°, 뒤로 65° 꺾여 몸이 사선으로 쓰러져 보여서 세운다(12-23 사용자).
            new AttackAct { move = AttackMove.Cleave, clip = "HumanM@Attack2H03", from = .19f, hit = .33f, to = .85f, seconds = .78f, hitAt = .45f, slide = .15f, left = -.15f, sway = 15, moving = AttackMove.SlashIn, turn = new[]
            {
                new Vector3(34, 70, -65), new Vector3(17, 78, -46), new Vector3(-8, 37, -27), new Vector3(27, 2, -4), new Vector3(42, -11, -5),
                new Vector3(36, -40, -21), new Vector3(34, -50, -24), new Vector3(33, -54, -26), new Vector3(32, -55, -26),
                new Vector3(31, -54, -25), new Vector3(31, -52, -24), new Vector3(30, -49, -22), new Vector3(29, -45, -20),
            } },
            // 곡괭이: 머리 위로 들었다가 내려찍는다.
            new AttackAct { move = AttackMove.Smash, clip = "HumanM@Attack2H02", from = .45f, hit = .75f, to = 1.23f, seconds = .78f, hitAt = .5f, slide = .15f, left = -.15f, moving = AttackMove.SlashIn, turn = new[]
            {
                new Vector3(-27, -16, 7), new Vector3(-29, -16, 6), new Vector3(-30, -16, 5), new Vector3(-18, -14, 3), new Vector3(34, -5, 1),
                new Vector3(71, -4, -3), new Vector3(82, -10, -10), new Vector3(84, -14, -12), new Vector3(81, -10, -6),
                new Vector3(76, -9, -2), new Vector3(68, -10, 0), new Vector3(61, -13, 1), new Vector3(54, -15, 1),
            } },
            // 삽: 양손으로 오른쪽 위에서 왼쪽 아래로. 자루가 손 아래로도 길어 밀어 쥐지 않는다.
            new AttackAct { move = AttackMove.Sweep, clip = "HumanM@Attack2H01", from = .30f, hit = .575f, to = 1.14f, seconds = .78f, hitAt = .45f, left = -.26f, moving = AttackMove.SlashIn, turn = new[]
            {
                new Vector3(3, 25, -5), new Vector3(-2, 29, -8), new Vector3(2, 30, -11), new Vector3(20, 24, -5), new Vector3(37, -12, -3),
                new Vector3(43, -25, -1), new Vector3(46, -34, 0), new Vector3(46, -39, 0), new Vector3(46, -40, 0),
                new Vector3(44, -39, 0), new Vector3(41, -38, 0), new Vector3(38, -35, 0), new Vector3(35, -31, 0),
            } },
        };

        // 두 손으로 크게 휘두르는 클립은 몸통을 80~95° 비틀고 손이 몸 뒤로 40~70cm 나가서, 달리는 다리 위에 얹으면 몸이 꺾여 보인다.
        // 그래서 움직일 때는 어깨 옆에서 바로 내려베는 한 손 동작을 쓰고(12-23 사용자), 그때 가슴은 옆·뒤로 이만큼만 기운다(도).
        const float MovingSway = 15;
        // 그때 가슴이 좌우로 도는 정도(클립의 비율).
        const float MovingTwist = .85f;

        static int MovingIndex(int act) => AttackActs[act].moving == AttackMove.None ? act : AttackIndex(AttackActs[act].moving);

        AnimationMixerPlayable attackArms, attackBody;
        // 같은 동작을 이어서 할 때도 끝 자세와 첫 자세를 겹칠 수 있게 동작마다 클립을 둘씩 둔다.
        readonly AnimationClipPlayable[] attackClips = new AnimationClipPlayable[AttackActs.Length * 2], attackBodyClips = new AnimationClipPlayable[AttackActs.Length * 2];
        AttackMove attackWant;
        int attackSerial, attackStarted = int.MinValue, attackSlot = -1, attackBefore = -1;
        float attackPhase = -1, attackBlend, attackCross, attackStill;
        Quaternion attackTurnBefore = Quaternion.identity, attackUprightBefore = Quaternion.identity;

        /// <summary>손에 든 것으로 하는 공격 동작. 돌칼은 swings(휘두른 횟수)가 짝수면 첫 번째, 홀수면 두 번째 베기.</summary>
        public static AttackMove MoveFor(ResourceType held, int swings) =>
            held == ResourceType.Spear ? AttackMove.Stab
            : ResourceTypeNames.IsKnife(held) ? (swings & 1) == 0 ? AttackMove.SlashIn : AttackMove.SlashOut
            : ResourceTypeNames.IsAxe(held) ? AttackMove.Cleave
            : held == ResourceType.StonePickaxe ? AttackMove.Smash
            : held == ResourceType.Shovel ? AttackMove.Sweep : AttackMove.None;

        /// <summary>한 번 휘두르는 시간(초).</summary>
        public static float AttackSeconds(AttackMove move) => AttackIndex(move) is var i && i >= 0 ? AttackActs[i].seconds : .6f;

        /// <summary>무기가 닿는 순간(휘두르는 시간의 비율).</summary>
        public static float AttackHitAt(AttackMove move) => AttackIndex(move) is var i && i >= 0 ? AttackActs[i].hitAt : .45f;

        /// <summary>공격 동작이 팔을 덮은 정도(0~1).</summary>
        public float AttackWeight => Mathf.SmoothStep(0, 1, attackBlend);

        /// <summary>지금(또는 빠지는 중인) 공격 동작.</summary>
        public AttackMove AttackShown => attackSlot >= 0 ? AttackActs[attackSlot / 2].move : AttackMove.None;

        /// <summary>팔만 덮은 정도(0~1). 서서 온몸으로 휘두르면 0이고, 그때는 몸통·머리도 클립이 움직인다.</summary>
        public float AttackArmsOnly => AttackWeight * (1 - Mathf.SmoothStep(0, 1, attackStill));

        /// <summary>똑바로 선 자세에서 가슴을 돌릴 회전(몸 방향 기준). 팔만 덮을 때 쓴다.</summary>
        public Quaternion AttackTurn { get; private set; } = Quaternion.identity;

        /// <summary>온몸으로 휘두를 때 클립의 가슴에 더해, 지나치게 기운 몸을 세우는 회전(몸 방향 기준).</summary>
        public Quaternion AttackUpright { get; private set; } = Quaternion.identity;

        /// <summary>두 손으로 쥔 정도(0~1). 움직이며 한 손으로 휘두르는 몫은 뺀다.</summary>
        public float AttackBothHands => AttackShown is AttackMove.None or AttackMove.SlashIn or AttackMove.SlashOut ? 0
            : AttackActs[attackSlot / 2].moving == AttackMove.None ? AttackWeight : AttackWeight - AttackArmsOnly;

        /// <summary>움직이며 휘두를 때 작게 휘두르는 무기인지(창 말고 모두). Archer가 오른팔을 덜 벌리게 한다.</summary>
        public bool AttackSmall => attackSlot >= 0 && AttackActs[attackSlot / 2].moving != AttackMove.None;

        /// <summary>두 손으로 휘두르는 동안 도구 손잡이를 아래로 미는 거리(m).</summary>
        public float ToolSlide => attackSlot >= 0 ? AttackActs[attackSlot / 2].slide * AttackBothHands : Tilling ? TillSlide : 0;

        /// <summary>왼손이 쥐는 곳(오른손에서 도구 머리 쪽으로, m). 0이면 왼손은 클립 그대로.</summary>
        public float LeftHold => attackSlot >= 0 ? AttackActs[attackSlot / 2].left : 0;

        /// <summary>도구(창 말고)를 휘두르거나 그 도구로 캐고 깨는 중, 또는 배낭에 넣고 꺼내는 중. 손에 든 도구 모델이 손을 그대로 따라가게 한다.</summary>
        public bool SwingingTool => attackBlend > 0 && AttackShown != AttackMove.Stab || current == Activity.Mine || current == Activity.Crack || swapWeight > 0 || Tilling;

        /// <summary>곡괭이질 자세가 덮은 정도(0~1). Archer가 왼손을 자루에 붙이고 두 팔이 머리를 피하게 한다.</summary>
        public float MineWeight => current == Activity.Mine ? Mathf.SmoothStep(0, 1, actWeight) : 0;

        /// <summary>다음 Tick의 공격. serial이 바뀌면 새로 휘두르고, phase는 진행도(0→1), 휘두르지 않으면 음수.</summary>
        public void Attack(int serial, AttackMove move, float phase)
        {
            attackSerial = serial;
            attackWant = move;
            attackPhase = phase;
        }

        static int AttackIndex(AttackMove move)
        {
            for (int i = 0; i < AttackActs.Length; i++) if (AttackActs[i].move == move) return i;
            return -1;
        }

        void ConnectAttack()
        {
            for (int i = 0; i < AttackActs.Length; i++)
                if (!library.ContainsKey(AttackActs[i].clip)) Debug.LogWarning("SurvivorMotion: 클립 '" + AttackActs[i].clip + "'이(가) 없어 이 공격 동작은 빠집니다.");
            attackArms = ConnectAttackLayer(AttackLayer, attackClips, false);
            attackBody = ConnectAttackLayer(AttackBodyLayer, attackBodyClips, true);
        }

        AnimationMixerPlayable ConnectAttackLayer(int layer, AnimationClipPlayable[] clips, bool wholeBody)
        {
            var mixer = AnimationMixerPlayable.Create(graph, clips.Length);
            for (int i = 0; i < clips.Length; i++)
            {
                if (!library.TryGetValue(AttackActs[wholeBody ? i / 2 : MovingIndex(i / 2)].clip, out var clip)) continue;
                clips[i] = LayerClip(clip);
                graph.Connect(clips[i], 0, mixer, i);
            }
            graph.Connect(mixer, 0, layers, layer);
            // 손가락은 Archer가 주먹으로 쥐어 주므로 뺀다.
            var mask = new AvatarMask();
            for (var part = (AvatarMaskBodyPart)0; part < AvatarMaskBodyPart.LastBodyPart; part++) mask.SetHumanoidBodyPartActive(part, wholeBody);
            // 움직일 때 왼팔은 걷기·달리기 그대로 둔다. 한 손 공격 클립은 균형을 잡느라 왼팔을 휘두르는 팔보다 더 크게 벌린다(12-23 사용자).
            // 창은 Archer가 왼손을 자루에 붙이므로 여기서 덮지 않아도 된다.
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, wholeBody);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, false);
            mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, false);
            layers.SetLayerMaskFromAvatarMask((uint)layer, mask);
            layers.SetInputWeight(layer, 0);
            return mixer;
        }

        // standing: 땅에 서 있고 다른 온몸 동작이 없다.
        void TickAttack(float dt, bool standing)
        {
            int want = attackPhase >= 0 ? AttackIndex(attackWant) : -1;
            if (want >= 0 && !attackClips[want * 2].IsValid()) want = -1;
            if (want >= 0 && attackSerial != attackStarted)
            {
                attackStarted = attackSerial;
                attackBefore = attackBlend > 0 ? attackSlot : -1;
                attackCross = attackBefore >= 0 ? 0 : 1;
                attackTurnBefore = AttackTurn;
                attackUprightBefore = AttackUpright;
                attackSlot = attackSlot == want * 2 ? want * 2 + 1 : want * 2;
            }
            if (attackSlot < 0) return;
            attackBlend = Mathf.MoveTowards(attackBlend, want >= 0 ? 1 : 0, dt / (want >= 0 ? AttackIn : AttackOut));
            attackCross = Mathf.MoveTowards(attackCross, 1, dt / AttackCross);
            attackStill = Mathf.MoveTowards(attackStill, standing ? 1 : 0, dt / AttackStand);
            for (int i = 0; i < attackClips.Length; i++)
            {
                float weight = i == attackSlot ? attackCross : i == attackBefore ? 1 - attackCross : 0;
                attackArms.SetInputWeight(i, weight);
                attackBody.SetInputWeight(i, weight);
            }
            if (want >= 0)
            {
                var act = AttackActs[want];
                float time = AttackTime(act, Mathf.Clamp01(attackPhase));
                attackBodyClips[attackSlot].SetTime(time);
                float at = TurnAt(act, time, out var a, out var b);
                AttackUpright = Quaternion.Slerp(attackUprightBefore, Quaternion.Slerp(Upright(a, act.sway), Upright(b, act.sway), at), attackCross);
                // 움직일 때의 팔과 가슴.
                bool small = act.moving != AttackMove.None;
                float sway = small ? MovingSway : act.sway, hitAt = act.hitAt;
                act = AttackActs[MovingIndex(want)];
                act.hitAt = hitAt;
                time = AttackTime(act, Mathf.Clamp01(attackPhase));
                attackClips[attackSlot].SetTime(time);
                at = TurnAt(act, time, out a, out b);
                if (small)
                {
                    a.y *= MovingTwist;
                    b.y *= MovingTwist;
                }
                AttackTurn = Quaternion.Slerp(attackTurnBefore, Quaternion.Slerp(Turn(a, sway), Turn(b, sway), at), attackCross);
            }
            layers.SetInputWeight(AttackLayer, AttackWeight);
            layers.SetInputWeight(AttackBodyLayer, AttackWeight - AttackArmsOnly);
            if (want < 0 && attackBlend <= 0)
            {
                attackSlot = attackBefore = -1;
                attackStill = 0;
            }
        }

        // ---- 공격하며 움직이는 다리(12-29 사용자: 좌우로 움직이며 공격하면 미끄러져 보임)
        // 몸은 카메라 쪽을 보므로 다리는 앞·뒤·옆 클립 중 하나를 골라 틀고, 남는 각도(대각선)는 골반을 가는 쪽으로 돌려 메운다.
        // 앞 클립과 옆 클립을 섞으면 두 클립의 발 박자가 달라 발이 땅을 문지르기 때문이다.

        // 옆·뒤로 조깅하는 클립(1.3~1.8m/s)을 이 배수까지 빨리 틀어 걷는 빠르기(2.6m/s)에 맞춘다.
        const float AttackSideCadence = 1.8f;
        /// <summary>몸 앞에서 이 각도(도) 안으로 가면 앞으로 달리는 클립을 쓴다. 그보다 옆·뒤는 달리기 속도를 낼 클립이 없다.</summary>
        public const float AttackFrontArc = 67;
        // 대각선(45°)은 앞·뒤 클립이 맡고, 옆 클립은 이보다 옆으로 갈 때만 쓴다. 경계에서 오락가락하지 않게 들고 나는 각도를 다르게 둔다.
        const float AttackSideKeep = 37, AttackFrontEnter = 60;
        // 골반이 가는 쪽으로 도는 빠르기.
        const float LegTurnSharpness = 15;

        // 공격 중에 쓰는 다리 클립의 방향(0 앞, ±90 옆, 180 뒤). 공격하지 않으면 NaN.
        float legWay = float.NaN;
        float legTurn, legTurnWant, attackLegs;
        Transform legHips;
        Transform[] legSpine;

        // 가는 방향(몸 기준)을 다리 클립의 방향으로 바꾼다. 남는 각도는 TurnLegs가 골반을 돌려 메운다.
        Vector2 AttackHeading(Vector2 to)
        {
            if (attackPhase < 0)
            {
                legWay = float.NaN;
                legTurnWant = 0;
                return to;
            }
            float angle = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg, across = Mathf.Abs(angle);
            bool side = Mathf.Abs(legWay) == 90;
            if (float.IsNaN(legWay) || Mathf.Abs(Mathf.DeltaAngle(legWay, angle)) > (side ? AttackSideKeep : AttackFrontArc))
                legWay = across <= AttackFrontEnter ? 0 : across >= 180 - AttackFrontEnter ? 180 : 90 * Mathf.Sign(angle);
            legTurnWant = Mathf.DeltaAngle(legWay, angle);
            return new Vector2(Mathf.Sin(legWay * Mathf.Deg2Rad), Mathf.Cos(legWay * Mathf.Deg2Rad));
        }

        // 골반과 다리만 돌리고, 등뼈에서 나눠 되돌려 가슴·머리·팔은 그대로 둔다.
        void TurnLegs(float dt, float moving, bool frozen)
        {
            if (!frozen) legTurn = Mathf.Lerp(legTurn, moving > 0 ? legTurnWant : 0, 1 - Mathf.Exp(-LegTurnSharpness * dt));
            float turn = legTurn * moving;
            if (Mathf.Abs(turn) < .1f || !animator.isHuman) return;
            if (legHips == null)
            {
                legHips = animator.GetBoneTransform(HumanBodyBones.Hips);
                var found = new System.Collections.Generic.List<Transform>();
                foreach (var bone in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
                    if (animator.GetBoneTransform(bone) is Transform t && t) found.Add(t);
                legSpine = found.ToArray();
            }
            if (legHips == null || legSpine.Length == 0) return;
            var up = animator.transform.up;
            legHips.rotation = Quaternion.AngleAxis(turn, up) * legHips.rotation;
            var back = Quaternion.AngleAxis(-turn / legSpine.Length, up);
            foreach (var bone in legSpine) bone.rotation = back * bone.rotation;
        }

        // 클립의 time초에 해당하는 turn 두 칸과 그 사이 비율.
        static float TurnAt(AttackAct act, float time, out Vector3 a, out Vector3 b)
        {
            float at = Mathf.InverseLerp(act.from, act.to, time) * (act.turn.Length - 1);
            int k = Mathf.Min((int)at, act.turn.Length - 2);
            a = act.turn[k];
            b = act.turn[k + 1];
            return at - k;
        }

        // 곡괭이처럼 무릎을 굽혀 깊이 숙이는 클립은, 달리는 다리 위에서 허리가 접혀 보이지 않게 여기까지만 숙인다.
        const float MaxLean = 48, MaxTilt = 40;

        static Quaternion Turn(Vector3 turn, float sway) => sway > 0 ? Upright(turn, sway) * Quaternion.Euler(turn)
            : Quaternion.Euler(Mathf.Min(turn.x, MaxLean), turn.y, Mathf.Clamp(turn.z, -MaxTilt, MaxTilt));

        // turn만큼 돌아간 가슴을 옆·뒤로 sway도까지만 기울게 세우는 회전. 앞으로 숙이는 것과 좌우로 도는 것은 그대로 둔다.
        static Quaternion Upright(Vector3 turn, float sway)
        {
            if (sway <= 0) return Quaternion.identity;
            var up = Quaternion.Euler(turn) * Vector3.up;
            float side = Mathf.Clamp(Mathf.Atan2(up.x, up.y) * Mathf.Rad2Deg, -sway, sway);
            float ahead = Mathf.Clamp(Mathf.Atan2(up.z, up.y) * Mathf.Rad2Deg, -sway, MaxLean);
            return Quaternion.FromToRotation(up, new Vector3(Mathf.Tan(side * Mathf.Deg2Rad), 1, Mathf.Tan(ahead * Mathf.Deg2Rad)));
        }

        // 천천히 젖혔다가 점점 빨라져 가장 빠를 때 맞고, 맞은 뒤에는 느려지며 자세를 거둔다.
        static float AttackTime(AttackAct act, float phase)
        {
            if (phase < act.hitAt)
            {
                float p = phase / act.hitAt;
                return Mathf.Lerp(act.from, act.hit, p * p);
            }
            float left = 1 - (phase - act.hitAt) / (1 - act.hitAt);
            return Mathf.Lerp(act.hit, act.to, 1 - left * Mathf.Sqrt(left));
        }
    }
}
