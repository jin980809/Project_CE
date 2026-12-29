using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.Hunting
{
    // 생존자 카메라. 우클릭 조준은 모든 시점에서 어깨 너머 시점으로 들어간다.
    // 지금 쓰는 것: 3인칭 백뷰(12/8부터 기본)와 탑뷰, V로 바꾼다(통합기획서 9-2). 쿼터뷰는 코드만 남아 있다(IslandField.ThirdPersonOnly).
    // 쿼터뷰(기획서 7-2·7-5, 기본): 50° 내려다보기, 시야각 35°, 거리 12m 고정(휠은 퀵슬롯). 커서가 보인다.
    //   Alt 누른 채 마우스 좌우로 돌리고, 떼면 가장 가까운 45° 방향에 맞춘다. Alt 누른 채 휠 클릭은 기본값(12m, 북쪽이 화면 위).
    // 3인칭(탑뷰·백뷰): 마우스는 시점만 상하좌우로 돌린다(커서 잠금, Alt 필요 없음). 몸은 WASD로 가는 쪽을 보고, 멈추면 그 방향을 유지한다.
    //   거리 고정(휠은 퀵슬롯).
    // 탑뷰(12/4 기획 변경으로 기본이었다가 12/8에 백뷰가 기본으로 돌아옴): 3인칭과 같은 조작(마우스 좌우 = 시점·몸 방향, 커서 잠금)에서 카메라만 높이 올려 내려다본다.
    //   위아래 각도·거리 고정(휠은 퀵슬롯). 나무가 가려도 카메라를 당기지 않는다(쿼터뷰와 같은 이유).
    // 조준 방식은 아직 확정 전이라 예전 백뷰 조준을 그대로 둔다.
    // IslandField는 ThirdPerson, TopView, Yaw(이동 기준 방향), AimYaw·AimRay(조준), CursorGround(커서가 가리키는 땅)만 쓴다.
    public sealed class FollowCamera
    {
        // 쿼터뷰
        const float QuarterPitch = 50, QuarterFov = 35, QuarterHeight = 1;
        static readonly float[] Distances = { 8, 12, 16 };
        const int DefaultStep = 1;
        // 기본 방향: 북쪽(+Z)이 화면 위.
        const float DefaultYaw = 0, YawStep = 45;
        // Alt 회전 감도(마우스 한 단위당 도)와, 손을 뗀 뒤 45° 방향에 맞추는 속도(도/초).
        const float RotateSpeed = 3, SnapSpeed = 360;
        // 휠로 거리를 바꿀 때 걸리는 시간(초). 갑자기 튀지 않게.
        const float ZoomSeconds = .25f;
        // 3인칭: 낮게 비스듬히 보는 시점.
        const float ThirdPitch = 24, ThirdFov = 50, ThirdHeight = 1.25f, ThirdDistance = 6, ThirdMin = 3.5f, ThirdMax = 12;
        const float OrbitSpeed = 3;
        // 마우스로 올려다볼 수 있는 한계(음수 = 수평보다 위).
        const float MinPitch = -40;
        // 탑뷰: 위에서 내려다보는 시점. 12/4: 62°에서 20° 더 눕혀 42°(앞쪽이 더 멀리 보이게).
        const float TopPitch = 42, TopFov = 45, TopHeight = 1, TopDistance = 15, TopMin = 10, TopMax = 22;
        // 시점을 바꿀 때 걸리는 시간(초).
        const float SwitchSeconds = .4f;
        // 우클릭 조준: 오른쪽 어깨 바로 뒤.
        const float AimFov = 45, AimDistance = 2.2f, AimSpeed = 1.6f, AimStartPitch = 11;
        // 활시위를 당기는 만큼 살짝 줌(시야각을 DrawZoomFov까지 좁힘). 당기거나 놓을 때 화면이 튀지 않게 DrawZoomSeconds에 걸쳐 따라간다.
        const float DrawZoomFov = 36, DrawZoomSeconds = .35f;
        static readonly Vector3 AimShoulder = new Vector3(.68f, 1.6f, 0);
        // 줍는 동안 오른쪽 어깨 뒤로 들어가는 시점. 지금은 꺼 둠(CloseView). 무릎 꿇으면 CloseDrop만큼 낮춘다.
        static readonly Vector3 CloseShoulder = new Vector3(.40f, 1.50f, 0);
        const float CloseDrop = .50f, CloseDistance = 1.20f, ClosePitch = 22, CloseFov = 48;
        const float CloseSeconds = .6f, CloseSwingSeconds = 1.3f;
        const bool CloseView = false;

        // 사다리 놓기(12-14): 백뷰는 내려다봐서 화면 맨 위가 거의 수평이라 높은 벽 끝이 안 보인다. 놓을 자리가 있는 동안
        // 벽 가운데 높이를 덜 내려다보며, 생존자 발부터 꼭대기까지 들어올 만큼 뒤로 물러난다.
        const float TallPitch = 8, TallMargin = .9f, TallMaxDistance = 15, TallSeconds = .5f;
        // 벽을 따라 걸으면 자리가 나타났다 사라졌다 하므로, 사라져도 이만큼(초)은 물러난 채로 둔다. 높이가 바뀌면 이 속도(m/s)로 따라간다.
        const float TallHold = 1f, TallFollow = 8f;
        float tall, tallHeight, tallLeft;
        // 절벽 위에서 아래로 사다리를 놓을 때(12-16): 걸치는 가장자리를 가운데 두고 뒤 위에서 가파르게 내려다보며,
        // 아래 사다리 발까지 들어올 만큼 물러난다. 가장자리 쪽으로 보면 바위에 막히므로 낮게 보지 않는다.
        const float DropPitch = 55, DropReach = 3f, DropPerDepth = 1.1f;
        float drop, dropDepth, dropLeft;
        Vector3 dropEdge;

        // 가림 처리: 생존자 가슴 높이를 본다.
        const float OccludeTargetHeight = 1.2f;
        // 지붕 아래(12-10): 머리 위 CoverHeight m 안에 건축물(기본 레이어)이나 땅이 덮여 있으면 가까운 3인칭으로 들어간다.
        // 나무·바위(장애물 레이어)는 덮개로 치지 않는다(나무 밑에 설 때마다 시점이 바뀌지 않게).
        const float CoverHeight = 7, CoverFrom = 1.6f, IndoorSeconds = .5f;
        const float IndoorDistance = 3, IndoorPitch = 14, IndoorHeight = 1.5f, IndoorFov = 65;
        // 좁은 실내에서는 몸이 화면 가운데를 가려 앞이 안 보였다(12-29 사용자). 오른쪽 어깨 너머로 비켜서 보고,
        // 벽에 막혀 카메라가 몸에 붙을수록 더 비키고 높인다. 오른쪽이 벽이면 그만큼 덜 비킨다.
        const float IndoorSide = .55f, TightSide = .25f, TightLift = .2f, TightDistance = 1.6f;
        // 벽에서 띄우는 거리(m). 통나무 틈·모서리에 화면이 파고들지 않게 굵은 선(CameraRadius)으로도 잰다.
        const float WallGap = .25f, CameraRadius = .18f;
        float side;
        static readonly int CoverMask = 1 | (1 << ProjectCE.Core.WorldLayers.Ground);
        readonly RaycastHit[] coverHits = new RaycastHit[8];
        float indoor;

        readonly Transform player;
        readonly HuntWorld world;
        readonly CameraOccluders occluders;
        readonly SeeThroughHole seeThrough = new SeeThroughHole();
        // 쿼터뷰 상태
        float quarterYaw = DefaultYaw, quarterDistance = Distances[DefaultStep];
        int step = DefaultStep;
        // 3인칭 상태: 카메라 방향, 백뷰의 내려다보는 각·거리, 탑뷰 거리. 몸 방향은 카메라와 따로 논다(IslandField가 정함).
        float thirdYaw, backPitch = ThirdPitch, backDistance = ThirdDistance, topDistance = TopDistance;
        // 0 = 백뷰, 1 = 탑뷰. V로 바꾸는 동안 사이 값.
        float top;
        // 0 = 쿼터뷰, 1 = 3인칭. 바꾸는 동안 사이 값.
        float third;
        float aimYaw, aimPitch = AimStartPitch, reach, close, drawZoom;
        Vector3 focus, aimPivot;

        public Camera View { get; }
        public bool ThirdPerson { get; private set; }
        // 탑뷰. 조작은 3인칭과 같아서 ThirdPerson도 true다.
        public bool TopView { get; private set; }
        // 지붕 아래라 가까운 3인칭으로 들어가 있음(0~1 사이면 들어가는 중).
        public bool Indoor => indoor > .5f;
        // WASD 이동의 기준 방향(도). 쿼터뷰는 화면 위쪽, 3인칭은 카메라가 보는 방향(W = 화면 안쪽).
        public float Yaw => ThirdPerson ? thirdYaw : quarterYaw;
        // 쿼터뷰에서 Alt를 누르고 있어 마우스가 카메라를 돌리는 중.
        public bool Rotating { get; private set; }
        // 조준 방향. 몸과 활이 이쪽을 본다.
        public float AimYaw => aimYaw;
        /// <summary>3인칭에서 기본 각도보다 얼마나 내려다보는지(도, 올려다보면 음수). 각도가 고정된 탑뷰는 0.</summary>
        public float LookDown => TopView && !Indoor ? 0 : backPitch - ThirdPitch;
        public Quaternion AimRotation => Quaternion.Euler(aimPitch, aimYaw, 0);
        // 조준 십자선이 가리키는 선(어깨에서 조준 방향으로). 화면이 아직 어깨 시점으로 다 오지 않았어도 같은 선이다.
        public Ray AimRay => new Ray(aimPivot, AimRotation * Vector3.forward);

        public FollowCamera(Camera view, Transform player, HuntWorld world)
        {
            View = view;
            this.player = player;
            this.world = world;
            occluders = new CameraOccluders(world.ObstacleMask);
            view.orthographic = false;
            view.fieldOfView = QuarterFov;
            reach = quarterDistance;
        }

        // 처음부터 3인칭으로 둔다(전환 연출 없이 바로). 시점을 3인칭으로 고정할 때 쓴다.
        public void StartThird(float bodyYaw)
        {
            ThirdPerson = true;
            third = 1;
            Rotating = false;
            thirdYaw = bodyYaw;
        }

        // 처음부터 탑뷰로 둔다. 3인칭 조작을 그대로 쓰고 높이·각도·거리만 탑뷰 값으로 바꾼다.
        public void StartTop(float bodyYaw)
        {
            StartThird(bodyYaw);
            TopView = true;
            top = 1;
        }

        // 지금 섞인 내려다보는 각과 거리(탑뷰·백뷰 전환 중에는 사이 값).
        float ThirdPitchNow => Mathf.Lerp(backPitch, TopPitch, Mathf.SmoothStep(0, 1, top));
        float ThirdDistanceNow => Mathf.Lerp(backDistance, topDistance, Mathf.SmoothStep(0, 1, top));

        // 조준을 시작할 때 겨누기 시작하는 방향. 3인칭은 몸과 카메라 방향이 다를 수 있어, 화면이 튀지 않게 카메라가 보는 방향에서 시작한다.
        public void StartAim(float bodyYaw)
        {
            aimYaw = ClampAimYaw(ThirdPerson ? thirdYaw : bodyYaw);
            aimPitch = AimStartPitch;
        }

        // 조준 방향을 묶어 둘 가운데 방향과 한쪽 각도(도). 앉아서 쏠 때 허리·팔이 뒤로 꺾이지 않게 쓴다(12-17 플레이테스트).
        bool aimLimited;
        float aimLimitCenter, aimLimitHalf;

        /// <summary>on이면 조준 방향을 center ± half(도) 안으로 묶는다. 매 프레임 불러도 된다.</summary>
        public void LimitAim(bool on, float center, float half)
        {
            aimLimited = on;
            aimLimitCenter = center;
            aimLimitHalf = half;
        }

        float ClampAimYaw(float yaw)
        {
            if (!aimLimited) return yaw;
            return aimLimitCenter + Mathf.Clamp(Mathf.DeltaAngle(aimLimitCenter, yaw), -aimLimitHalf, aimLimitHalf);
        }

        // 조준 중이면 마우스가 조준을 돌리고, 아니면 지금 시점의 조작을 따른다.
        // mouse가 false면(가방 창이 열려 커서를 쓰는 중) 마우스·휠은 무시하고 전환·45° 맞춤만 이어 간다.
        public void Turn(bool aiming, float dt, bool mouse = true)
        {
            var look = mouse ? HuntInput.Look : Vector2.zero;
            if (aiming)
            {
                Rotating = false;
                aimYaw = ClampAimYaw(aimYaw + look.x * AimSpeed);
                aimPitch = Mathf.Clamp(aimPitch - look.y * AimSpeed, -35, 50);
                // 3인칭은 조준을 풀어도 조준하던 방향을 그대로 본다.
                if (ThirdPerson) thirdYaw = aimYaw;
            }
            else if (!mouse) Rotating = false;
            else if (ThirdPerson) TurnThird(look, dt);
            else TurnQuarter(look);
            if (!Rotating) quarterYaw = Mathf.MoveTowardsAngle(quarterYaw, Mathf.Round(quarterYaw / YawStep) * YawStep, SnapSpeed * dt);
            float span = Distances[Distances.Length - 1] - Distances[0];
            quarterDistance = Mathf.MoveTowards(quarterDistance, Distances[step], span / ZoomSeconds * dt);
            third = Mathf.MoveTowards(third, ThirdPerson ? 1 : 0, dt / SwitchSeconds);
            top = Mathf.MoveTowards(top, TopView ? 1 : 0, dt / SwitchSeconds);
        }

        void TurnQuarter(Vector2 look)
        {
            // 휠은 퀵슬롯 바꾸기에 쓴다(12-08). 거리는 기본값(12m) 고정.
            Rotating = HuntInput.RotateHeld;
            if (Rotating && HuntInput.ResetViewPressed)
            {
                step = DefaultStep;
                quarterYaw = DefaultYaw;
            }
            else if (Rotating) quarterYaw += look.x * RotateSpeed;
        }

        // 3인칭(탑뷰·백뷰): 마우스는 시점만 돌린다(Alt 없이). 몸 방향은 바꾸지 않는다 — 몸은 이동할 때 가는 쪽으로 돌고,
        // 멈추면 마지막으로 가던 쪽을 그대로 본다(IslandField.FaceYaw).
        void TurnThird(Vector2 look, float dt)
        {
            Rotating = false;
            // 휠은 퀵슬롯 바꾸기에 쓴다(12-08). 거리는 기본값 고정.
            thirdYaw += look.x * OrbitSpeed;
            // 탑뷰는 내려다보는 각도를 고정한다(마우스 위아래는 쓰지 않음). 지붕 아래에서는 탑뷰여도 위아래로 돌린다(천장 부품을 보려고).
            // 아래 한계 -40: 수평보다 40° 위까지 올려다본다(12-10, 지붕을 회수하려고). 카메라가 땅에 박히면 Follow가 당겨 온다.
            if (!TopView || Indoor) backPitch = Mathf.Clamp(backPitch - look.y * OrbitSpeed, MinPitch, 55);
        }

        // 마우스 커서가 가리키는 곳을 height 높이의 평평한 바닥으로 보고 구한다. 커서가 하늘을 가리키면 false.
        public bool CursorGround(Vector2 screen, float height, out Vector3 point)
        {
            var ray = View.ScreenPointToRay(screen);
            point = default;
            if (ray.direction.y > -.01f) return false;
            point = ray.GetPoint((ray.origin.y - height) / -ray.direction.y);
            return true;
        }

        // 줍는 동안 가까운 시점으로 다가간다(CloseView가 켜져 있을 때만). facing은 줍느라 몸이 도는 방향.
        public void Close(bool picking, Vector3 facing, float dt)
        {
            float swing = Mathf.Abs(Mathf.DeltaAngle(Yaw, Quaternion.LookRotation(facing).eulerAngles.y)) / 180;
            close = Mathf.MoveTowards(close, CloseView && picking ? 1 : 0, dt / Mathf.Lerp(CloseSeconds, CloseSwingSeconds, swing));
        }

        /// <summary>화면에 다 담을 벽의 높이(m, 생존자 발에서부터). 담을 것이 없으면 null. 3인칭 백뷰에서만 쓴다.</summary>
        public float? TallView { get; set; }

        // 담을 벽이 있으면 물러난 정도(tall)와 높이를 그쪽으로 옮긴다.
        void TickTall(float dt)
        {
            if (TallView.HasValue)
            {
                tallHeight = tall <= 0 ? TallView.Value : Mathf.MoveTowards(tallHeight, TallView.Value, TallFollow * dt);
                tallLeft = TallHold;
            }
            else tallLeft -= dt;
            tall = Mathf.MoveTowards(tall, tallLeft > 0 ? 1 : 0, dt / TallSeconds);
            if (DropView.HasValue)
            {
                var (edge, depth) = DropView.Value;
                dropEdge = drop <= 0 ? edge : Vector3.MoveTowards(dropEdge, edge, TallFollow * dt);
                dropDepth = drop <= 0 ? depth : Mathf.MoveTowards(dropDepth, depth, TallFollow * dt);
                dropLeft = TallHold;
            }
            else dropLeft -= dt;
            drop = Mathf.MoveTowards(drop, dropLeft > 0 ? 1 : 0, dt / TallSeconds);
        }

        /// <summary>
        /// 절벽 위에서 아래로 놓을 사다리: 걸치는 가장자리(월드)와 그 아래 사다리 발까지의 깊이(m). 없으면 null. 3인칭 백뷰에서만 쓴다.
        /// </summary>
        public (Vector3 edge, float depth)? DropView { get; set; }

        /// <summary>공중에 떠 있는 동안 뛰어오른 자리의 발 높이. 땅에 있으면 null.</summary>
        public float? JumpBase { get; set; }

        // aimRaised는 활을 든 정도(0~1), kneel은 무릎 꿇은 정도(조준 어깨도 그만큼 낮춘다), facing은 Close와 같다.
        // draw는 활시위를 당긴 정도(0~1). 조준 중 당길수록 살짝 줌이 들어간다.
        public void Follow(float factor, float aimRaised, float kneel, Vector3 facing, float draw = 0)
        {
            float aim = Mathf.SmoothStep(0, 1, aimRaised), mode = Mathf.SmoothStep(0, 1, third);
            // 평소 시점: 쿼터뷰와 3인칭을 전환 정도만큼 섞는다.
            float topMix = Mathf.SmoothStep(0, 1, top);
            float height = Mathf.Lerp(QuarterHeight, Mathf.Lerp(ThirdHeight, TopHeight, topMix), mode);
            float basePitch = Mathf.Lerp(QuarterPitch, ThirdPitchNow, mode), baseYaw = Mathf.LerpAngle(quarterYaw, thirdYaw, mode);
            float baseDistance = Mathf.Lerp(quarterDistance, ThirdDistanceNow, mode), baseFov = Mathf.Lerp(QuarterFov, Mathf.Lerp(ThirdFov, TopFov, topMix), mode);
            TickTall(Time.deltaTime);
            float tallMix = Mathf.SmoothStep(0, 1, tall) * mode * (1 - topMix);
            if (tallMix > 0)
            {
                float half = tallHeight * .5f + TallMargin;
                height = Mathf.Lerp(height, Mathf.Max(height, tallHeight * .5f), tallMix);
                baseDistance = Mathf.Lerp(baseDistance, Mathf.Clamp(half / Mathf.Tan(baseFov * .5f * Mathf.Deg2Rad), baseDistance, TallMaxDistance), tallMix);
                // 각도는 기본값과의 차이만 더해, 마우스로 위아래를 보는 조작은 그대로 먹는다.
                basePitch = Mathf.Max(MinPitch, basePitch + (TallPitch - ThirdPitch) * tallMix);
            }
            float dropMix = Mathf.SmoothStep(0, 1, drop) * mode * (1 - topMix);
            if (dropMix > 0)
            {
                basePitch = Mathf.Lerp(basePitch, Mathf.Max(basePitch, DropPitch), dropMix);
                baseDistance = Mathf.Lerp(baseDistance, Mathf.Clamp(dropDepth * DropPerDepth + DropReach, baseDistance, TallMaxDistance), dropMix);
            }
            // 지붕 아래면 가까운 3인칭(탑뷰여도 낮게 백뷰처럼). 천장·벽에 카메라가 박히지 않게 건축물에도 당겨진다.
            indoor = Mathf.MoveTowards(indoor, Covered() ? 1 : 0, Time.deltaTime / IndoorSeconds);
            float inMix = Mathf.SmoothStep(0, 1, indoor) * mode;
            height = Mathf.Lerp(height, IndoorHeight, inMix);
            // 기본 각도만 낮추고 마우스로 위아래를 보는 만큼은 그대로 더한다(예전에는 실내에서 아래를 볼 수 없었다).
            basePitch = Mathf.Lerp(basePitch, Mathf.Max(MinPitch, backPitch + IndoorPitch - ThirdPitch), inMix);
            baseDistance = Mathf.Lerp(baseDistance, Mathf.Min(baseDistance, IndoorDistance), inMix);
            baseFov = Mathf.Lerp(baseFov, IndoorFov, inMix);
            // 점프하는 동안은 뛰어오른 자리 높이를 기준으로 본다. 카메라가 몸을 따라 오르내리면 화면에서 포물선이 뭉개져
            // 일정한 속도로 떠 있는 것처럼 보이기 때문. 그보다 아래로 떨어지면(턱에서 떨어짐) 따라 내려간다.
            var followAt = player.position;
            if (JumpBase.HasValue) followAt.y = Mathf.Min(followAt.y, JumpBase.Value);
            var focusAt = followAt + Vector3.up * height;
            // 아래로 놓을 사다리를 담는 동안은 몸 대신 걸치는 가장자리(조금 위)를 가운데 둔다.
            if (dropMix > 0) focusAt = Vector3.Lerp(focusAt, dropEdge + Vector3.up * .5f, dropMix);
            focus = Vector3.Lerp(focus, focusAt, factor);
            aimPivot = player.position + Quaternion.Euler(0, aimYaw, 0) * AimShoulder + Vector3.down * (CloseDrop * kneel);
            // 평소 시점과 어깨 시점 사이를 활을 드는 정도만큼 섞는다. 몸 주위를 돌아 들어가는 움직임이 된다.
            var from = Vector3.Lerp(focus, aimPivot, aim);
            float lookPitch = Mathf.Lerp(basePitch, aimPitch, aim), lookYaw = Mathf.LerpAngle(baseYaw, aimYaw, aim);
            float clear = Mathf.Lerp(baseDistance, AimDistance, aim), fov = Mathf.Lerp(baseFov, AimFov, aim);
            drawZoom = Mathf.MoveTowards(drawZoom, Mathf.Clamp01(draw) * aim, Time.deltaTime / DrawZoomSeconds);
            fov = Mathf.Lerp(fov, DrawZoomFov, Mathf.SmoothStep(0, 1, drawZoom));
            if (close > 0)
            {
                float near = Mathf.SmoothStep(0, 1, close);
                var turn = Quaternion.LookRotation(facing);
                var over = player.position + turn * CloseShoulder + Vector3.down * (CloseDrop * kneel);
                from = Vector3.Lerp(from, over, near);
                lookPitch = Mathf.Lerp(lookPitch, ClosePitch, near);
                lookYaw = Mathf.LerpAngle(lookYaw, turn.eulerAngles.y, near);
                clear = Mathf.Lerp(clear, CloseDistance, near);
                fov = Mathf.Lerp(fov, CloseFov, near);
            }
            var rotation = Quaternion.Euler(lookPitch, lookYaw, 0);
            from = StepAside(from, rotation, inMix * (1 - aim) * (1 - close));
            var back = new Ray(from, rotation * Vector3.back);
            // 비탈·언덕이 가리면 바로 당겨 온다. 나무·바위는 3인칭과 어깨 시점에서만 당긴다
            // (쿼터뷰에서는 나무가 자주 걸려 카메라가 튀므로, 기획서대로 나중에 가리는 나무를 반투명으로 처리한다).
            // 탑뷰는 위에서 보므로 나무에 걸려 당겨지면 화면이 튄다. 조준(어깨 시점)할 때만 당긴다.
            float pull = Mathf.Max(Mathf.Max(aim, mode * (1 - topMix)), inMix);
            if (pull > 0 && world.Obstacle(back, out var block, clear)) clear = Mathf.Lerp(clear, Mathf.Max(.6f, block.distance - .25f), pull);
            if (pull > 0 && Building(back, clear, out float wall)) clear = Mathf.Lerp(clear, Mathf.Max(.6f, wall - WallGap), pull);
            if (world.Ground(back, out block, clear)) clear = Mathf.Max(.6f, block.distance - .25f);
            reach = clear < reach ? clear : Mathf.Lerp(reach, clear, factor);
            View.fieldOfView = fov;
            View.transform.SetPositionAndRotation(back.GetPoint(reach), rotation * ShakeNow(Time.deltaTime));
            var eye = View.transform.position;
            var target = player.position + Vector3.up * OccludeTargetHeight;
            occluders.Update(eye, target, player);
            seeThrough.Update(View, target, aim);
        }

        // ---- 타격 흔들림(12-23): 근접 무기로 맞힌 순간 화면을 아주 조금, 짧게 흔든다. 조준 방향(AimRotation)은 건드리지 않는다.
        const float ShakeSeconds = .18f;
        float shakeLeft, shakeDegrees;

        /// <summary>degrees만큼 화면을 흔든다.</summary>
        public void Shake(float degrees)
        {
            shakeLeft = ShakeSeconds;
            shakeDegrees = degrees;
        }

        Quaternion ShakeNow(float dt)
        {
            if (shakeLeft <= 0) return Quaternion.identity;
            shakeLeft -= dt;
            float left = Mathf.Clamp01(shakeLeft / ShakeSeconds), gone = ShakeSeconds - shakeLeft, size = shakeDegrees * left * left;
            return Quaternion.Euler(Mathf.Cos(gone * 70) * size, Mathf.Sin(gone * 55) * size * .7f, 0);
        }

        // 실내에서 보는 점을 어깨 너머로 옮긴다. weight 0이면 그대로.
        Vector3 StepAside(Vector3 from, Quaternion rotation, float weight)
        {
            float want = 0, lift = 0;
            if (weight > 0)
            {
                // 지난 프레임에 카메라가 벽에 얼마나 눌려 있었는지로 정한다.
                float tight = 1 - Mathf.InverseLerp(.6f, TightDistance, reach);
                want = (IndoorSide + TightSide * tight) * weight;
                lift = TightLift * tight * weight;
                if (Building(new Ray(from, Vector3.up), lift + WallGap, out float roof)) lift = Mathf.Max(0, roof - WallGap);
                if (Building(new Ray(from, rotation * Vector3.right), want + WallGap, out float wall)) want = Mathf.Max(0, wall - WallGap);
            }
            // 벽이 가까우면 바로 줄이고, 넓어질 때는 천천히 비켜선다.
            side = want < side ? want : Mathf.MoveTowards(side, want, Time.deltaTime * 1.5f);
            return from + rotation * Vector3.right * side + Vector3.up * lift;
        }

        // 머리 위가 덮였는지: 건축물(기본 레이어의 움직이지 않는 것)이나 땅. 사람·동물·들고 있는 물건은 빼고.
        bool Covered()
        {
            var from = player.position + Vector3.up * CoverFrom;
            int count = Physics.RaycastNonAlloc(from, Vector3.up, coverHits, CoverHeight, CoverMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (Solid(coverHits[i].collider)) return true;
            return false;
        }

        // 카메라 쪽 선에 걸리는 가장 가까운 건축물(기본 레이어의 움직이지 않는 것) 거리.
        bool Building(Ray ray, float distance, out float hitDistance)
        {
            hitDistance = distance;
            bool any = false;
            int count = Physics.RaycastNonAlloc(ray, coverHits, distance, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!Solid(coverHits[i].collider) || coverHits[i].distance >= hitDistance) continue;
                hitDistance = coverHits[i].distance;
                any = true;
            }
            // 가는 선은 통나무 틈으로 빠져나간다. 굵은 선으로 한 번 더 재되, 시작부터 겹친 것(거리 0)은 건너뛴다.
            // 굵은 선은 벽에 반지름만큼 일찍 닿으므로, 가는 선과 같은 뜻(벽까지의 거리)이 되게 반지름을 더한다.
            count = Physics.SphereCastNonAlloc(ray, CameraRadius, coverHits, distance, 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                float at = coverHits[i].distance + CameraRadius;
                if (coverHits[i].distance <= 0 || at >= hitDistance || !Solid(coverHits[i].collider)) continue;
                hitDistance = at;
                any = true;
            }
            return any;
        }

        bool Solid(Collider hit) =>
            hit != null && !hit.transform.IsChildOf(player) && hit.attachedRigidbody == null && !(hit is CharacterController)
            && hit.GetComponentInParent<CharacterController>() == null && hit.GetComponentInParent<Animator>() == null;

        // 원형 투시를 끈다(IslandField가 없어질 때).
        public void Dispose() => SeeThroughHole.Off();
    }

    // 생존자 둘레 원형 투시(V-02). BK 잎 셰이더(BK/Vegetation Leaves)에 넣은 CE_SeeThroughClip이 읽는 전역값을 매 프레임 넘긴다.
    // 화면에서 생존자 가슴을 중심으로 한 원 안에서, 생존자보다 카메라 쪽에 있는 잎만 디더로 성기게 만든다. 줄기·가지(BK/Vegetation Trunk)는 그대로 보인다.
    // 지형 나무(야자수)처럼 오브젝트가 아니라 숨길 수 없는 것도, 줄기에서 먼 잎이 가리는 것도 같이 해결된다. 그림자는 남는다.
    sealed class SeeThroughHole
    {
        static readonly int CenterId = Shader.PropertyToID("_CE_SeeThrough");
        static readonly int ParamsId = Shader.PropertyToID("_CE_SeeThroughParams");
        // 구멍 반지름(월드 m). 화면 크기로 바꿔 넘기므로 탑뷰·백뷰 어디서든 생존자 둘레 같은 넓이가 뚫린다.
        const float WorldRadius = 2.2f;
        // 화면 높이 대비 반지름 한계(너무 가깝거나 멀 때).
        const float MinScreen = .08f, MaxScreen = .35f;
        // 생존자보다 이만큼(m) 앞에 있는 것부터 뚫는다. 생존자 바로 옆 풀·잎까지 지우지 않게.
        const float Front = 1f;
        // 가운데에서 버리는 픽셀 비율(1이면 완전히 뚫림)과 가장자리 부드러움(반지름 대비).
        const float Strength = .85f, Soft = .45f;

        // aim: 활을 든 정도(0~1). 어깨 시점에서는 앞의 나무가 과녁을 가리는 게 맞아서 그만큼 줄인다.
        public void Update(Camera view, Vector3 target, float aim)
        {
            var viewport = view.WorldToViewportPoint(target);
            float strength = Strength * (1 - aim);
            if (viewport.z <= .1f || strength <= 0)
            {
                Off();
                return;
            }
            float screenHeight = 2 * viewport.z * Mathf.Tan(view.fieldOfView * .5f * Mathf.Deg2Rad);
            float radius = Mathf.Clamp(WorldRadius / screenHeight, MinScreen, MaxScreen);
            Shader.SetGlobalVector(CenterId, new Vector4(viewport.x, viewport.y, view.aspect, radius));
            Shader.SetGlobalVector(ParamsId, new Vector4(viewport.z, Front, strength, Soft));
        }

        // 끈다(반지름 0). 전역값은 Play가 끝나도 에디터에 남으므로 IslandField가 없어질 때 꼭 부른다.
        public static void Off() => Shader.SetGlobalVector(CenterId, Vector4.zero);

        // 이 렌더러가 투시를 지원하는 셰이더(BK/Vegetation …)를 쓰는지. 첫 머티리얼만 본다(할당 없이).
        public static bool Handles(Renderer renderer)
        {
            var material = renderer.sharedMaterial;
            return material != null && material.shader != null && material.shader.name.StartsWith("BK/Vegetation", System.StringComparison.Ordinal);
        }
    }

    // 카메라와 생존자 사이를 가리는 나무의 잎을 숨긴다(통합기획서 9-2 가림 처리, V-02).
    // 잎만 숨기고 줄기·바위·기장 등은 그대로 보인다(12-23 사용자). 대부분의 나무는 원형 투시(SeeThroughHole)가 잎을 뚫으므로,
    // 여기서는 그 셰이더를 쓰지 않는 바나나 나무·큰 나무의 잎만 맡는다.
    // 카메라에서 생존자 가슴 쪽으로 스피어캐스트를 쏘아 걸린 나무의 잎 렌더러를 그림자만 남기고 숨기고, 더 이상 걸리지 않으면 되돌린다.
    sealed class CameraOccluders
    {
        // 스피어 반지름(m). 생존자 몸이 조금이라도 가려지면 숨길 만큼.
        const float Radius = .5f;
        // 이보다 큰 렌더러(여러 나무를 합친 섬 메시 등)나 렌더러가 너무 많은 묶음은 숨기지 않는다. 섬 전체가 사라지지 않게.
        const float MaxSize = 30;
        const int MaxRenderers = 40;

        readonly int mask;
        readonly RaycastHit[] hits = new RaycastHit[32];
        readonly Dictionary<Renderer, ShadowCastingMode> hidden = new Dictionary<Renderer, ShadowCastingMode>();
        readonly HashSet<Renderer> seen = new HashSet<Renderer>();
        readonly List<Renderer> restore = new List<Renderer>();
        readonly List<Renderer> found = new List<Renderer>();
        // 재질 이름은 읽을 때마다 문자열이 새로 생겨, 잎인지를 재질마다 한 번만 본다.
        readonly Dictionary<Material, bool> leaves = new Dictionary<Material, bool>();

        public CameraOccluders(int mask) => this.mask = mask;

        public void Update(Vector3 from, Vector3 to, Transform player)
        {
            seen.Clear();
            var line = to - from;
            float distance = line.magnitude - Radius;
            if (distance > 0)
            {
                int count = Physics.SphereCastNonAlloc(from, Radius, line.normalized, hits, distance, mask, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                    if (!hits[i].collider.transform.IsChildOf(player)) Collect(hits[i].collider.transform);
            }
            restore.Clear();
            foreach (var pair in hidden)
                if (!seen.Contains(pair.Key)) restore.Add(pair.Key);
            foreach (var renderer in restore)
            {
                if (renderer != null) renderer.shadowCastingMode = hidden[renderer];
                hidden.Remove(renderer);
            }
        }

        void Collect(Transform part)
        {
            Root(part).GetComponentsInChildren(false, found);
            if (found.Count > MaxRenderers) return;
            foreach (var renderer in found)
            {
                if (renderer.bounds.size.magnitude > MaxSize) continue;
                // BK 식물의 잎은 원형 투시(SeeThroughHole)가 뚫는다.
                if (!Leaf(renderer) || SeeThroughHole.Handles(renderer)) continue;
                seen.Add(renderer);
                if (hidden.ContainsKey(renderer)) continue;
                hidden.Add(renderer, renderer.shadowCastingMode);
                renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
        }

        // 잎은 줄기와 따로 된 렌더러이고 재질 이름에 Leaf·Leaves가 들어간다(CE_Musa_Leaves, GT_Leaf).
        bool Leaf(Renderer renderer)
        {
            var material = renderer.sharedMaterial;
            if (material == null) return false;
            if (!leaves.TryGetValue(material, out bool leaf))
                leaves[material] = leaf = material.name.Contains("Leaf") || material.name.Contains("Leaves");
            return leaf;
        }

        // 섬 생성기는 배치한 오브젝트 전체를 장애물 레이어로 둔다. 같은 레이어인 부모까지 올라가면 나무 하나(줄기+잎)가 된다.
        static Transform Root(Transform part)
        {
            int layer = part.gameObject.layer;
            while (part.parent != null && part.parent.gameObject.layer == layer) part = part.parent;
            return part;
        }
    }
}
