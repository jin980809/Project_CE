using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 사다리 오르기(12-14). 클립은 Kevin Iglesias의 ClimbLadder01 "MoveUp" 두 개(90° 수직, 75°로 기움)를 쓴다.
    // - 한 바퀴에 가로대 두 칸을 오르는 클립이다. 시계로 돌리지 않고 움직인 높이만큼 돌려서, 내려갈 때는 저절로 거꾸로 돈다.
    // - 높이에 딱 맞추면 손발이 너무 바빠 보여 ClimbPace만큼 느리게 돌린다(12-14 사용자). 그만큼 움직이는 동안 손발이 가로대 위로 미끄러진다.
    // - 멈추면 가던 쪽으로 딛는 자세(반 바퀴마다)까지 마저 돌려, 손이 허공에 뜬 채 서지 않게 한다.
    // - 클립 안에서 몸이 위로 올라가는데 게임에서는 생존자를 직접 옮긴다. 그래서 매 프레임 가로대를 쥔 손을 기준으로
    //   골반을 되돌려 놓는다. 클립을 미리 재어 두는 방식은 게임에서 값이 나오지 않았다(12-14 로그).
    // - 올라서기(ClimbExit)·꼭대기에서 잡기(ClimbEnter)는 시계로 돌린다. 골반이 지나갈 길을 클립에서 표로 떠 두고 사다리 기준으로 놓는다.
    //   가장자리에서 설 자리까지의 거리는 바위마다 다르므로, 손을 짚고 있는 동안은 클립 그대로 두고 발을 옮기는 동안 차이를 나눠 맞춘다.
    // - 사다리는 자리마다 기울기가 다르다(3~27°). 두 클립을 섞어 15°까지 맞추고, 넘는 만큼은 몸 전체를 더 기울인다.
    public sealed partial class SurvivorMotion
    {
        const string ClimbUprightClip = "HumanM@ClimbLadder01_90 - MoveUp_L", ClimbLeaningClip = "HumanM@ClimbLadder01_75 - MoveUp_L";
        const string ExitUprightClip = "HumanM@ClimbLadder01_90 - ExitTop_L", ExitLeaningClip = "HumanM@ClimbLadder01_75 - ExitTop_L";
        const string EnterUprightClip = "HumanM@ClimbLadder01_90 - EnterTop_L", EnterLeaningClip = "HumanM@ClimbLadder01_75 - EnterTop_L";
        /// <summary>꼭대기로 올라서거나 꼭대기에서 잡는 데 걸리는 시간(초). 원본 클립은 2초라 조금 빨리 튼다.</summary>
        public const float LadderTopSeconds = 1.4f;
        // 오르기와 올라서기·잡기 클립은 이어지는 자세라 짧게 겹쳐 넘긴다(초).
        const float LadderBlend = .15f;
        // 올라서는 클립이 옮겨 가는 높이와 앞쪽 거리(수직 클립, 기운 클립, m).
        const float TopRise = 1.667f, TopReachUpright = .75f, TopReachLeaning = 1f;
        const float ClimbClipLean = 15f;
        // 높이에 맞춘 빠르기의 몇 배로 돌릴지(1이면 손발이 가로대에 딱 맞음).
        const float ClimbPace = .5f;
        // 클립이 온전히 보이는 것으로 치는 정도.
        const float ClimbFull = .99f;
        // 이만큼(초) 움직이지 않으면 멈춘 것으로 보고, 남은 걸음을 초당 이만큼(바퀴) 마저 돌린다. 이보다 크게(m) 옮겨지면 새로 잡은 것으로 본다.
        const float ClimbStillSeconds = .08f, ClimbSettleRate = 1.5f, ClimbJump = 1f;
        // 손목에서 쥔 가로대까지(모델 기준, m). 클립의 손목·발끝이 가로대 간격과 맞아떨어지는 값으로 정했다.
        static readonly Vector3 WristToRung = new Vector3(0, .07f, .06f);
        // 클립 처음에 왼손(높은 쪽)이 잡은 가로대 번호(발아래 가로대가 0).
        const int ClimbHandRung = 5;

        // 클립에서 왼손이 5번 가로대를 놓기 시작하는 때(오른손이 6번을 쥔 뒤)와, 7번을 쥐고 나서 한 바퀴가 끝나기까지(바퀴).
        const float LeftLetsGo = .46f, LeftHolds = .96f, HandSwap = .04f;

        // 골반을 얼마나 옮겨야 하는지(모델 기준, m)와 클립이 온전히 보인 정도. 섞이는 동안에는 손이 가로대에 없어 잴 수 없으므로 마지막 값을 쓴다.
        Vector3 climbShift;
        float climbShown;
        Transform climbHips;
        float climbLean;
        // 클립을 얼마나 돌렸는지(0~1), 지난 높이, 멈춰 있은 시간, 마지막으로 움직인 쪽.
        float climbPhase, climbAt, climbStill, climbWay = 1;

        /// <summary>잡은 사다리와 발 위치. 사다리 활동을 보이는 동안 매 프레임 정한다.</summary>
        public void SetLadder(FieldLadder held, Vector3 feet, float dt)
        {
            ladder = held;
            climbLean = held.Lean;
            float height = held.HeightAt(feet);
            float moved = height - climbAt;
            climbAt = height;
            if (current != Activity.ClimbExit && current != Activity.ClimbEnter) LadderTop = 0;
            // 올라서는 동안에는 오르던 자세를 그대로 두고 겹쳐 넘긴다.
            if (current == Activity.ClimbExit) return;
            if (current != Activity.Climb || Mathf.Abs(moved) > ClimbJump)
            {
                climbPhase = 0;
                climbStill = 0;
                climbShown = 0;
                // 처음 자세(두 클립의 첫 프레임)에서 잰 값.
                if (current != Activity.ClimbEnter)
                    climbShift = Want == Activity.ClimbEnter ? Vector3.zero
                        : Vector3.Lerp(new Vector3(0, .01f, -.15f), new Vector3(0, -.01f, .17f), ClimbLeaning);
                return;
            }
            // 선 자세와 섞이는 동안에는 걸음을 세워 둔다(옮길 거리를 다시 잴 수 없으므로).
            if (climbShown < ClimbFull) return;
            if (Mathf.Abs(moved) > .02f * dt)
            {
                climbStill = 0;
                climbWay = Mathf.Sign(moved);
                climbPhase = Mathf.Repeat(climbPhase + moved * StepRate(held.TopHold - height), 1);
                return;
            }
            climbStill += dt;
            if (climbStill < ClimbStillSeconds) return;
            float half = climbPhase * 2;
            float rest = (climbWay > 0 ? Mathf.Ceil(half - .01f) : Mathf.Floor(half + .01f)) * .5f;
            climbPhase = Mathf.Repeat(Mathf.MoveTowards(climbPhase, rest, ClimbSettleRate * dt), 1);
        }

        // 1m 오를 때 돌릴 바퀴 수. 꼭대기가 가까우면 올라서는 클립의 첫 자세(바퀴의 처음)로 끝나게 조금 빠르거나 느리게 돌린다.
        float StepRate(float toTop)
        {
            const float rate = ClimbPace / (FieldLadder.RungStep * 2);
            if (climbWay < 0 || toTop <= .01f || toTop * rate > .5f) return rate;
            float left = climbPhase < .02f && toTop * rate < .25f ? 0 : 1 - climbPhase;
            return Mathf.Min(left / toTop, rate * 3);
        }

        // ---- 클립 쌍

        // 같은 동작의 수직·기운 클립 번호와, 올라서기·잡기라면 골반이 지나는 길.
        sealed class LadderClips
        {
            public int Upright = -1, Leaning = -1;
            // 수직 위·앞, 기운 위·앞(클립이 시작한 발 자리 기준 m, 같은 간격으로 나눔).
            public float[][] Path;
        }

        readonly LadderClips climbClips = new LadderClips(), exitClips = new LadderClips { Path = ExitPath }, enterClips = new LadderClips { Path = EnterPath };
        FieldLadder ladder;

        /// <summary>올라서기·꼭대기에서 잡기 클립이 얼마나 나아갔는지(0~1). 생존자를 옮기는 쪽이 이 값을 따른다.</summary>
        public float LadderTop { get; private set; }

        /// <summary>사다리에서 하는 활동인지.</summary>
        public static bool OnLadder(Activity activity) =>
            activity == Activity.Climb || activity == Activity.ClimbExit || activity == Activity.ClimbEnter;

        void DefineClimb()
        {
            if (!animator.isHuman) return;
            climbHips = animator.GetBoneTransform(HumanBodyBones.Hips);
            DefineLadder(Activity.Climb, climbClips, ClimbUprightClip, ClimbLeaningClip);
            DefineLadder(Activity.ClimbExit, exitClips, ExitUprightClip, ExitLeaningClip);
            DefineLadder(Activity.ClimbEnter, enterClips, EnterUprightClip, EnterLeaningClip);
            // 벽 짚기는 기운 오르기 클립의 첫 프레임을 따로 한 벌 넣어 쓴다(사다리 오르기와 시간이 달라서).
            if (climbClips.Leaning >= 0) braceClip = Copy(climbClips.Leaning);
        }

        // ---- 가파른 면 짚기(12-15)
        // 비탈 한도보다 가파른 면(돌산 옆면 등)을 미끄러지는 동안 두 손·발을 벽에 붙인 자세를 보인다.
        // 벽 짚기 전용 클립이 없어서, 75° 사다리 오르기 클립의 첫 프레임(가로대 두 개를 쥐고 매달린 자세)을 멈춰 쓴다.
        // 클립은 수직에서 15° 누운 벽에 맞춰져 있으므로, 면이 더 누웠으면 그만큼 몸 전체를 발을 축으로 앞으로 눕힌다.

        /// <summary>가파른 면을 미끄러지는 중이면 true. 매 프레임 정한다.</summary>
        public bool WallBrace { get; set; }
        /// <summary>짚은 면이 수직에서 누운 각도(도, 0 = 수직 벽). WallBrace일 때만 읽는다.</summary>
        public float WallLean { get; set; }
        /// <summary>벽 짚기 자세가 보이는 정도(0~1). 활을 등에 멜 때 쓴다.</summary>
        public float WallBraceWeight => braceWeight;

        // 짚는 자세로 넘어가는 시간과 풀리는 시간(초), 몸을 눕히는 한도(도)와 빠르기(도/초).
        const float BraceIn = .12f, BraceOut = .25f, BraceMaxLean = 45f, BraceLeanRate = 120f;
        int braceClip = -1;
        float braceWeight, braceLean = ClimbClipLean;

        // 다른 클립 몫을 줄이고 벽 짚기 클립을 섞는다. Tick에서 가중치를 다 정한 뒤 부른다.
        void BlendBrace(float dt)
        {
            braceWeight = Mathf.MoveTowards(braceWeight, WallBrace ? 1 : 0, dt / (WallBrace ? BraceIn : BraceOut));
            if (WallBrace) braceLean = Mathf.MoveTowards(braceLean, Mathf.Clamp(WallLean, 0, BraceMaxLean), BraceLeanRate * dt);
            if (braceClip < 0 || braceWeight <= 0) return;
            for (int i = 0; i < weights.Length; i++) weights[i] *= 1 - braceWeight;
            weights[braceClip] += braceWeight;
        }

        // 클립을 평가한 뒤: 면 기울기와 클립 기울기(15°)의 차이만큼 몸 전체를 발(모델 원점)을 축으로 기울인다.
        void PlaceBrace()
        {
            if (climbHips == null || braceClip < 0 || braceWeight <= 0) return;
            float over = (braceLean - ClimbClipLean) * braceWeight;
            if (Mathf.Abs(over) < .01f) return;
            var root = animator.transform;
            var tilt = Quaternion.Euler(over, 0, 0);
            var hips = root.InverseTransformPoint(climbHips.position);
            var turn = root.rotation * tilt * Quaternion.Inverse(root.rotation);
            climbHips.SetPositionAndRotation(root.TransformPoint(tilt * hips), turn * climbHips.rotation);
        }

        void DefineLadder(Activity activity, LadderClips clips, string upright, string leaning)
        {
            var act = Define(activity, null, upright, null, .2f);
            if (act == null) return;
            clips.Upright = act.loop;
            clips.Leaning = Add(leaning, act.loop);
        }

        // 수직 클립에 준 몫을 기울기에 따라 기운 클립과 나눈다.
        void SplitClimb()
        {
            Split(climbClips);
            Split(exitClips);
            Split(enterClips);
        }

        void Split(LadderClips clips)
        {
            if (clips.Upright < 0 || clips.Leaning == clips.Upright) return;
            float all = weights[clips.Upright], leaning = ClimbLeaning;
            weights[clips.Upright] = all * (1 - leaning);
            weights[clips.Leaning] = all * leaning;
        }

        float Weight(LadderClips clips) => clips.Upright < 0 ? 0
            : weights[clips.Upright] + (clips.Leaning != clips.Upright ? weights[clips.Leaning] : 0);

        float ClimbLeaning => Mathf.Clamp01(climbLean / ClimbClipLean);

        void TimeClimb()
        {
            SetTimes(climbClips, climbPhase);
            // 반복 클립이 아니지만 끝 시간에서 처음으로 감기지 않게 조금 앞에서 멈춘다.
            SetTimes(exitClips, Mathf.Min(LadderTop, .999f));
            SetTimes(enterClips, Mathf.Min(LadderTop, .999f));
            if (braceClip >= 0) times[braceClip] = 0;
        }

        void SetTimes(LadderClips clips, float at)
        {
            if (clips.Upright < 0) return;
            times[clips.Upright] = at * lengths[clips.Upright];
            times[clips.Leaning] = at * lengths[clips.Leaning];
        }

        // ---- 자리 맞추기

        // 클립을 평가한 뒤: 클립보다 더 누운 사다리면 몸을 기울이고, 손이 실제 사다리를 쥐도록 골반째 옮긴다.
        void PlaceClimb(float dt)
        {
            if (climbHips == null) return;
            float climb = Weight(climbClips), exit = Weight(exitClips), enter = Weight(enterClips);
            float weight = climb + exit + enter;
            climbShown = climb;
            if (weight <= 0) return;

            var root = animator.transform;
            var hips = root.InverseTransformPoint(climbHips.position);
            float over = climbLean - ClimbClipLean * ClimbLeaning;
            if (weight >= ClimbFull && ladder != null)
            {
                // 오르기 클립만 보일 때 손으로 잰 자리를 기억해 두고, 다른 클립과 겹치는 동안에는 그 값을 쓴다.
                if (climb >= ClimbFull) climbAnchor = ClimbHips(hips, Quaternion.Euler(over, 0, 0), root);
                else if (enter > 0) climbAnchor = HangHips(over);
                var target = climbAnchor * climb;
                if (exit > 0) target += ExitHips(over, root) * exit;
                if (enter > 0) target += EnterHips(over, root) * enter;
                climbShift = target / weight - hips;
                // 좌우는 생존자가 옮겨지는 대로 따라간다(클립이 좌우로 흔들리는 것만 남김).
                climbShift.x = 0;
            }
            // 올라서면 몸을 세우고, 잡고 내려가면 사다리만큼 눕힌다.
            float lean = over * (climb + exit * (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, .55f, LadderTop)))
                + enter * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .8f, LadderTop)));
            var turn = root.rotation * Quaternion.Euler(lean, 0, 0) * Quaternion.Inverse(root.rotation);
            climbHips.SetPositionAndRotation(root.TransformPoint(hips + climbShift * weight), turn * climbHips.rotation);

            // 이번 프레임 자세를 쓴 뒤에 넘긴다: 생존자를 옮기는 쪽이 다음 프레임 자세와 같은 값을 읽는다.
            if (weight >= ClimbFull && (current == Activity.ClimbExit || current == Activity.ClimbEnter))
                LadderTop = Mathf.Min(1, LadderTop + dt / LadderTopSeconds);
        }

        Vector3 climbAnchor;

        // 오르는 중의 골반 자리(모델 기준).
        Vector3 ClimbHips(Vector3 hips, Quaternion tilt, Transform root)
        {
            // 왼손은 5번(한 바퀴 끝에는 7번), 오른손은 6번 가로대를 쥔다. 손을 바꿀 때는 둘 다 쥐고 있어 이어서 넘긴다.
            float end = Mathf.InverseLerp(LeftHolds, 1, climbPhase);
            float right = Mathf.Clamp01((climbPhase - LeftLetsGo) / HandSwap) * (1 - end);
            var byLeft = HipsFrom(HumanBodyBones.LeftHand, end > 0 ? ClimbHandRung + 2 : ClimbHandRung, hips, tilt, root);
            var byRight = HipsFrom(HumanBodyBones.RightHand, ClimbHandRung + 1, hips, tilt, root);
            return Vector3.Lerp(byLeft, byRight, right);
        }

        // 이 손이 rung번 가로대를 쥐려면 골반이 있어야 할 곳(모델 기준). 걸음이 나아간 만큼 가로대는 몸 기준으로 내려간다.
        Vector3 HipsFrom(HumanBodyBones hand, int rung, Vector3 hips, Quaternion tilt, Transform root)
        {
            var held = root.InverseTransformPoint(animator.GetBoneTransform(hand).position) + WristToRung;
            return RungAt(rung - climbPhase * 2) + tilt * (hips - held);
        }

        Vector3 RungAt(float rung)
        {
            float lean = climbLean * Mathf.Deg2Rad;
            return new Vector3(0, 0, FieldLadder.ClimbBack) + new Vector3(0, Mathf.Cos(lean), Mathf.Sin(lean)) * (FieldLadder.RungStep * rung);
        }

        // 매달린 첫 자세(오르기·올라서기 클립의 첫 프레임)의 골반 자리. 두 클립의 손목과 골반 자리에서 계산한다.
        Vector3 HangHips(float over)
        {
            var hand = Vector3.Lerp(new Vector3(0, 1.594f, .372f), new Vector3(0, 1.551f, .483f), ClimbLeaning) + WristToRung;
            return RungAt(ClimbHandRung) + Quaternion.Euler(over, 0, 0) * (HangStart - hand);
        }

        Vector3 HangStart => Vector3.Lerp(new Vector3(0, .942f, .010f), new Vector3(0, .942f, -.065f), ClimbLeaning);

        // 클립이 옮겨 가는 거리(위, 앞).
        Vector3 TopTravel => new Vector3(0, TopRise, Mathf.Lerp(TopReachUpright, TopReachLeaning, ClimbLeaning));

        // 올라서는 중의 골반 자리(모델 기준). 생존자가 지금 어디로 옮겨져 있든 사다리 기준으로 같은 곳이다.
        Vector3 ExitHips(float over, Transform root)
        {
            float move = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.45f, .75f, LadderTop));
            var from = Local(ladder.TopFeet, root);
            var rest = Local(ladder.Landing, root) - from - TopTravel;
            return from + PathAt(exitClips.Path, LadderTop) + (HangHips(over) - HangStart) * (1 - move) + rest * move;
        }

        Vector3 EnterHips(float over, Transform root)
        {
            float move = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.12f, .45f, LadderTop));
            var from = Local(ladder.Landing, root);
            var rest = Local(ladder.TopFeet, root) - from + TopTravel;
            return from + PathAt(enterClips.Path, LadderTop) + (rest + HangHips(over) - HangStart) * move;
        }

        static Vector3 Local(Vector3 point, Transform root)
        {
            var p = root.InverseTransformPoint(point);
            p.x = 0;
            return p;
        }

        Vector3 PathAt(float[][] path, float at) => new Vector3(0,
            Mathf.Lerp(Sample(path[0], at), Sample(path[2], at), ClimbLeaning),
            Mathf.Lerp(Sample(path[1], at), Sample(path[3], at), ClimbLeaning));

        static float Sample(float[] values, float at)
        {
            float x = Mathf.Clamp01(at) * (values.Length - 1);
            int i = Mathf.Min((int)x, values.Length - 2);
            return Mathf.Lerp(values[i], values[i + 1], x - i);
        }

        static readonly float[][] ExitPath =
        {
            new[] { 0.942f, 1.026f, 1.110f, 1.193f, 1.277f, 1.361f, 1.445f, 1.538f, 1.649f, 1.785f, 1.932f, 2.059f, 2.176f, 2.280f, 2.381f, 2.484f, 2.558f, 2.589f, 2.604f, 2.610f, 2.611f },
            new[] { 0.010f, 0.005f, 0.003f, 0.009f, 0.007f, 0.002f, 0.002f, 0.018f, 0.042f, 0.077f, 0.124f, 0.178f, 0.243f, 0.323f, 0.421f, 0.550f, 0.665f, 0.728f, 0.760f, 0.777f, 0.780f },
            new[] { 0.942f, 1.026f, 1.110f, 1.193f, 1.277f, 1.361f, 1.445f, 1.538f, 1.649f, 1.782f, 1.932f, 2.089f, 2.223f, 2.289f, 2.323f, 2.446f, 2.515f, 2.555f, 2.587f, 2.606f, 2.611f },
            new[] { -0.065f, -0.056f, -0.032f, 0.003f, 0.031f, 0.059f, 0.099f, 0.140f, 0.169f, 0.203f, 0.267f, 0.367f, 0.499f, 0.627f, 0.736f, 0.845f, 0.930f, 0.983f, 1.012f, 1.027f, 1.030f },
        };
        static readonly float[][] EnterPath =
        {
            new[] { 0.944f, 0.946f, 0.950f, 0.954f, 0.955f, 0.863f, 0.716f, 0.575f, 0.470f, 0.377f, 0.265f, 0.119f, -0.018f, -0.129f, -0.221f, -0.305f, -0.389f, -0.473f, -0.557f, -0.641f, -0.725f },
            new[] { 0.030f, 0.017f, 0.001f, -0.025f, -0.067f, -0.116f, -0.181f, -0.264f, -0.371f, -0.515f, -0.626f, -0.689f, -0.718f, -0.733f, -0.748f, -0.748f, -0.743f, -0.741f, -0.747f, -0.745f, -0.740f },
            new[] { 0.944f, 0.939f, 0.921f, 0.888f, 0.851f, 0.779f, 0.627f, 0.602f, 0.557f, 0.425f, 0.265f, 0.116f, -0.018f, -0.129f, -0.221f, -0.305f, -0.389f, -0.473f, -0.557f, -0.641f, -0.725f },
            new[] { 0.030f, 0.038f, 0.049f, 0.041f, -0.040f, -0.185f, -0.336f, -0.451f, -0.557f, -0.655f, -0.733f, -0.790f, -0.826f, -0.859f, -0.901f, -0.941f, -0.969f, -0.997f, -1.032f, -1.056f, -1.065f },
        };
    }
}
