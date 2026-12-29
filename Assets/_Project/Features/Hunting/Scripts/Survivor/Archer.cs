using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // The survivor's bow: its model, the draw and reload timing, and the body pose laid over the animation clips.
    public sealed class Archer
    {
        // Seconds to raise and lower the bow, and to fetch the next arrow.
        const float RaiseSeconds = .45f, LowerSeconds = .35f, ReloadSeconds = .8f;
        // Draw per second at the start and at the end. The string gets heavier, so the draw slows down: about 1 second in all.
        const float LightDraw = 2.2f, HeavyDraw = .35f;
        // A shot needs at least this much draw. Holding a full draw for SteadySeconds steadies the aim.
        const float MinDraw = .4f, SteadySeconds = 1;
        // Largest error of a shot, in degrees: half drawn, just fully drawn, fully steadied, and added while walking.
        const float LooseSpread = 4.5f, FullSpread = 2, SteadySpread = .9f, WalkSpread = 1.5f;

        // Bow space: +z points at the target, +y runs up the upper limb, and the arrow passes through the origin.
        // The handle is beside and below it, so the arrow lies on top of the hand and passes the wood on the left.
        static readonly Vector3 Grip = new Vector3(.026f, -.090f, 0);
        // The fingers of the draw hand pull the string this far below the arrow, over this much of the string.
        const float HookBelow = .064f, HookSpan = .115f;
        const float LimbLength = .58f, Brace = .16f, DrawLength = .51f;
        public const float ArrowLength = .63f;
        // Where the fully drawn string ends up, from the head joint and turned to the target: the arrow beside the mouth, the hand below it.
        static readonly Vector3 Anchor = new Vector3(.13f, -.053f, .105f);
        // Distance from the anchor to the grip before drawing. The bow arm pushes out to DrawLength during the draw.
        const float NearGrip = .42f;
        // The draw hand comes in from the side by this many degrees, which keeps the wrist straight.
        const float HookYaw = 10;

        // How far the chest turns side-on, before drawing and fully drawn. The hips and feet take part of it, less while walking.
        const float OpenTwist = 40, FullTwist = 70, HipTurn = 38, WalkingHipTurn = 10;
        const float ShoulderHeight = 1.35f;
        // Collarbones, in degrees: the bow shoulder reaches forward, the draw shoulder pulls back as the string does.
        const float BowCollar = 14, DrawCollar = 10, CollarLift = 6, PickCollar = 12, PickDrop = 24;
        // How far the elbows swing away from the body while the bow is raised or lowered, in degrees.
        const float RaiseSwing = 14;

        // Where a hand holds something, measured from the wrist: along the hand and into the palm.
        const float FistReach = .095f, FistDepth = .035f, HookReach = .160f, HookDepth = .030f;
        // Ears are held by the fingers, a little further out than something in the middle of the fist.
        const float PinchReach = .152f, PinchDepth = .030f;
        // Finger bend at each of the three joints, for a fist and for fingers hooked around the string.
        static readonly float[] Fist = { 42, 42, 42 }, Hook = { 4, 58, 52 };
        // Upper body while kneeling, in degrees: bent forward, right shoulder turned forward and lowered, and head down.
        const float KneelBend = 58, KneelTurn = 30, KneelRoll = 26, KneelLook = 36;
        // Where the bow hand goes while kneeling: out to the left, with the bow pointing forward (right, up, forward).
        static readonly Vector3 KneelBow = new Vector3(-.50f, .50f, .16f);
        // On the back (user's choice A, 2026-12-02): the bow lies flat against the back, wood and string both touching it,
        // slanting from the right hip (lower tip) up to above the left shoulder (upper tip, BackLimb). The wood bows out
        // toward the left hip (BackBulge, the bow's forward axis) and the string runs on the right-shoulder side.
        // All in right, up, forward from the survivor at rest; fastened to UpperChest. The closest part of the bow stays
        // about 1.5cm off the body.
        static readonly Vector3 BackGrip = new Vector3(0, 1.10f, -.195f), BackLimb = new Vector3(-.55f, 1, 0),
            BackBulge = new Vector3(-1, -.55f, 0);
        // 배낭을 메면(12-23) 배낭 뒷면에 건다. 기준 자세에서 발밑을 원점으로 잰 활 한가운데와 회전(요청서 3장).
        // 활은 위 끝이 오른쪽으로 기울고, 나무가 왼쪽 위로 불룩하다. 손에서 등으로 갈 때 활의 위아래가 뒤집혀 있으므로
        // 그대로 걸리게 뒤집어 건다(위아래 모양이 거의 같다).
        static readonly Vector3 PackPoint = new Vector3(0, 1.140f, -.394f);
        static readonly Quaternion PackTurn = Quaternion.Euler(1, 0, -36) * Quaternion.LookRotation(Vector3.left, Vector3.down);
        // 넣고 꺼낼 때(12-23) 활을 놓는 순간 손목이 가는 곳(배낭 덮개 바로 뒤)과, 활이 배낭을 뚫지 않게 뒤로 돌아가는 거리(m).
        static readonly Vector3 PackHand = new Vector3(-.03f, 1.50f, -.33f);
        const float PackSwing = .12f;
        // 손이 배낭으로 가기 시작하는 때, 활이 손을 떠나는 때, 배낭에 걸리는 때, 손이 평소 동작으로 돌아오는 때(초).
        const float PackLeave = .26f, PackRelease = .42f, PackLaid = .60f, PackBack = .70f;
        // Putting the bow away or taking it out: how long it takes.
        const float SwitchSeconds = 1.14f;
        // Putting the bow away, in the user's keyed poses (2026-12-02). Each row: time in seconds, then the
        // left arm's turns from the clip pose in degrees: upper arm forward, forearm forward from the upper arm, hand forward
        // from the forearm (all about the survivor's right, so "down" turns toward "forward"), and the forearm turned toward
        // the survivor's right, and the neck (with the head) bent forward. 1 hand forward and up, 2 level, 3 overhead, 4 over the shoulder with the forearm behind the
        // head; then the empty hand comes back the same way (3, 2, 1) and down to the clip pose (user, 12:19: .18s longer,
        // poses 3 and 1 added on the way back). The bow stays fast in the fist until StowRelease, then is laid on the back
        // by StowLaid. 2026-12-02 14:16: pose 5-1 (forearm 20 more) between 5 and 5 again, where the hand lets go; the neck
        // bends 10 forward from 4 to 5 and back from 6 to 7. Taking it out plays the same rows backwards. The arm passes through the poses without stopping at each
        // one (see StowCurve); the way up and the laying down were given more of the time (2026-12-02, the bow spun too fast).
        static readonly float[,] StowKeys =
        {
            { 0, 0, 0, 0, 0, 0 },
            { .10f, 45, 20, 20, 0, 0 },
            { .20f, 85, 20, 20, 0, 0 },
            { .30f, 130, 20, 20, 0, 0 },
            { .40f, 175, 65, 20, 30, 10 },
            { .48f, 175, 85, 20, 30, 10 },
            { .56f, 175, 65, 20, 30, 10 },
            { .68f, 130, 20, 20, 0, 10 },
            { .78f, 85, 20, 20, 0, 0 },
            { .88f, 45, 20, 20, 0, 0 },
            { SwitchSeconds, 0, 0, 0, 0, 0 },
        };
        // Seconds into the switch: the bow, still in the hand, starts turning to its place on the back (StowRelease), and
        // lies there when the hand lets go at pose 5-1 (StowLaid).
        const float StowRelease = .36f, StowLaid = .48f;
        // Where the bow sits in the hand when not aiming: along the hand from the wrist, in the middle of the curled fingers
        // (2026-12-02, 4.5cm further than FistReach, which aiming keeps).
        const float HeldReach = .14f;
        // The bow held but not aimed is turned this many degrees about its length (local up) at the grip, so the string,
        // 12cm behind the grip, passes between the hand and the leg instead of through the wrist (user, 2026-12-02 14:25).
        // Aiming and carrying blend from here to their own turns as before.
        const float HeldSpin = -35;
        // Running with the bow in hand (user's concept 9, 2026-12-01): the left arm hangs straight, a little forward, the
        // hand on the grip; the bow stands across the front of the body, limbs left-right with the left tip a little higher,
        // string above. The right forearm crosses the belly and the hand holds the string a fist to the right of the grip.
        // 9b (2026-12-01): both arms raised about 20 degrees seen from the side, the string tucked between the left arm and
        // the body, and the right elbow pushed out away from the armpit.
        // 9c: the right hand holds the string 3cm further out and the elbow points straight out, so seen from the front the
        // right upper arm opens about 10 degrees from the armpit.
        // 9e: the left wrist bends up only CarryWristBend degrees from the forearm, with no sideways roll (back of the hand up),
        // the fingers and the thumb wrap the grip tight (CarryFingerBend), and the string lies further back so it clears the forearm.
        // Directions are in the player's space (x right, y up, z forward).
        static readonly Vector3 CarryArm = new Vector3(-.07f, -.72f, .69f);
        const float CarryArmReach = .40f;
        const float CarryWristBend = 15;
        // The left fist around the grip (user 2026-12-02): each finger joint is set to this angle from the bone before it,
        // in the fingers' own curl plane (knuckle, middle, tip), and the thumb's tip joint to CarryThumbBend. The thumb's
        // root joint stays as the clip has it.
        static readonly float[] CarryFingerBend = { 45, 90, 45 };
        const float CarryThumbBend = 45;
        // The grip in that fist, from the wrist: along the hand and toward the palm (the middle of the ring the fingers make).
        const float CarryGripReach = .132f, CarryGripDepth = .041f;
        static readonly Vector3 CarryPalm = new Vector3(0, -1, 0), CarryBowElbow = new Vector3(-.7f, 0, -.4f);
        static readonly Vector3 CarryLimb = new Vector3(-.97f, .24f, 0), CarryString = new Vector3(.071f, .284f, -.956f);
        const float CarryHold = .13f;
        static readonly Vector3 CarryFingers = new Vector3(-1, 0, .15f), CarryStringPalm = new Vector3(0, -1, -.3f);
        static readonly Vector3 CarryStringElbow = new Vector3(1, -.3f, 0);
        const float CarryRate = 4;

        readonly Transform player, hips, neck, head, bow, nocked, upperChest;
        readonly Transform[] spine;
        readonly Arm left, right;
        readonly List<Transform> posed = new List<Transform>();
        readonly List<Quaternion> rest = new List<Quaternion>();
        readonly Mesh bowMesh = new Mesh { name = "Bow" };
        readonly Mesh arrowMesh;
        readonly Material paint;
        readonly Legs legs;
        float reload, steady, walk, kneel, grab, carry, shownDraw = -1;
        // The bow on the back: the grip in UpperChest space and the bow's turn relative to that bone.
        Vector3 backGrip;
        Quaternion backTurn;
        // 배낭이 없으면(모델을 못 찾음) 예전처럼 등에 멘다.
        readonly SurvivorPack pack;
        // 당기지 않은 활 모양의 한가운데(활 기준).
        readonly Vector3 bowCenter;
        // Putting away / taking out: 0 to 1 while it happens, and which way. Running with the bow: how far into that pose.
        float switching = -1, running;
        // How far this frame's pose is the running carry, for closing the left fist after the clip's finger curl.
        float carried;
        bool toBack;
        // How far the body has opened up. It rises with the draw but eases back after a shot, while the string snaps.
        float open;
        Vector3 grabPoint;

        public float Aim { get; private set; }
        // The bow is on the back (from halfway through putting it away until halfway through taking it out).
        public bool Stowed { get; private set; }
        public bool Switching => switching >= 0;
        // In hand and not being put away: it can be raised to aim.
        public bool Armed => !Stowed && !Switching;
        public bool Stowing => Switching && toBack;
        public float Draw { get; private set; }
        public bool Ready => reload <= 0 && Draw >= MinDraw;
        public bool Steady => Draw >= 1 && steady >= 1 && walk <= 0;
        public float Spread => Mathf.Lerp(Mathf.Lerp(LooseSpread, FullSpread, Mathf.InverseLerp(MinDraw, 1, Draw)), SteadySpread, steady)
            + WalkSpread * walk;
        public Vector3 Shoulders => player.position + Vector3.up * ShoulderHeight;

        sealed class Arm
        {
            // twist is a helper bone that turns half as far as the upper arm, so the shoulder keeps its shape.
            // 새 모델(Mixamo 뼈대)에는 이 보조 뼈가 없어서 null일 수 있다.
            public Transform collar, upper, twist, lower, hand;
            public readonly List<Transform> fingers = new List<Transform>(), thumb = new List<Transform>();
            // The hand frame's x axis points out of the left palm and into the right one.
            public float palm;
            // 손 뼈의 축은 모델마다 다르다. 이 보정을 곱한 "손 틀"은 y가 손가락 쪽, x가 위 palm 규칙을 따른다.
            // 손가락 뿌리 위치로 한 번 재서 정하므로 손 뼈 축이 어떻게 생겼든 같은 자세가 나온다.
            public Quaternion handFix = Quaternion.identity;
            // 아래팔 비틀림을 손과 견줄 때 쓰는 보정(처음 자세에서 아래팔 틀 = 손 틀).
            public Quaternion lowerFix = Quaternion.identity;
            public Quaternion Frame => hand.rotation * handFix;
            public Vector3 Up => Frame * Vector3.up;
            public Vector3 Right => Frame * Vector3.right;
            public Vector3 Forward => Frame * Vector3.forward;
            // Rest frames that line each bone up with its direction and the elbow's hinge, and the upper arm's rest rotation.
            public Quaternion upperFrame, lowerFrame, upperRest;
            // The planes the fingers and the thumb curl in at rest, in the hand's and the thumb root's space.
            public Vector3 fingerAxis, thumbAxis;
        }

        public Archer(Transform player, Material paint)
        {
            this.player = player;
            this.paint = paint;
            // 휴머노이드 이름으로 찾는다(새 모델은 Mixamo 이름이라 Animator의 휴머노이드 매핑으로 찾음). SurvivorBody 참고.
            Transform Bone(string name) => SurvivorBody.RequiredBone(player, name);
            Arm Limb(string side, float palm)
            {
                var arm = new Arm
                {
                    collar = Bone(side + "Shoulder"), upper = Bone(side + "UpperArm"), twist = SurvivorBody.Bone(player, side + "UpperArmTwist"),
                    lower = Bone(side + "LowerArm"), hand = Bone(side + "Hand"), palm = palm
                };
                foreach (var t in arm.hand.GetComponentsInChildren<Transform>())
                    if (t != arm.hand) (t.name.Contains("Thumb") ? arm.thumb : arm.fingers).Add(t);
                arm.handFix = HandFix(arm, side);
                arm.lowerFix = Quaternion.Inverse(arm.lower.rotation) * arm.Frame;
                // 손가락이 굽는 축. 기본 자세에서 손가락이 곧게 펴져 있으면 두 마디로 잴 수 없으므로 손 틀로 정한다.
                var curl = Vector3.Cross(arm.Up, arm.Right * arm.palm);
                var fingerCurl = arm.fingers.Count > 1 ? Vector3.Cross(arm.fingers[0].up, arm.fingers[1].up) : Vector3.zero;
                // 마디가 살짝 뒤로 젖혀져 있으면 축이 거꾸로 나오므로, 손바닥 쪽으로 굽는 방향에 맞춘다.
                if (Vector3.Dot(fingerCurl, curl) < 0) fingerCurl = -fingerCurl;
                arm.fingerAxis = Quaternion.Inverse(arm.hand.rotation) * (fingerCurl.sqrMagnitude > 1e-4f ? fingerCurl : curl).normalized;
                var thumbCurl = arm.thumb.Count > 1 ? Vector3.Cross(arm.thumb[0].up, arm.thumb[1].up) : Vector3.zero;
                if (Vector3.Dot(thumbCurl, curl) < 0) thumbCurl = -thumbCurl;
                if (arm.thumb.Count > 0)
                    arm.thumbAxis = Quaternion.Inverse(arm.thumb[0].rotation) * (thumbCurl.sqrMagnitude > 1e-4f ? thumbCurl : curl).normalized;
                Vector3 first = arm.lower.position - arm.upper.position, second = arm.hand.position - arm.lower.position;
                var hinge = Vector3.Cross(first, second);
                arm.upperFrame = Quaternion.Inverse(arm.upper.rotation) * Quaternion.LookRotation(first, hinge);
                arm.lowerFrame = Quaternion.Inverse(arm.lower.rotation) * Quaternion.LookRotation(second, hinge);
                // The helper has the same rest rotation as the upper arm and is never moved by the clips.
                if (arm.twist != null) arm.upperRest = arm.twist.localRotation;
                posed.Add(arm.collar); posed.Add(arm.upper); posed.Add(arm.lower); posed.Add(arm.hand);
                posed.AddRange(arm.fingers);
                posed.AddRange(arm.thumb);
                return arm;
            }
            hips = Bone("Hips");
            legs = new Legs(player);
            // 등뼈가 둘뿐인 모델은 UpperChest가 없다. 있는 것만 쓰고, 활을 메는 자리는 가장 위 등뼈로 한다.
            var spineBones = new List<Transform> { Bone("Spine") };
            foreach (var name in new[] { "Chest", "UpperChest" })
            {
                var bone = SurvivorBody.Bone(player, name);
                if (bone != null && !spineBones.Contains(bone)) spineBones.Add(bone);
            }
            spine = spineBones.ToArray();
            upperChest = spine[spine.Length - 1];
            chestRest = Quaternion.Inverse(player.rotation) * upperChest.rotation;
            neck = Bone("Neck");
            head = Bone("Head");
            neckRest = Quaternion.Inverse(player.rotation) * neck.rotation;
            headRest = Quaternion.Inverse(player.rotation) * head.rotation;
            left = Limb("Left", 1);
            right = Limb("Right", -1);
            // 오른 주먹에 쥔 막대가 나오는 쪽: 새끼손가락 뿌리 → 검지 뿌리(손 뼈 기준으로 기억해 두고, 클립이 손을 돌리면 같이 돈다).
            Transform Root(string part) => right.fingers.Find(t => t.name.Contains(part));
            Transform indexRoot = Root("Index"), littleRoot = Root("Pinky") ?? Root("Little") ?? Root("Ring");
            var knuckles = indexRoot != null && littleRoot != null ? indexRoot.position - littleRoot.position : Vector3.zero;
            rightGrip = knuckles.sqrMagnitude > 1e-6f ? Quaternion.Inverse(right.hand.rotation) * knuckles.normalized : Vector3.zero;
            posed.AddRange(legs.Bones);
            posed.Add(hips);
            posed.AddRange(spine);
            posed.Add(neck);
            posed.Add(head);
            foreach (var bone in posed) rest.Add(bone.localRotation);

            bow = Build("Bow", bowMesh);
            // Not a child of the hand: the imported skeleton is scaled by 100.
            bow.SetParent(player, false);
            arrowMesh = ArrowShape();
            nocked = BuildArrow("Nocked arrow");
            nocked.SetParent(bow, false);
            nocked.gameObject.SetActive(false);
            ShapeBow();
            HoldBow(Quaternion.identity, 0, HeldReach);
            // The place on the back, taken from the pose at start and kept relative to the chest from then on.
            var onBack = Quaternion.LookRotation(player.TransformDirection(BackBulge), player.TransformDirection(BackLimb));
            backGrip = upperChest.InverseTransformPoint(player.TransformPoint(BackGrip));
            backTurn = Quaternion.Inverse(upperChest.rotation) * onBack;
            pack = SurvivorPack.Of(player);
            bowCenter = bowMesh.bounds.center;
        }

        // 활을 가지고 있지 않으면 등의 활도 보이지 않게 한다(퀵슬롯 방식에서 활을 만들기 전).
        public bool Visible
        {
            set { if (bow.gameObject.activeSelf != value) bow.gameObject.SetActive(value); }
        }

        // 꺼내고 넣는 동작 없이 바로 등에 멘다(시작할 때 활을 들고 있지 않은 경우).
        public void StowNow()
        {
            if (Aim > 0) return;
            Stowed = true;
            toBack = true;
            switching = -1;
        }

        // Puts the bow on the back, or takes it out again. Ignored while it is already moving or while aiming.
        public void Toggle()
        {
            if (Switching || Aim > 0) return;
            toBack = !Stowed;
            switching = 0;
        }

        Transform Build(string name, Mesh mesh)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = paint;
            return part.transform;
        }

        public Transform CreateArrow() => BuildArrow("Arrow");

        private Transform BuildArrow(string name)
        {
            var root = new GameObject(name).transform;
            var visual = ItemHeldModels.CreateVisual(ResourceType.Arrow, root);
            if (visual == null)
            {
                Build("Arrow fallback", arrowMesh).SetParent(root, false);
            }
            else
            {
                // The art is centered on its grip, while the archer positions the arrow from the nock.
                const float modelLength = .705f;
                const float modelTail = .31f;
                float scale = ArrowLength / modelLength;
                visual.localRotation = Quaternion.Euler(90, 0, 0);
                visual.localScale = Vector3.one * scale;
                visual.localPosition = Vector3.forward * (modelTail * scale);
            }
            return root;
        }

        // run is how far the survivor has gone from walking into running (0 to 1).
        public void Tick(float dt, bool aiming, bool walking, float run)
        {
            if (Switching)
            {
                switching += dt / SwitchSeconds;
                // Halfway, the bow changes from the hand to the back or back again.
                if (switching >= .5f) Stowed = toBack;
                if (switching >= 1) switching = -1;
            }
            running = Mathf.MoveTowards(running, Armed && !aiming && Aim <= 0 && run > .5f ? 1 : 0, dt * CarryRate);
            Aim = Mathf.MoveTowards(Aim, aiming && Armed ? 1 : 0, dt / (aiming ? RaiseSeconds : LowerSeconds));
            reload = Mathf.Max(0, reload - dt);
            Draw = aiming && Aim > .8f && reload <= 0
                ? Mathf.Min(1, Draw + dt * Mathf.Lerp(LightDraw, HeavyDraw, Draw))
                : Mathf.MoveTowards(Draw, 0, dt * 6);
            open = Mathf.Max(Draw, Mathf.MoveTowards(open, 0, dt * 3));
            walk = Mathf.MoveTowards(walk, walking ? 1 : 0, dt * 4);
            steady = Draw >= 1 && !walking ? Mathf.Min(1, steady + dt / SteadySeconds) : Mathf.MoveTowards(steady, 0, dt * 4);
        }

        // Where the arrow's nock and tip are right now.
        public void ArrowLine(out Vector3 nock, out Vector3 tip)
        {
            nock = bow.TransformPoint(0, 0, NockZ);
            tip = nock + bow.forward * ArrowLength;
        }

        // The two tips of the bow right now, for checking that it stays clear of trees and rocks.
        public void BowTips(out Vector3 top, out Vector3 bottom)
        {
            top = bow.TransformPoint(LimbPoint(1, 1));
            bottom = bow.TransformPoint(LimbPoint(1, -1));
        }

        public void Release()
        {
            Draw = 0;
            reload = ReloadSeconds;
            steady = 0;
            nocked.gameObject.SetActive(false);
            ShapeBow();
        }

        // Call before the clips are evaluated, so nothing laid over them last frame can build up.
        public void Reset()
        {
            for (int i = 0; i < posed.Count; i++) posed[i].localRotation = rest[i];
        }

        // Where the right hand holds things by the fingers.
        public Vector3 RightFist => right.hand.position + right.Up * PinchReach + right.Right * (right.palm * PinchDepth);

        /// <summary>오른 주먹에 쥔 막대(낚시대)가 엄지·검지 쪽으로 나오는 방향. 손가락 뼈를 못 찾았으면 영벡터.</summary>
        public Vector3 RightGripAxis => right.hand.rotation * rightGrip;
        readonly Vector3 rightGrip;

        // Where the left hand holds a torch.
        public Vector3 LeftFist => left.hand.position + left.Up * PinchReach * .7f + left.Right * (left.palm * PinchDepth);

        // For the next Pose: how far down on one knee, how far the right hand has reached for a point, and how far it has
        // turned from picking something up off the ground to carrying it.
        public void PickUp(float kneeling, float reaching, float carrying, Vector3 point)
        {
            kneel = kneeling;
            grab = reaching;
            carry = carrying;
            grabPoint = point;
        }

        // 수영 중(절반 이상)에는 Pose에서 활을 등에 멘다(손이 물을 젓고 있으므로).
        // 헤엄 동작은 이제 수영 클립(SurvivorMotion)이 하므로, 활을 멜지 정하는 이 값만 알려 준다.
        public void SetSwimming(float weight) => swimBlend = weight;

        // 잠수할 때 헤엄 클립 위에서 골반째 몸을 앞으로 숙인다(도). Reset이 다음 프레임에 되돌린다.
        public void Dive(float degrees)
        {
            if (degrees > 0) hips.rotation = Quaternion.AngleAxis(degrees, player.right) * hips.rotation;
        }

        float swimBlend;

        // drift: 물속에서 Ctrl을 떼고 떠오를 때의 둥둥 뜬 자세(0~1). 몸을 세워 살짝 뒤로 젖히고,
        // 팔을 옆으로 벌려 천천히 물을 젓고(스컬링), 다리는 느슨하게 천천히 찬다.
        public void Swim(float weight, float drive, float phase, float dive, float drift = 0f)
        {
            swimBlend = weight;
            if (weight <= 0f) return;
            float angle = phase * (2f * Mathf.PI);
            Vector3 side = player.right, forward = player.forward, up = Vector3.up;
            float pitch = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(14f, 64f, drive), 106f, dive), -8f, drift);
            hips.rotation = Quaternion.AngleAxis(pitch * weight, side) * hips.rotation;
            // 떠 있을 때는 조금 더 크게 오르내린다.
            float bob = Mathf.Lerp(.025f, .045f, drift) * Mathf.Sin(angle);
            hips.position += up * ((bob - .19f * dive) * weight);
            float neckLift = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(8f, 42f, drive), 6f, dive), -6f, drift);
            neck.rotation = Quaternion.AngleAxis(-neckLift * weight, side) * neck.rotation;
            legs.SwimKick(weight * Mathf.Lerp(1f, .45f, drift), Mathf.Lerp(Mathf.Lerp(drive, 1f, dive), 0f, drift), angle);
            Paddle(left, -1f);
            Paddle(right, 1f);

            void Paddle(Arm arm, float sign)
            {
                // 손을 앞으로 뻗고 양옆으로 물을 당긴 뒤 팔꿈치를 접어 회수한다.
                float reach = .5f + .5f * Mathf.Cos(angle);
                float sweep = .5f + .5f * Mathf.Sin(angle);
                Vector3 outward = side * sign;
                Vector3 upper = outward * (.45f + .6f * sweep) + forward * (drive * (1.5f * reach - .55f))
                    - up * (.32f + .22f * sweep);
                Vector3 forearm = forward * (.5f + reach) + outward * (.85f * sweep - .6f) - up * (.3f * sweep);
                // 머리를 따라 손끝을 모아 뻗고, 물속에서는 발차기로 자세를 이어간다.
                Vector3 glide = forward - up * .28f;
                upper = Vector3.Lerp(upper, glide + outward * .08f, dive);
                forearm = Vector3.Lerp(forearm, glide - outward * .18f, dive);
                // 둥둥 뜬 자세: 위팔은 옆으로 비스듬히 내리고, 아래팔을 앞뒤로 천천히 흔들어 물을 젓는다.
                Vector3 floatUpper = outward * .9f - up * .45f + forward * (.12f * Mathf.Sin(angle));
                Vector3 floatForearm = outward * .55f + forward * (.4f * Mathf.Cos(angle)) - up * .15f;
                upper = Vector3.Lerp(upper, floatUpper, drift);
                forearm = Vector3.Lerp(forearm, floatForearm, drift);
                arm.upper.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(arm.lower.position - arm.upper.position, upper), weight) * arm.upper.rotation;
                arm.lower.rotation = Quaternion.Slerp(Quaternion.identity,
                    Quaternion.FromToRotation(arm.hand.position - arm.lower.position, forearm), weight) * arm.lower.rotation;
            }
        }

        public void ApplyRest(float phase)
        {
            if (phase <= 0f) return;
            float seated = Mathf.SmoothStep(0f, 1f, phase);
            float reclined = Mathf.SmoothStep(0f, 1f, phase - 1f);
            legs.Rest(seated, reclined);
            // 앉을 때 팔을 무릎 앞으로 모으고, 누울 때는 옆구리로 내린다.
            float lap = seated - reclined;
            foreach (var bone in spine)
                bone.rotation = Quaternion.AngleAxis((6f * lap + 3f * reclined) / spine.Length, player.right) * bone.rotation;
            neck.rotation = Quaternion.AngleAxis(8f * reclined, player.right) * neck.rotation;
            RestArm(left, -1f);
            RestArm(right, 1f);

            void RestArm(Arm arm, float sign)
            {
                arm.upper.rotation = Quaternion.AngleAxis(sign * 12f * reclined, player.up)
                    * Quaternion.AngleAxis(-32f * lap, player.right) * arm.upper.rotation;
                arm.lower.rotation = Quaternion.AngleAxis(-38f * lap, player.right) * arm.lower.rotation;
            }
        }

        // Call after the clips are evaluated and the camera has moved.
        public void Pose(Quaternion look, Vector3 target)
        {
            float weight = Mathf.SmoothStep(0, 1, Aim);
            carried = 0;
            javelinWeight = 0;
            LeanTurn = Quaternion.identity;
            if (weight > 0)
            {
                Stand(Mathf.DeltaAngle(0, look.eulerAngles.x), weight);
                float reach = Mathf.Lerp(NearGrip, DrawLength, open);
                var gripAt = Anchor + Vector3.forward * reach;
                var aim = Quaternion.LookRotation(target - (head.position + look * gripAt));
                Vector3 ahead = aim * Vector3.forward, side = aim * Vector3.right, grip = head.position + aim * gripAt;

                // The grip is upright, so the bow hand may turn around it and keep the wrist nearly straight.
                var bowElbow = aim * new Vector3(-1, -.45f, 0);
                var handle = grip + aim * Grip;
                Solve(left, handle - ahead * FistReach - side * FistDepth, bowElbow, out var bowJoint, out var bowWrist, out _);
                var forearm = Vector3.ProjectOnPlane(bowWrist - bowJoint, aim * Vector3.up).normalized;
                var knuckles = Vector3.Slerp(ahead, forearm, .8f);
                var palm = Vector3.Cross(aim * Vector3.up, knuckles);
                Reach(left, handle, knuckles, palm, bowElbow, FistReach, FistDepth, Collar(left, BowCollar, CollarLift), weight);
                HoldBow(aim, weight, Mathf.Lerp(HeldReach, FistReach, weight));

                // After a shot the hand goes down to the hip for the next arrow, around the body, and back up to the string.
                var atString = bow.TransformPoint(0, -HookBelow, NockZ);
                float done = 1 - reload / ReloadSeconds, fetch = 0;
                if (reload > 0)
                {
                    bool down = done < .5f;
                    float t = Mathf.SmoothStep(0, 1, down ? done * 2 : done * 2 - 1);
                    fetch = down ? t : 1 - t;
                    atString = Vector3.Lerp(down ? head.position + aim * (Anchor + Vector3.down * HookBelow) : atString, player.TransformPoint(.30f, .92f, -.05f), fetch)
                        + player.right * (.14f * Mathf.Sin(Mathf.PI * fetch));
                }
                var inwards = aim * Quaternion.Euler(0, -HookYaw, 0) * Vector3.forward;
                var fingers = Vector3.Slerp(inwards, (Vector3.down + player.forward * .3f).normalized, fetch);
                var inward = Vector3.ProjectOnPlane(-side, fingers).normalized;
                // The draw elbow points out to the side at first and swings back as the string is pulled.
                var pull = aim * Vector3.Slerp(new Vector3(1, -.15f, -.2f).normalized, new Vector3(.2f, 0, -1).normalized, open);
                var elbow = Vector3.Slerp(pull, (player.right * .6f - player.forward).normalized, fetch);
                Reach(right, atString, fingers, inward, elbow, HookReach, HookDepth,
                    Collar(right, -DrawCollar * open * (1 - fetch), CollarLift * (1 - fetch)), weight);
            }
            else
            {
                if (kneel > 0) Kneel();
                if (grab > 0)
                {
                    // The fist points down to the ground and turns level for carrying, so the ears run straight down through it.
                    var fingers = Vector3.Slerp((Vector3.down + player.forward * .45f).normalized, player.forward, carry);
                    var inward = Vector3.ProjectOnPlane(-player.right, fingers).normalized;
                    var elbow = player.right - player.forward * Mathf.Lerp(.2f, 1, carry);
                    Reach(right, grabPoint, fingers, inward, elbow, PinchReach, PinchDepth, Collar(right, PickCollar, -PickDrop * kneel), grab);
                }
                // 줍는 중에는 창을 들지 않는다(IslandField가 조준을 막음).
                javelinWeight = Mathf.SmoothStep(0, 1, javelinRaise) * (1 - Mathf.Max(grab, kneel));
                if (javelinWeight > 0) JavelinPose(javelinWeight);
                else if (attack > 0) AttackPose();
                else if (mining > 0) MinePose();
                // 팔 자세까지 정한 뒤 상체를 통째로 돌려서, 두 손과 도구의 간격이 그대로 유지되게 한다.
                LeanTurn = javelinWeight > 0 || grab > 0 || kneel > 0 ? Quaternion.identity : TurnOf(lean);
                if (LeanTurn != Quaternion.identity) LeanPose();
                float hand = Mathf.Max(grab, kneel);
                if (swimBlend > .5f) OnBack();
                else if (Switching) Switch();
                else if (Stowed) OnBack();
                else if (running > 0 && hand < 1) Carry(Mathf.SmoothStep(0, 1, running) * (1 - hand));
                else HoldBow(Quaternion.identity, 0, HeldReach);
            }
            // An empty left hand is only loosely closed.
            Curl(left, Fist, Stowed && !Switching ? Mathf.Lerp(.35f, 1, attack > 0 ? attackBoth : 0) : 1);
            if (carried > 0) GripFist(left, carried);
            if (weight > 0) Curl(right, Hook, weight);
            else if (javelinWeight > 0) Curl(right, Fist, Mathf.Max(grab, javelinWeight));
            else if (attack > 0) Curl(right, Fist, Mathf.Max(grab, Mathf.Max(attack, running > 0 ? Mathf.SmoothStep(0, 1, running) : 0)));
            else if (running > 0 && grab <= 0) Curl(right, Fist, Mathf.SmoothStep(0, 1, running));
            else Curl(right, Fist, grab);
            Soften(left);
            Soften(right);
            ShapeBow();
            // The arrow shows up once the draw hand is at the string.
            bool loaded = Aim > .8f && reload <= 0;
            if (nocked.gameObject.activeSelf != loaded) nocked.gameObject.SetActive(loaded);
            nocked.localPosition = new Vector3(0, 0, NockZ);
        }

        void Kneel()
        {
            Quaternion neckFacing = neck.rotation, headFacing = head.rotation;
            legs.Kneel(kneel);
            Vector3 side = player.right, forward = player.forward;
            foreach (var bone in spine)
                bone.rotation = Quaternion.AngleAxis(KneelBend * kneel / spine.Length, side)
                    * Quaternion.AngleAxis(-KneelTurn * kneel / spine.Length, Vector3.up)
                    * Quaternion.AngleAxis(-KneelRoll * kneel / spine.Length, forward) * bone.rotation;
            var look = Quaternion.AngleAxis(KneelLook * kneel, side);
            neck.rotation = Quaternion.Slerp(neck.rotation, look * neckFacing, .5f);
            head.rotation = look * headFacing;
            Reach(left, player.TransformPoint(KneelBow), Vector3.down, side, -forward - side, FistReach, FistDepth, Quaternion.identity, kneel);
        }

        // ---- 창 던지기 (12-10)
        // 우클릭으로 창을 오른 어깨 위로 젖혀 들고(raise), 좌클릭으로 앞으로 내던진다(swing 0 → 1).
        // 손 자리는 오른 어깨에서 조준 방향 기준(오른쪽, 위, 앞)으로 잰 값: 젖힌 자리 → 앞 위(창이 손을 떠나는 곳) → 앞 아래(따라 나가기).
        // 팔 동작 클립(IP_throw_01)은 돌을 던지는 손이라 창 조준선과 맞지 않아, 활처럼 팔을 직접 놓는다.
        static readonly Vector3 JavelinCocked = new Vector3(.15f, .20f, -.22f), JavelinRelease = new Vector3(.02f, .16f, .48f),
            JavelinFollow = new Vector3(-.14f, -.28f, .36f);
        // 왼손은 겨누는 쪽으로 뻗어 몸의 균형을 잡는다.
        static readonly Vector3 JavelinLeftHand = new Vector3(-.05f, .02f, .46f);
        /// <summary>창이 손을 떠나는 때(swing 비율). IslandField가 이때 창을 날린다.</summary>
        public const float JavelinReleaseAt = .35f;
        // 몸통이 도는 각도(도, +는 오른 어깨가 뒤로): 젖혔을 때, 놓을 때, 따라 나갈 때. 따라 나가며 앞으로 숙이는 각도.
        const float JavelinTwistCocked = 32, JavelinTwistRelease = -8, JavelinTwistFollow = -22, JavelinLean = 14;
        float javelinRaise, javelinSwing = -1, javelinWeight;
        Quaternion javelinAim = Quaternion.identity;

        /// <summary>다음 Pose의 창 자세. raise: 창을 젖혀 든 정도(0~1), swing: 던지는 중이면 0→1 진행도(아니면 음수), aim: 조준 방향.</summary>
        public void Javelin(float raise, float swing, Quaternion aim)
        {
            javelinRaise = Mathf.Clamp01(raise);
            javelinSwing = swing;
            javelinAim = aim;
        }

        /// <summary>오른 주먹 한가운데(창 자루가 지나는 곳).</summary>
        public Vector3 RightGrip => right.hand.position + right.Up * FistReach + right.Right * (right.palm * FistDepth);

        void JavelinPose(float weight)
        {
            // 위아래 조준은 반만 따른다(크게 올려다보거나 내려다볼 때 팔이 꺾이지 않게).
            var euler = javelinAim.eulerAngles;
            var aim = Quaternion.Euler(Mathf.DeltaAngle(0, euler.x) * .5f, euler.y, 0);
            Vector3 side = aim * Vector3.right, up = aim * Vector3.up, ahead = aim * Vector3.forward;
            float s = javelinSwing, toRelease = 0, follow = 0;
            if (s >= 0)
            {
                // 놓기까지는 점점 빠르게, 놓은 뒤에는 점점 느리게.
                toRelease = Mathf.Clamp01(s / JavelinReleaseAt);
                toRelease *= toRelease;
                follow = Mathf.Clamp01((s - JavelinReleaseAt) / (1 - JavelinReleaseAt));
                follow = 1 - (1 - follow) * (1 - follow);
            }
            // 서기 클립(두리번거리기, 지치거나 다쳐서 숙인 자세)이 남아 있으면 고개를 돌린 채 겨누므로 가슴을 먼저 똑바로 세운다.
            var straighten = Quaternion.Slerp(Quaternion.identity, player.rotation * chestRest * Quaternion.Inverse(upperChest.rotation), weight / spine.Length);
            Quaternion neckFacing = Quaternion.Slerp(neck.rotation, aim * neckRest, weight), headFacing = Quaternion.Slerp(head.rotation, aim * headRest, weight);
            foreach (var bone in spine) bone.rotation = straighten * bone.rotation;
            // 몸통: 젖힐 때 오른 어깨를 뒤로, 던지며 앞으로 돌리고 숙인다. 목·머리는 겨누는 쪽을 본다.
            float twist = Mathf.Lerp(Mathf.Lerp(JavelinTwistCocked, JavelinTwistRelease, toRelease), JavelinTwistFollow, follow) * weight;
            float lean = JavelinLean * follow * weight;
            foreach (var bone in spine)
                bone.rotation = Quaternion.AngleAxis(twist / spine.Length, Vector3.up)
                    * Quaternion.AngleAxis(lean / spine.Length, player.right) * bone.rotation;
            neck.rotation = Quaternion.Slerp(neck.rotation, neckFacing, .5f);
            head.rotation = headFacing;

            // 오른손: 젖힌 자리에서 위로 살짝 돌아 앞으로 내던진다.
            var offset = s < 0 ? JavelinCocked
                : s < JavelinReleaseAt ? Vector3.Lerp(JavelinCocked, JavelinRelease, toRelease) + Vector3.up * (.10f * Mathf.Sin(Mathf.PI * toRelease))
                : Vector3.Lerp(JavelinRelease, JavelinFollow, follow);
            var point = right.upper.position + aim * offset;
            // 머리 위로 던지는 손: 엄지가 창 뒤쪽, 새끼손가락이 촉 쪽이다(반대로 쥐면 손목이 안으로 꺾인다).
            // 손바닥: 젖혔을 때는 머리 쪽(살짝 위), 놓을 때는 안쪽 앞, 따라 나갈 때는 아래. 손가락: 위 → 앞 위 → 앞 아래.
            var palm = Vector3.Slerp(Vector3.Slerp((up * .35f - side).normalized, (ahead * .7f - side).normalized, toRelease),
                (-up - side * .3f).normalized, follow).normalized;
            var fingers = Vector3.Slerp(Vector3.Slerp((up + side * .35f).normalized, (up + ahead * .6f).normalized, toRelease),
                (ahead - up * .3f).normalized, follow);
            fingers = Vector3.ProjectOnPlane(fingers, palm).normalized;
            // 팔꿈치: 젖혔을 때는 손 아래 바깥쪽에 두어 아래팔이 곧게 선다.
            var elbow = Vector3.Slerp(Vector3.Slerp(side * .5f + ahead * .2f - up * .6f, side * .6f - up * .6f, toRelease), side * .3f - up, follow);
            Reach(right, point, fingers, palm, elbow, FistReach, FistDepth, Quaternion.identity, weight);

            // 왼손: 겨누는 쪽으로 뻗었다가 던지면 내린다.
            var leftPoint = left.upper.position + aim * JavelinLeftHand - up * (.25f * follow);
            Reach(left, leftPoint, ahead, -up, -side - up * .5f, FistReach, FistDepth, Quaternion.identity, weight * (1 - .6f * follow));
        }

        // ---- 근접 공격 (12-23)
        // 팔은 공격 클립(SurvivorMotion.Attack)이 움직이고, 여기서는 몸통을 돌리고 주먹을 쥐고 창에 왼손을 얹는다.
        // 창 자루에서 왼손이 잡는 곳(오른손에서 촉 쪽으로, m). 팔이 닿지 않으면 ShaftHandMin까지 당겨 잡는다.
        const float ShaftHand = .34f, ShaftHandMin = .12f;
        // 손가락과 자루 사이의 각도(도). 자루를 손바닥에 비스듬히 걸쳐 쥐어야 아래팔이 자루와 나란해도 손목이 덜 꺾인다.
        const float ShaftAngleMin = 50, ShaftAngleMax = 100;
        // 오른팔을 끝까지 뻗으면 팔꿈치가 나올 틈이 없어 손목이 꺾인다. 꺾임이 WristBend(도)를 넘지 않을 만큼만
        // 손을 자루를 따라 뒤로 당긴다(최대 ShaftPull m).
        const float WristBend = 20, ShaftPull = .12f;

        /// <summary>창 자루가 지나는 오른손 자리. 평소에는 손끝, 찌르느라 주먹을 쥐면 주먹 한가운데.</summary>
        public Vector3 SpearGrip => Vector3.Lerp(RightFist, RightGrip, attackMove == SurvivorMotion.AttackMove.Stab ? attack : 0);

        // 자루 위 point를 쥐는 손의 방향. 손가락을 아래팔 쪽에 가장 가깝게 두고, 엄지는 촉 쪽을 본다.
        // 손 방향이 바뀌면 손목 자리와 아래팔도 바뀌므로 몇 번 되풀이해 맞춘다. 돌려주는 값은 손목이 꺾인 각도(도).
        float ShaftGrip(Arm arm, Vector3 point, Vector3 shaft, Vector3 elbow, ref Vector3 fingers, out Vector3 palm)
        {
            var forearm = fingers;
            for (int i = 0; i < 4; i++)
            {
                palm = ShaftPalm(arm, shaft, fingers);
                Solve(arm, point - fingers * FistReach - palm * FistDepth, elbow, out var joint, out var end, out _);
                forearm = (end - joint).normalized;
                var across = Vector3.ProjectOnPlane(forearm, shaft);
                if (across.sqrMagnitude < 1e-4f) break;
                float angle = Mathf.Clamp(Vector3.Angle(forearm, shaft), ShaftAngleMin, ShaftAngleMax) * Mathf.Deg2Rad;
                fingers = shaft * Mathf.Cos(angle) + across.normalized * Mathf.Sin(angle);
            }
            palm = ShaftPalm(arm, shaft, fingers);
            return Vector3.Angle(fingers, forearm);
        }

        Vector3 ShaftPalm(Arm arm, Vector3 shaft, Vector3 fingers) =>
            (arm == right ? Vector3.Cross(fingers, shaft) : Vector3.Cross(shaft, fingers)).normalized;

        // 왼팔이 닿는 가장 먼 자루 자리(오른손에서 m). wrist는 거리 0일 때의 왼 손목 자리.
        float ShaftReach(Vector3 wrist, Vector3 shaft)
        {
            var root = left.upper.position;
            float arm = ((left.lower.position - root).magnitude + (left.hand.position - left.lower.position).magnitude) * .97f;
            var from = wrist - root;
            float along = Vector3.Dot(from, shaft), inside = along * along - from.sqrMagnitude + arm * arm;
            return inside <= 0 ? ShaftHandMin : Mathf.Clamp(-along + Mathf.Sqrt(inside), ShaftHandMin, ShaftHand);
        }
        // 움직이며 휘두를 때 몸통 회전 중 골반이 맡는 몫.
        const float HipShare = .35f;
        // 똑바로 선 처음 자세의 가슴·목·머리 방향(몸 기준).
        readonly Quaternion chestRest, neckRest, headRest;
        float attack, attackArms, attackBoth, leftHold, mining;
        Quaternion attackTurn = Quaternion.identity, attackUpright = Quaternion.identity;
        SurvivorMotion.AttackMove attackMove;
        bool attackSmall;

        /// <summary>다음 Pose에 얹을 공격 자세를 동작에서 읽는다.</summary>
        public void Attack(SurvivorMotion motion)
        {
            mining = motion != null ? motion.MineWeight : 0;
            attack = motion != null ? motion.AttackWeight : 0;
            if (attack <= 0) return;
            attackArms = motion.AttackArmsOnly;
            attackBoth = motion.AttackBothHands;
            leftHold = motion.LeftHold;
            attackMove = motion.AttackShown;
            attackSmall = motion.AttackSmall;
            attackTurn = motion.AttackTurn;
            attackUpright = motion.AttackUpright;
        }

        // ---- 시선 쪽으로 기울이기 (12-23)
        Vector2 lean;

        /// <summary>이번 Pose에서 상체를 시선 쪽으로 돌린 회전(월드 축). 손에 붙지 않은 창을 같이 돌릴 때 쓴다.</summary>
        public Quaternion LeanTurn { get; private set; } = Quaternion.identity;

        /// <summary>다음 Pose에서 상체를 숙이고(x) 오른쪽으로 돌릴(y) 각도(도).</summary>
        public void Lean(Vector2 degrees) => lean = degrees;

        Quaternion TurnOf(Vector2 degrees) => degrees == Vector2.zero ? Quaternion.identity
            : Quaternion.AngleAxis(degrees.y, Vector3.up) * Quaternion.AngleAxis(degrees.x, player.right);

        // 골반이 좌우 돌리기의 일부를 맡고(다리는 그대로), 나머지는 등뼈가 나눠 맡는다. 팔·머리·등에 멘 것은 따라 돈다.
        void LeanPose()
        {
            Transform leftThigh = legs.LeftThigh, rightThigh = legs.RightThigh;
            Quaternion leftFacing = leftThigh.rotation, rightFacing = rightThigh.rotation;
            var hip = Quaternion.AngleAxis(lean.y * HipShare, Vector3.up);
            hips.rotation = hip * hips.rotation;
            leftThigh.rotation = leftFacing;
            rightThigh.rotation = rightFacing;
            var part = Quaternion.Slerp(Quaternion.identity, LeanTurn * Quaternion.Inverse(hip), 1f / spine.Length);
            foreach (var bone in spine) bone.rotation = part * bone.rotation;
        }

        void AttackPose()
        {
            // 온몸으로 휘두르는 몫: 골반과 다리는 클립 그대로 두고, 지나치게 기운 가슴만 등뼈에서 세운다. 팔과 머리는 가슴을 따라간다.
            float whole = attack - attackArms;
            if (whole > 0)
            {
                var straighten = Quaternion.Slerp(Quaternion.identity, player.rotation * attackUpright * Quaternion.Inverse(player.rotation), whole / spine.Length);
                foreach (var bone in spine) bone.rotation = straighten * bone.rotation;
            }
            if (attackArms > 0)
            {
                // 가슴을 서서 휘두를 때와 같은 방향에 둔다. 달리기 클립의 어깨 흔들림에 더하지 않고 그 자리로 맞춰야
                // 두 손과 무기의 간격이 클립 그대로 유지된다. 얼굴은 보던 쪽을 그대로 본다.
                Quaternion neckFacing = neck.rotation, headFacing = head.rotation, leftArm = left.upper.rotation;
                var turn = player.rotation * attackTurn * chestRest * Quaternion.Inverse(upperChest.rotation);
                // 허리만 꺾여 보이지 않게 골반이 일부를 나눠 돌고, 다리는 달리던 방향을 지킨다.
                Transform leftThigh = legs.LeftThigh, rightThigh = legs.RightThigh;
                Quaternion leftFacing = leftThigh.rotation, rightFacing = rightThigh.rotation;
                hips.rotation = Quaternion.Slerp(Quaternion.identity, turn, attackArms * HipShare) * hips.rotation;
                leftThigh.rotation = leftFacing;
                rightThigh.rotation = rightFacing;
                var part = Quaternion.Slerp(Quaternion.identity, turn, attackArms * (1 - HipShare) / spine.Length);
                foreach (var bone in spine) bone.rotation = part * bone.rotation;
                neck.rotation = Quaternion.Slerp(neck.rotation, neckFacing, .5f);
                head.rotation = headFacing;
                // 달리던 왼팔이 가슴을 따라 다 돌면 옆으로 벌어지고, 전혀 안 돌면 돌아간 몸통을 뚫는다. 절반만 따라가게 한다.
                left.upper.rotation = Quaternion.Slerp(left.upper.rotation, leftArm, .5f);
                if (attackSmall) TuckSwing();
            }
            // 왼손은 두 손으로 쥔 만큼만 자루에 붙인다(움직이며 한 손으로 휘두르면 왼팔은 달리던 대로 흔든다).
            if (attackBoth > 0)
            {
                float over = attackMove == SurvivorMotion.AttackMove.Smash ? LiftOverHead(attackBoth) : 0;
                if (leftHold != 0) HoldTool(over, attackBoth);
            }
            if (attackMove != SurvivorMotion.AttackMove.Stab) return;
            // 창은 앞을 보는데 클립의 두 손은 비스듬한 막대를 쥐고 있어서, 손의 자리만 클립에서 받고 팔은 자루에 맞춰 다시 놓는다.
            var shaft = SurvivorBlade.Direction(player.forward, attack);
            // 오른손: 팔꿈치를 바깥으로 빼서 아래팔이 자루를 비스듬히 가로지르게 한다.
            var fist = RightGrip;
            var elbow = player.right - Vector3.up * .1f - player.forward * .2f;
            var fingers = -player.right;
            if (ShaftGrip(right, fist, shaft, elbow, ref fingers, out var palm) > WristBend)
            {
                float near = 0, far = ShaftPull;
                for (int i = 0; i < 5; i++)
                {
                    float pull = (near + far) * .5f;
                    if (ShaftGrip(right, fist - shaft * pull, shaft, elbow, ref fingers, out palm) > WristBend) near = pull;
                    else far = pull;
                }
                fist -= shaft * far;
                ShaftGrip(right, fist, shaft, elbow, ref fingers, out palm);
            }
            Reach(right, fist, fingers, palm, elbow, FistReach, FistDepth, Quaternion.identity, attack);

            // 왼손: 팔이 닿는 만큼 앞을 받쳐 쥔다.
            var grip = SpearGrip;
            elbow = -player.right * .6f - Vector3.up;
            fingers = player.right;
            palm = ShaftPalm(left, shaft, fingers);
            float hold = ShaftHandMin;
            for (int i = 0; i < 3; i++)
            {
                hold = ShaftReach(grip - fingers * FistReach - palm * FistDepth, shaft);
                ShaftGrip(left, grip + shaft * hold, shaft, elbow, ref fingers, out palm);
            }
            Reach(left, grip + shaft * hold, fingers, palm, elbow, FistReach, FistDepth, Quaternion.identity, attack);
        }

        // 움직이며 한 손으로 휘두를 때 오른손이 어깨에서 바깥쪽·뒤쪽으로 벗어나는 거리를 이 비율로 줄인다.
        // 클립은 서서 치는 동작이라 달리면서 하기에는 크게 벌린다. 앞과 몸 안쪽은 줄이지 않는다(줄이면 친 뒤에 손이 배에 붙는다, 12-23 사용자).
        const float SwingOut = .6f, SwingBack = .7f;

        // 손목은 클립에서 꺾인 그대로 두고 팔꿈치와 어깨만 돌린다. 손 방향을 붙잡아 두고 자리만 옮기면 손목이 비틀린다.
        void TuckSwing()
        {
            Vector3 shoulder = right.upper.position, elbow = right.lower.position;
            var offset = Quaternion.Inverse(player.rotation) * (right.hand.position - shoulder);
            if (offset.x > 0) offset.x *= Mathf.Lerp(1, SwingOut, attackArms);
            if (offset.z < 0) offset.z *= Mathf.Lerp(1, SwingBack, attackArms);
            Vector3 upper = shoulder - elbow, lower = right.hand.position - elbow;
            float a = upper.magnitude, b = lower.magnitude;
            float distance = Mathf.Clamp(offset.magnitude, Mathf.Abs(a - b) + .01f, a + b - .003f);
            float bend = Mathf.Acos(Mathf.Clamp((a * a + b * b - distance * distance) / (2 * a * b), -1, 1)) * Mathf.Rad2Deg;
            var hinge = Vector3.Cross(upper, lower);
            if (hinge.sqrMagnitude < 1e-8f) return;
            right.lower.rotation = Quaternion.AngleAxis(bend - Vector3.Angle(upper, lower), hinge.normalized) * right.lower.rotation;
            right.upper.rotation = Quaternion.FromToRotation(right.hand.position - shoulder, player.rotation * offset) * right.upper.rotation;
        }

        // 바위 캐기: 클립에서 왼손은 자루를 따라 미끄러진다. 그 자리를 따라가되 자루 안에 있게 한다.
        const float MineHandNear = .14f, MineHandFar = .24f;

        void MinePose()
        {
            var leftGrip = left.hand.position + left.Up * FistReach + left.Right * (left.palm * FistDepth);
            leftHold = Mathf.Clamp(Vector3.Dot(leftGrip - RightGrip, RightGripAxis), MineHandNear, MineHandFar);
            HoldTool(LiftOverHead(mining), mining);
        }

        // 곡괭이를 머리 뒤로 젖히는 클립은 머리가 작은 모델에 맞춰 두 팔이 머리 바로 옆을 지난다. 이 생존자는 머리와 모자가 커서 팔이 뚫고 지나가므로,
        // 두 손이 머리에 가까운 동안만 모자 위로 올린다. 머리 가운데에서 HeadNear 안이면 완전히, HeadFar 밖이면 클립 그대로.
        const float HeadNear = .27f, HeadFar = .55f, HeadMiddle = .13f, OverHead = .28f;

        // 오른손을 올리고, 올린 정도(0~1)를 돌려준다. 왼손은 HoldTool이 손잡이를 따라 올린다.
        float LiftOverHead(float weight)
        {
            var hold = RightGripAxis * (leftHold * .5f);
            var center = head.position + player.up * HeadMiddle;
            // 두 손 가운데로 재서, 두 손이 같이 머리를 넘어가게 한다.
            float over = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(HeadNear, HeadFar, Vector3.Distance(RightGrip + hold, center)));
            if (over <= 0) return 0;
            Reach(right, center + player.up * OverHead + player.forward * .04f - hold, right.Up, right.Right * right.palm,
                ElbowOut(1), FistReach, FistDepth, Quaternion.identity, weight * over);
            return over;
        }

        // 팔꿈치를 얼굴 앞이 아니라 머리 양옆으로 벌리는 방향.
        Vector3 ElbowOut(float side) => player.right * side + player.forward * .35f;

        // 왼손을 도구 손잡이에 붙인다. 클립의 손 모양을 되도록 두고, 쥐는 축만 손잡이에 맞춘다. over: 머리 위로 올린 정도.
        void HoldTool(float over, float weight)
        {
            var handle = RightGripAxis;
            if (handle.sqrMagnitude < .5f) return;
            Vector3 fingers = left.Up, palm = left.Right * left.palm, axis = Vector3.Cross(fingers, palm);
            var turn = Quaternion.FromToRotation(Vector3.Dot(axis, handle) < 0 ? -axis : axis, handle);
            Reach(left, RightGrip + handle * leftHold, turn * fingers, turn * palm,
                Vector3.Slerp((left.lower.position - left.upper.position).normalized, ElbowOut(-1).normalized, over),
                FistReach, FistDepth, Quaternion.identity, weight);
        }

        // ---- Carrying the bow

        void OnBack() => bow.SetPositionAndRotation(BackOrigin(out var turn), turn);

        // Where the bow's origin goes on the back (and its turn), so that its grip sits at backGrip (or its middle on the pack).
        Vector3 BackOrigin(out Quaternion turn)
        {
            if (pack != null)
            {
                pack.Place(PackPoint, PackTurn, out var middle, out turn);
                return middle - turn * bowCenter;
            }
            turn = upperChest.rotation * backTurn;
            return upperChest.TransformPoint(backGrip) - turn * Grip;
        }

        // Putting the bow away or taking it out (see StowKeys). The arm is turned from the clip pose about fixed axes, so the
        // hand does not roll on its own; the bow is held fast in the fist, at right angles to the hand, until StowRelease.
        // From there it goes, still following the hand, to its place on the back, and lies there from StowLaid on.
        void Switch()
        {
            // Seconds into putting it away (taking it out runs the same time backwards).
            float there = (toBack ? switching : 1 - switching) * SwitchSeconds;
            StowPose(there);
            if (pack != null) HandToPack(there);
            HoldBow(Quaternion.identity, 0, HeldReach);
            float release = pack != null ? PackRelease : StowRelease, end = pack != null ? PackLaid : StowLaid;
            if (there <= release) return;
            var backAt = BackOrigin(out var backTurnNow);
            float laid = Mathf.SmoothStep(0, 1, (there - release) / (end - release));
            var turn = Quaternion.Slerp(bow.rotation, backTurnNow, laid);
            if (pack == null)
            {
                bow.SetPositionAndRotation(Vector3.Lerp(bow.position, backAt, laid), turn);
                return;
            }
            // 배낭에 거는 활은 한가운데를 기준으로 옮긴다. 곧장 가면 배낭과 어깨를 뚫으므로 뒤로 돌아간다.
            pack.Place(Vector3.zero, Quaternion.identity, out _, out var packTurn);
            var middle = Vector3.Lerp(bow.TransformPoint(bowCenter), backAt + backTurnNow * bowCenter, laid)
                + packTurn * Vector3.back * (PackSwing * Mathf.Sin(laid * Mathf.PI));
            bow.SetPositionAndRotation(middle - turn * bowCenter, turn);
        }

        // 활을 놓을 때 왼손을 배낭 덮개 뒤까지 뻗는다. 손이 향한 방향은 StowKeys 자세 그대로 둔다.
        void HandToPack(float there)
        {
            float weight = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(PackLeave, PackRelease, there))
                * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(PackLaid - .1f, PackBack, there)));
            if (weight <= 0) return;
            pack.Place(PackHand, Quaternion.identity, out var goal, out _);
            var facing = left.hand.rotation;
            var elbow = left.lower.position - left.upper.position;
            Solve(left, Vector3.Lerp(left.hand.position, goal, weight), elbow, out var joint, out var end, out _);
            left.upper.rotation = Quaternion.FromToRotation(left.lower.position - left.upper.position, joint - left.upper.position) * left.upper.rotation;
            left.lower.rotation = Quaternion.FromToRotation(left.hand.position - left.lower.position, end - left.lower.position) * left.lower.rotation;
            left.hand.rotation = facing;
        }

        // Turns the left arm into the StowKeys pose for this many seconds into the switch, on top of the clip pose.
        void StowPose(float there)
        {
            int last = StowKeys.GetLength(0) - 1, k = 1;
            while (k < last && there > StowKeys[k, 0]) k++;
            float t = Mathf.InverseLerp(StowKeys[k - 1, 0], StowKeys[k, 0], there);
            float Key(int column) => StowCurve(k - 1, column, t);
            // A negative turn about the survivor's right takes "down" toward "forward".
            var side = player.right;
            left.upper.rotation = Quaternion.AngleAxis(-Key(1), side) * left.upper.rotation;
            left.lower.rotation = Quaternion.AngleAxis(-Key(2), side) * left.lower.rotation;
            left.hand.rotation = Quaternion.AngleAxis(-Key(3), side) * left.hand.rotation;
            // Then the forearm (with the hand) toward the survivor's right, in the plane of the forearm and that direction.
            var forearm = (left.hand.position - left.lower.position).normalized;
            var across = Vector3.Cross(forearm, side);
            if (across.sqrMagnitude > 1e-6f)
                left.lower.rotation = Quaternion.AngleAxis(Key(4), across.normalized) * left.lower.rotation;
            // The neck (the head follows) bent forward: a positive turn about the survivor's right takes "up" toward "forward".
            neck.rotation = Quaternion.AngleAxis(Key(5), side) * neck.rotation;
        }

        // One StowKeys column between rows row and row + 1 (t from 0 to 1) on a smooth curve through the rows, so the arm keeps
        // moving through each pose instead of stopping there. It eases in and out only at the first and last rows and where
        // the column turns back (no overshoot past a pose).
        static float StowCurve(int row, int column, float t)
        {
            float span = StowKeys[row + 1, 0] - StowKeys[row, 0];
            float from = StowKeys[row, column], to = StowKeys[row + 1, column];
            float leave = StowSlope(row, column) * span, arrive = StowSlope(row + 1, column) * span;
            float t2 = t * t, t3 = t2 * t;
            return (2 * t3 - 3 * t2 + 1) * from + (t3 - 2 * t2 + t) * leave + (3 * t2 - 2 * t3) * to + (t3 - t2) * arrive;
        }

        // How fast a StowKeys column moves (degrees a second) as it passes a row: zero at the ends and where it turns back.
        static float StowSlope(int row, int column)
        {
            int last = StowKeys.GetLength(0) - 1;
            if (row <= 0 || row >= last) return 0;
            float before = StowKeys[row, column] - StowKeys[row - 1, column], after = StowKeys[row + 1, column] - StowKeys[row, column];
            if (before * after <= 0) return 0;
            return (StowKeys[row + 1, column] - StowKeys[row - 1, column]) / (StowKeys[row + 1, 0] - StowKeys[row - 1, 0]);
        }

        // Running with the bow (concept 9): see CarryArm.
        void Carry(float weight)
        {
            // The arm hangs straight from the shoulder, so the grip follows the body as it bobs.
            var wrist = left.upper.position + player.TransformDirection(CarryArm).normalized * CarryArmReach;
            var bowElbow = player.TransformDirection(CarryBowElbow);
            Solve(left, wrist, bowElbow, out var joint, out var end, out _);
            var fingers = Vector3.RotateTowards((end - joint).normalized, player.up, CarryWristBend * Mathf.Deg2Rad, 0);
            var palm = Vector3.ProjectOnPlane(player.TransformDirection(CarryPalm), fingers).normalized;
            float reach = Mathf.Lerp(HeldReach, CarryGripReach, weight), depth = Mathf.Lerp(FistDepth, CarryGripDepth, weight);
            var handle = wrist + fingers * reach + palm * depth;
            Reach(left, handle, fingers, palm, bowElbow, reach, depth, Quaternion.identity, weight);
            carried = weight;   // the fingers close after the clip's curl, in Pose (GripFist)
            var up = player.TransformDirection(CarryLimb);
            var turn = Quaternion.LookRotation(-player.TransformDirection(CarryString), up);
            HoldBow(turn, weight, reach, depth);
            // A fist to the right of the grip along the string, the hand level along the forearm, palm down.
            var atString = bow.TransformPoint(0, -CarryHold, NockZ);
            var across = player.TransformDirection(CarryFingers).normalized;
            var down = Vector3.ProjectOnPlane(player.TransformDirection(CarryStringPalm), across).normalized;
            Reach(right, atString, across, down, player.TransformDirection(CarryStringElbow), FistReach, FistDepth, Quaternion.identity, weight);
        }

        // Turns the body side-on from the feet up, while the neck and head keep looking at the target.
        void Stand(float pitch, float weight)
        {
            Quaternion neckFacing = neck.rotation, headFacing = head.rotation;
            float twist = Mathf.Lerp(OpenTwist, FullTwist, open) * weight;
            float hipTurn = Mathf.Lerp(HipTurn, WalkingHipTurn, walk) * weight;
            hips.rotation = Quaternion.AngleAxis(hipTurn, Vector3.up) * hips.rotation;
            foreach (var bone in spine)
                bone.rotation = Quaternion.AngleAxis((twist - hipTurn) / spine.Length, Vector3.up)
                    * Quaternion.AngleAxis(pitch * .5f * weight / spine.Length, player.right) * bone.rotation;
            var lean = Quaternion.AngleAxis(pitch * .9f * weight, player.right);
            neck.rotation = Quaternion.Slerp(neck.rotation, lean * neckFacing, .5f);
            head.rotation = lean * headFacing;
        }

        // The limbs run along the hand's z axis. While aiming the bow points exactly at the target.
        void HoldBow(Quaternion aim, float weight, float reach = FistReach, float depth = FistDepth)
        {
            var hand = left.hand;
            var held = Quaternion.LookRotation(left.Up, -left.Forward) * Quaternion.AngleAxis(HeldSpin, Vector3.up);
            var turn = Quaternion.Slerp(held, aim, weight);
            bow.SetPositionAndRotation(hand.position + left.Up * reach + left.Right * (left.palm * depth) - turn * Grip, turn);
        }

        // A collarbone turned forward and lifted, in degrees.
        Quaternion Collar(Arm arm, float forward, float lift)
        {
            float side = arm == right ? 1 : -1;
            var across = Vector3.Cross(right.upper.position - left.upper.position, Vector3.up).normalized;
            return Quaternion.AngleAxis(-side * forward, Vector3.up) * Quaternion.AngleAxis(side * lift, across);
        }

        // Brings a hand to a point, with the fingers and palm facing the given ways and the elbow on the given side.
        void Reach(Arm arm, Vector3 point, Vector3 fingers, Vector3 palm, Vector3 elbow, float along, float depth, Quaternion shrug, float weight)
        {
            Quaternion collar = arm.collar.rotation, upper = arm.upper.rotation, lower = arm.lower.rotation, hand = arm.hand.rotation;
            var wrist = point - fingers * along - palm * depth;

            arm.collar.rotation = Quaternion.Slerp(Quaternion.identity, shrug, weight) * collar;
            Solve(arm, wrist, elbow, out var joint, out var end, out var hinge);

            var upperGoal = Quaternion.LookRotation(joint - arm.upper.position, hinge) * Quaternion.Inverse(arm.upperFrame);
            var lowerGoal = Quaternion.LookRotation(end - joint, hinge) * Quaternion.Inverse(arm.lowerFrame);
            // 손 틀(Arm.Frame)의 목표. 실제 손 뼈 회전은 보정(handFix)을 되돌려 얻는다.
            var handGoal = Quaternion.LookRotation(Vector3.Cross(palm * arm.palm, fingers), fingers);
            // The forearm takes half of the hand's roll, as real forearms do.
            var axis = (end - joint).normalized;
            lowerGoal = Quaternion.AngleAxis(Roll(lowerGoal * arm.lowerFix, handGoal, axis) * .5f, axis) * lowerGoal;

            // Halfway up, the elbows swing outward so the arms go around the body.
            float outward = arm == right ? 1 : -1;
            var clear = Quaternion.AngleAxis(outward * RaiseSwing * 4 * weight * (1 - weight), player.forward);
            arm.upper.rotation = clear * Quaternion.Slerp(upper, upperGoal, weight);
            arm.lower.rotation = Quaternion.Slerp(lower, lowerGoal, weight);
            arm.hand.rotation = Quaternion.Slerp(hand, handGoal * Quaternion.Inverse(arm.handFix), weight);
        }

        // 손 틀 보정: 손가락 뿌리 위치로 손가락 방향과 손바닥 방향을 재서, 손 틀의 y가 손가락 쪽, x가 palm 규칙
        // (왼손은 손바닥 밖으로, 오른손은 손바닥 안으로)을 따르게 하는 회전. 손가락을 못 찾으면 손 뼈 축을 그대로 쓴다.
        static Quaternion HandFix(Arm arm, string side)
        {
            Transform First(string part) => arm.fingers.Find(t => t.name.Contains(part));
            Transform middle = First("Middle"), index = First("Index"), little = First("Pinky") ?? First("Little") ?? First("Ring");
            if (middle == null || index == null || little == null) return Quaternion.identity;
            var along = (middle.position - arm.hand.position).normalized;
            // 오른손은 (손가락 방향 × 새끼→검지)가 손바닥이 보는 쪽, 왼손은 그 반대.
            var facing = Vector3.Cross(along, index.position - little.position).normalized * (side == "Right" ? 1 : -1);
            var x = facing * arm.palm;
            if (x.sqrMagnitude < .5f) return Quaternion.identity;
            return Quaternion.Inverse(arm.hand.rotation) * Quaternion.LookRotation(Vector3.Cross(x, along), along);
        }

        // Signed angle between two bones' rolls around an axis. Both bones have their x axis across the arm.
        static float Roll(Quaternion from, Quaternion to, Vector3 axis)
        {
            var a = Vector3.ProjectOnPlane(from * Vector3.right, axis);
            var b = Vector3.ProjectOnPlane(to * Vector3.right, axis);
            return a.sqrMagnitude < .01f || b.sqrMagnitude < .01f ? 0 : Vector3.SignedAngle(a, b, axis);
        }

        // Two-bone solution: where the elbow and wrist go, and the axis the elbow bends around.
        static void Solve(Arm arm, Vector3 wrist, Vector3 elbow, out Vector3 joint, out Vector3 end, out Vector3 hinge)
        {
            var root = arm.upper.position;
            float a = (arm.lower.position - root).magnitude, b = (arm.hand.position - arm.lower.position).magnitude;
            var line = wrist - root;
            float distance = Mathf.Clamp(line.magnitude, Mathf.Abs(a - b) + .01f, a + b - .003f);
            var along = line.normalized;
            var bend = Vector3.ProjectOnPlane(elbow, along).normalized;
            float x = (a * a - b * b + distance * distance) / (2 * distance);
            joint = root + along * x + bend * Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
            end = root + along * distance;
            hinge = Vector3.Cross(bend, along);
        }

        static void Curl(Arm arm, float[] joints, float weight) => Curl(arm.fingers, arm, joints, weight);

        static void Curl(List<Transform> bones, Arm arm, float[] joints, float weight)
        {
            if (weight <= 0) return;
            // Turning about this axis swings the fingers toward the palm.
            var axis = Vector3.Cross(arm.Up, arm.Right * arm.palm);
            for (int i = 0; i < bones.Count; i++)
                bones[i].rotation = Quaternion.AngleAxis(joints[Mathf.Min(i, joints.Length - 1)] * weight, axis) * bones[i].rotation;
        }

        // The running fist (CarryFingerBend, CarryThumbBend), blended in by weight over whatever curl the hand has.
        static void GripFist(Arm arm, float weight)
        {
            if (arm.fingers.Count >= CarryFingerBend.Length)
            {
                var axis = arm.hand.rotation * arm.fingerAxis;
                for (int i = 0; i < CarryFingerBend.Length; i++)
                    Bend(i == 0 ? arm.hand : arm.fingers[i - 1], arm.fingers[i], axis, CarryFingerBend[i], weight);
            }
            if (arm.thumb.Count > 1)
                Bend(arm.thumb[0], arm.thumb[1], arm.thumb[0].rotation * arm.thumbAxis, CarryThumbBend, weight);
        }

        // Turns a bone about axis until it makes the given angle with the bone before it (bones run along their y axis).
        static void Bend(Transform before, Transform bone, Vector3 axis, float angle, float weight)
        {
            float now = Vector3.SignedAngle(Vector3.ProjectOnPlane(before.up, axis), Vector3.ProjectOnPlane(bone.up, axis), axis);
            bone.rotation = Quaternion.AngleAxis((angle - now) * weight, axis) * bone.rotation;
        }

        static void Soften(Arm arm)
        {
            if (arm.twist != null) arm.twist.localRotation = Quaternion.Slerp(arm.upperRest, arm.upper.localRotation, .5f);
        }

        // ---- Shapes

        float TipZ => -(Brace + .15f * Draw) + .04f;
        float NockZ => Mathf.Lerp(TipZ, -DrawLength, Draw);

        Vector3 LimbPoint(float t, float sign)
        {
            // Wood bends back toward the archer, and the recurved tips flick forward again.
            float y = LimbLength * t * (1 - .12f * Draw * t);
            float z = -(Brace + .15f * Draw) * t * t + .04f * Mathf.Pow(t, 6);
            // The middle of the bow is set to the side of the arrow and curves back in line with the string.
            return new Vector3(Grip.x * (1 - Mathf.SmoothStep(0, 1, (y - .16f) / .16f)), y * sign, z);
        }

        void ShapeBow()
        {
            if (Mathf.Approximately(shownDraw, Draw)) return;
            shownDraw = Draw;
            var shape = new Shape();
            Color wood = new Color(.36f, .21f, .11f), grip = new Color(.16f, .11f, .08f), cord = new Color(.86f, .82f, .70f);
            const int steps = 22;
            for (int sign = -1; sign <= 1; sign += 2)
                for (int i = 0; i < steps; i++)
                {
                    float t = i / (float)steps, next = (i + 1) / (float)steps;
                    shape.Tube(LimbPoint(t, sign), LimbPoint(next, sign), Mathf.Lerp(.017f, .008f, t), Mathf.Lerp(.017f, .008f, next), 8, wood);
                }
            shape.Tube(Grip + Vector3.down * .062f, Grip + Vector3.up * .062f, .021f, .021f, 8, grip);
            var nock = new Vector3(0, 0, NockZ);
            shape.Tube(LimbPoint(1, 1), nock, .003f, .003f, 4, cord);
            // The fingers hold a short stretch of the string below the arrow.
            var below = new Vector3(0, -HookSpan * Draw, NockZ);
            if (Draw > 0) shape.Tube(nock, below, .003f, .003f, 4, cord);
            shape.Tube(LimbPoint(1, -1), below, .003f, .003f, 4, cord);
            shape.Apply(bowMesh);
        }

        static Mesh ArrowShape()
        {
            var shape = new Shape();
            Color wood = new Color(.70f, .55f, .34f), iron = new Color(.36f, .38f, .40f), feather = new Color(.85f, .30f, .18f);
            shape.Tube(Vector3.zero, Vector3.forward * (ArrowLength - .07f), .006f, .006f, 6, wood);
            shape.Tube(Vector3.forward * (ArrowLength - .07f), Vector3.forward * ArrowLength, .016f, .0005f, 6, iron);
            for (int i = 0; i < 3; i++)
            {
                var outward = Quaternion.Euler(0, 0, 90 + i * 120) * Vector3.right;
                shape.Quad(outward * .005f + Vector3.forward * .02f, outward * .032f + Vector3.forward * .02f,
                    outward * .026f + Vector3.forward * .055f, outward * .005f + Vector3.forward * .075f, feather);
            }
            var mesh = new Mesh { name = "Arrow" };
            shape.Apply(mesh);
            return mesh;
        }

        // Collects simple vertex-coloured geometry.
        sealed class Shape
        {
            readonly List<Vector3> points = new List<Vector3>();
            readonly List<Color> colors = new List<Color>();
            readonly List<int> triangles = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
            {
                int first = points.Count;
                points.Add(a); points.Add(b); points.Add(c); points.Add(d);
                for (int i = 0; i < 4; i++) colors.Add(color);
                triangles.AddRange(new[] { first, first + 1, first + 2, first, first + 2, first + 3 });
            }

            public void Tube(Vector3 from, Vector3 to, float fromRadius, float toRadius, int sides, Color color)
            {
                var turn = Quaternion.LookRotation(to - from, Mathf.Abs((to - from).normalized.x) > .9f ? Vector3.up : Vector3.right);
                int first = points.Count;
                for (int i = 0; i < sides; i++)
                {
                    var around = turn * (Quaternion.Euler(0, 0, i * 360f / sides) * Vector3.right);
                    points.Add(from + around * fromRadius); colors.Add(color);
                    points.Add(to + around * toRadius); colors.Add(color);
                }
                for (int i = 0; i < sides; i++)
                {
                    int a = first + i * 2, b = first + (i + 1) % sides * 2;
                    triangles.AddRange(new[] { a, b, a + 1, b, b + 1, a + 1 });
                }
            }

            public void Apply(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetColors(colors);
                mesh.SetTriangles(triangles, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
        }

        public void Dispose()
        {
            Object.Destroy(bowMesh);
            Object.Destroy(arrowMesh);
        }
    }
}
