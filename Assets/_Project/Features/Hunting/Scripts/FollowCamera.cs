using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.Hunting
{
    // 생존자 카메라. 우클릭 조준은 모든 시점에서 어깨 너머 시점으로 들어간다.
    // 지금 쓰는 것: 탑뷰(기본)와 3인칭 백뷰, V로 바꾼다(통합기획서 9-2). 쿼터뷰는 코드만 남아 있다(IslandField.ThirdPersonOnly).
    // 쿼터뷰(기획서 7-2·7-5, 기본): 50° 내려다보기, 시야각 35°, 휠로 8/12/16m 3단계. 커서가 보인다.
    //   Alt 누른 채 마우스 좌우로 돌리고, 떼면 가장 가까운 45° 방향에 맞춘다. Alt 누른 채 휠 클릭은 기본값(12m, 북쪽이 화면 위).
    // 3인칭: 마우스로 시점을 상하좌우로 돌리고 몸·이동 방향도 같이 돈다(커서 잠금). Alt를 누르는 동안은 시점만 돌아 둘러본다.
    //   휠로 거리 3.5~12m.
    // 탑뷰(12/4 기획 변경, 기본): 3인칭과 같은 조작(마우스 좌우 = 시점·몸 방향, 커서 잠금)에서 카메라만 높이 올려 내려다본다.
    //   위아래 각도는 고정, 휠로 거리 10~22m. 나무가 가려도 카메라를 당기지 않는다(쿼터뷰와 같은 이유).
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
        // 탑뷰: 위에서 내려다보는 시점. 12/4: 62°에서 20° 더 눕혀 42°(앞쪽이 더 멀리 보이게).
        const float TopPitch = 42, TopFov = 45, TopHeight = 1, TopDistance = 15, TopMin = 10, TopMax = 22;
        // Alt 둘러보기를 끝냈을 때 시점이 몸 방향으로 돌아오는 속도(도/초).
        const float FreeLookReturn = 540;
        // 시점을 바꿀 때 걸리는 시간(초).
        const float SwitchSeconds = .4f;
        // 우클릭 조준: 오른쪽 어깨 바로 뒤.
        const float AimFov = 45, AimDistance = 2.2f, AimSpeed = 1.6f, AimStartPitch = 11;
        static readonly Vector3 AimShoulder = new Vector3(.68f, 1.6f, 0);
        // 줍는 동안 오른쪽 어깨 뒤로 들어가는 시점. 지금은 꺼 둠(CloseView). 무릎 꿇으면 CloseDrop만큼 낮춘다.
        static readonly Vector3 CloseShoulder = new Vector3(.40f, 1.50f, 0);
        const float CloseDrop = .50f, CloseDistance = 1.20f, ClosePitch = 22, CloseFov = 48;
        const float CloseSeconds = .6f, CloseSwingSeconds = 1.3f;
        const bool CloseView = false;

        // 가림 처리: 생존자 가슴 높이를 본다.
        const float OccludeTargetHeight = 1.2f;

        readonly Transform player;
        readonly HuntWorld world;
        readonly CameraOccluders occluders;
        readonly TerrainTreeOccluders terrainTrees = new TerrainTreeOccluders();
        // 쿼터뷰 상태
        float quarterYaw = DefaultYaw, quarterDistance = Distances[DefaultStep];
        int step = DefaultStep;
        // 3인칭 상태: 카메라 방향, 몸·이동 방향(Alt 둘러보기 중에만 다름), 백뷰의 내려다보는 각·거리, 탑뷰 거리
        float thirdYaw, heading, backPitch = ThirdPitch, backDistance = ThirdDistance, topDistance = TopDistance;
        // 0 = 백뷰, 1 = 탑뷰. V로 바꾸는 동안 사이 값.
        float top;
        bool freeLook;
        // 0 = 쿼터뷰, 1 = 3인칭. 바꾸는 동안 사이 값.
        float third;
        float aimYaw, aimPitch = AimStartPitch, reach, close;
        Vector3 focus, aimPivot;

        public Camera View { get; }
        public bool ThirdPerson { get; private set; }
        // 탑뷰. 조작은 3인칭과 같아서 ThirdPerson도 true다.
        public bool TopView { get; private set; }
        // WASD 이동의 기준 방향(도). 쿼터뷰는 화면 위쪽, 3인칭은 몸 방향.
        public float Yaw => ThirdPerson ? heading : quarterYaw;
        // 쿼터뷰에서 Alt를 누르고 있어 마우스가 카메라를 돌리는 중.
        public bool Rotating { get; private set; }
        // 조준 방향. 몸과 활이 이쪽을 본다.
        public float AimYaw => aimYaw;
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

        // 쿼터뷰 ↔ 3인칭. 3인칭으로 갈 때는 몸 뒤에서 시작한다.
        public void Toggle(float bodyYaw)
        {
            ThirdPerson = !ThirdPerson;
            Rotating = false;
            freeLook = false;
            if (ThirdPerson) thirdYaw = heading = bodyYaw;
        }

        // 처음부터 3인칭으로 둔다(전환 연출 없이 바로). 시점을 3인칭으로 고정할 때 쓴다.
        public void StartThird(float bodyYaw)
        {
            ThirdPerson = true;
            third = 1;
            Rotating = false;
            freeLook = false;
            thirdYaw = heading = bodyYaw;
        }

        // 처음부터 탑뷰로 둔다. 3인칭 조작을 그대로 쓰고 높이·각도·거리만 탑뷰 값으로 바꾼다.
        public void StartTop(float bodyYaw)
        {
            StartThird(bodyYaw);
            TopView = true;
            top = 1;
        }

        // 탑뷰 ↔ 3인칭 백뷰(통합기획서 9-2: 탑뷰로 진행하고, 문제가 생기면 백뷰로 바꾼다). 조작은 둘 다 3인칭과 같다.
        public void ToggleTopBack()
        {
            TopView = !TopView;
            freeLook = false;
        }

        // 지금 섞인 내려다보는 각과 거리(탑뷰·백뷰 전환 중에는 사이 값).
        float ThirdPitchNow => Mathf.Lerp(backPitch, TopPitch, Mathf.SmoothStep(0, 1, top));
        float ThirdDistanceNow => Mathf.Lerp(backDistance, topDistance, Mathf.SmoothStep(0, 1, top));

        // 조준을 시작할 때, 지금 몸이 보는 방향에서 겨누기 시작한다.
        public void StartAim(float bodyYaw)
        {
            aimYaw = bodyYaw;
            aimPitch = AimStartPitch;
        }

        // 조준 중이면 마우스가 조준을 돌리고, 아니면 지금 시점의 조작을 따른다.
        // mouse가 false면(가방 창이 열려 커서를 쓰는 중) 마우스·휠은 무시하고 전환·45° 맞춤만 이어 간다.
        public void Turn(bool aiming, float dt, bool mouse = true)
        {
            var look = mouse ? HuntInput.Look : Vector2.zero;
            if (aiming)
            {
                Rotating = false;
                freeLook = false;
                aimYaw += look.x * AimSpeed;
                aimPitch = Mathf.Clamp(aimPitch - look.y * AimSpeed, -35, 50);
                // 3인칭은 조준을 풀어도 조준하던 방향을 그대로 본다.
                if (ThirdPerson) thirdYaw = heading = aimYaw;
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
            float scroll = HuntInput.Scroll;
            if (scroll > 0) step = Mathf.Max(0, step - 1);
            else if (scroll < 0) step = Mathf.Min(Distances.Length - 1, step + 1);
            Rotating = HuntInput.RotateHeld;
            if (Rotating && HuntInput.ResetViewPressed)
            {
                step = DefaultStep;
                quarterYaw = DefaultYaw;
            }
            else if (Rotating) quarterYaw += look.x * RotateSpeed;
        }

        // 예전 3인칭 시점: 마우스를 움직이면 시점과 몸 방향이 같이 돈다. Alt를 누르는 동안은 시점만 돌고, 떼면 몸 방향으로 돌아온다.
        void TurnThird(Vector2 look, float dt)
        {
            Rotating = false;
            if (TopView) topDistance = Mathf.Clamp(topDistance - HuntInput.Scroll * 1.5f, TopMin, TopMax);
            else backDistance = Mathf.Clamp(backDistance - HuntInput.Scroll * .6f, ThirdMin, ThirdMax);
            thirdYaw += look.x * OrbitSpeed;
            // 탑뷰는 내려다보는 각도를 고정한다(마우스 위아래는 쓰지 않음).
            if (!TopView) backPitch = Mathf.Clamp(backPitch - look.y * OrbitSpeed, 10, 55);
            if (HuntInput.RotateHeld)
            {
                freeLook = true;
                return;
            }
            if (freeLook)
            {
                // 돌아오는 동안 움직인 마우스는 몸 방향에도 더해, 손을 떼자마자 돌려도 어색하지 않게 한다.
                heading += look.x * OrbitSpeed;
                thirdYaw = Mathf.MoveTowardsAngle(thirdYaw, heading, FreeLookReturn * dt);
                if (Mathf.Abs(Mathf.DeltaAngle(thirdYaw, heading)) > .5f) return;
                freeLook = false;
            }
            heading = thirdYaw;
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

        // aimRaised는 활을 든 정도(0~1), kneel은 무릎 꿇은 정도(조준 어깨도 그만큼 낮춘다), facing은 Close와 같다.
        public void Follow(float factor, float aimRaised, float kneel, Vector3 facing)
        {
            float aim = Mathf.SmoothStep(0, 1, aimRaised), mode = Mathf.SmoothStep(0, 1, third);
            // 평소 시점: 쿼터뷰와 3인칭을 전환 정도만큼 섞는다.
            float topMix = Mathf.SmoothStep(0, 1, top);
            float height = Mathf.Lerp(QuarterHeight, Mathf.Lerp(ThirdHeight, TopHeight, topMix), mode);
            float basePitch = Mathf.Lerp(QuarterPitch, ThirdPitchNow, mode), baseYaw = Mathf.LerpAngle(quarterYaw, thirdYaw, mode);
            float baseDistance = Mathf.Lerp(quarterDistance, ThirdDistanceNow, mode), baseFov = Mathf.Lerp(QuarterFov, Mathf.Lerp(ThirdFov, TopFov, topMix), mode);
            focus = Vector3.Lerp(focus, player.position + Vector3.up * height, factor);
            aimPivot = player.position + Quaternion.Euler(0, aimYaw, 0) * AimShoulder + Vector3.down * (CloseDrop * kneel);
            // 평소 시점과 어깨 시점 사이를 활을 드는 정도만큼 섞는다. 몸 주위를 돌아 들어가는 움직임이 된다.
            var from = Vector3.Lerp(focus, aimPivot, aim);
            float lookPitch = Mathf.Lerp(basePitch, aimPitch, aim), lookYaw = Mathf.LerpAngle(baseYaw, aimYaw, aim);
            float clear = Mathf.Lerp(baseDistance, AimDistance, aim), fov = Mathf.Lerp(baseFov, AimFov, aim);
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
            var back = new Ray(from, rotation * Vector3.back);
            // 비탈·언덕이 가리면 바로 당겨 온다. 나무·바위는 3인칭과 어깨 시점에서만 당긴다
            // (쿼터뷰에서는 나무가 자주 걸려 카메라가 튀므로, 기획서대로 나중에 가리는 나무를 반투명으로 처리한다).
            // 탑뷰는 위에서 보므로 나무에 걸려 당겨지면 화면이 튄다. 조준(어깨 시점)할 때만 당긴다.
            float pull = Mathf.Max(aim, mode * (1 - topMix));
            if (pull > 0 && world.Obstacle(back, out var block, clear)) clear = Mathf.Lerp(clear, Mathf.Max(.6f, block.distance - .25f), pull);
            if (world.Ground(back, out block, clear)) clear = Mathf.Max(.6f, block.distance - .25f);
            reach = clear < reach ? clear : Mathf.Lerp(reach, clear, factor);
            View.fieldOfView = fov;
            View.transform.SetPositionAndRotation(back.GetPoint(reach), rotation);
            var eye = View.transform.position;
            var target = player.position + Vector3.up * OccludeTargetHeight;
            occluders.Update(eye, target, player);
            terrainTrees.Update(eye, target);
        }

        // 숨겼던 나무를 모두 되돌린다(IslandField가 없어질 때).
        public void Dispose() => terrainTrees.RestoreAll();
    }

    // 지형(Terrain)에 심은 나무(야자수 등)는 게임 오브젝트가 아니라서 렌더러로 숨길 수 없다.
    // 카메라→생존자 선분 근처의 지형 나무를 크기 0으로 바꿔 숨기고, 벗어나면 원래 크기로 되돌린다(V-02).
    // 나무 모양은 프로토타입 메시 크기로 세운 원기둥으로 어림한다. 숨긴 동안은 그 나무 충돌도 잠깐 빠질 수 있다.
    // 에디터에서 섬을 미리 구워 저장한 지형 데이터는 에셋이라, 바꾸면 Play를 끝내도 남는다. 그래서 에디터에서는 복사본을 쓴다.
    sealed class TerrainTreeOccluders
    {
        // 선분을 몇 점으로 나눠 검사할지, 나무 둘레에 더하는 여유(m), 걸리지 않은 뒤 되돌리기까지 기다리는 시간(초, 깜빡임 방지).
        const int Samples = 16;
        const float Margin = .5f, HoldSeconds = .3f;
        // 프로토타입 크기를 못 구했을 때 쓰는 나무 크기(m).
        const float FallbackRadius = 3, FallbackHeight = 8;

        Terrain terrain;
        TerrainData data;
        TreeInstance[] trees;
        float[] protoRadius, protoHeight;
        bool prepared;
        readonly Dictionary<int, TreeInstance> hidden = new Dictionary<int, TreeInstance>();
        readonly Dictionary<int, float> lastSeen = new Dictionary<int, float>();
        readonly List<int> restore = new List<int>();
        readonly Vector3[] points = new Vector3[Samples + 1];

        void Prepare()
        {
            // 섬을 Play 중에 만드는 씬은 지형이 늦게 생길 수 있어서, 찾을 때까지 매 프레임 다시 본다.
            terrain = Terrain.activeTerrain;
            if (terrain == null || terrain.terrainData == null) return;
            prepared = true;
            data = terrain.terrainData;
#if UNITY_EDITOR
            if (UnityEditor.EditorUtility.IsPersistent(data))
            {
                data = Object.Instantiate(data);
                terrain.terrainData = data;
                var collider = terrain.GetComponent<TerrainCollider>();
                if (collider != null) collider.terrainData = data;
            }
#endif
            trees = data.treeInstances;
            var prototypes = data.treePrototypes;
            protoRadius = new float[prototypes.Length];
            protoHeight = new float[prototypes.Length];
            for (int i = 0; i < prototypes.Length; i++) Measure(prototypes[i].prefab, out protoRadius[i], out protoHeight[i]);
        }

        // 프리팹 메시들의 크기로 나무 반지름(가로 절반)과 높이를 구한다.
        static void Measure(GameObject prefab, out float radius, out float height)
        {
            radius = FallbackRadius;
            height = FallbackHeight;
            if (prefab == null) return;
            bool any = false;
            var box = new Bounds();
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (filter.sharedMesh == null) continue;
                var local = filter.sharedMesh.bounds;
                var matrix = prefab.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var min = matrix.MultiplyPoint3x4(local.min);
                var max = matrix.MultiplyPoint3x4(local.max);
                var part = new Bounds((min + max) * .5f, Vector3.zero);
                part.Encapsulate(min);
                part.Encapsulate(max);
                if (any) box.Encapsulate(part);
                else box = part;
                any = true;
            }
            if (!any) return;
            radius = Mathf.Max(box.extents.x, box.extents.z);
            height = Mathf.Max(1, box.max.y);
        }

        public void Update(Vector3 from, Vector3 to)
        {
            if (!prepared) Prepare();
            if (data == null || trees == null || trees.Length == 0) return;
            float now = Time.time;
            for (int i = 0; i <= Samples; i++) points[i] = Vector3.Lerp(from, to, i / (float)Samples);
            var origin = terrain.GetPosition();
            var size = data.size;
            float minX = Mathf.Min(from.x, to.x), maxX = Mathf.Max(from.x, to.x), minZ = Mathf.Min(from.z, to.z), maxZ = Mathf.Max(from.z, to.z);
            for (int t = 0; t < trees.Length; t++)
            {
                var tree = trees[t];
                int proto = tree.prototypeIndex;
                float radius = (proto < protoRadius.Length ? protoRadius[proto] : FallbackRadius) * tree.widthScale + Margin;
                var foot = origin + Vector3.Scale(tree.position, size);
                // 선분을 둘러싼 상자 밖이면 바로 건너뛴다.
                if (foot.x + radius < minX || foot.x - radius > maxX || foot.z + radius < minZ || foot.z - radius > maxZ) continue;
                float top = foot.y + (proto < protoHeight.Length ? protoHeight[proto] : FallbackHeight) * tree.heightScale;
                if (!Blocks(foot, top, radius)) continue;
                lastSeen[t] = now;
                if (hidden.ContainsKey(t)) continue;
                hidden.Add(t, tree);
                tree.widthScale = tree.heightScale = 0;
                data.SetTreeInstance(t, tree);
            }
            restore.Clear();
            foreach (var pair in hidden)
                if (!lastSeen.TryGetValue(pair.Key, out float seen) || now - seen > HoldSeconds) restore.Add(pair.Key);
            foreach (int t in restore) Restore(t);
        }

        // 선분 위의 점 하나라도 나무 원기둥(밑동~꼭대기, 반지름) 안에 있으면 가린다. 생존자 바로 곁 끝점은 빼서 서 있는 나무 옆에서 늘 사라지지 않게 한다.
        bool Blocks(Vector3 foot, float top, float radius)
        {
            float radius2 = radius * radius;
            for (int i = 0; i < Samples; i++)
            {
                var p = points[i];
                if (p.y < foot.y || p.y > top) continue;
                float dx = p.x - foot.x, dz = p.z - foot.z;
                if (dx * dx + dz * dz <= radius2) return true;
            }
            return false;
        }

        void Restore(int index)
        {
            if (data != null && hidden.TryGetValue(index, out var original)) data.SetTreeInstance(index, original);
            hidden.Remove(index);
            lastSeen.Remove(index);
        }

        public void RestoreAll()
        {
            restore.Clear();
            restore.AddRange(hidden.Keys);
            foreach (int t in restore) Restore(t);
        }
    }

    // 카메라와 생존자 사이를 가리는 나무·바위를 숨긴다(통합기획서 9-2 가림 처리, V-02).
    // 카메라에서 생존자 가슴 쪽으로 스피어캐스트를 쏘아 걸린 장애물 하나(배치된 오브젝트 단위)의 렌더러를 그림자만 남기고 숨기고,
    // 더 이상 걸리지 않으면 되돌린다. 반투명 처리는 URP 머티리얼을 바꿔야 해서 일단 숨기기로 한다.
    // 건축물·동물은 기본 레이어에 생존자와 섞여 있어서 아직 숨기지 않는다.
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
                seen.Add(renderer);
                if (hidden.ContainsKey(renderer)) continue;
                hidden.Add(renderer, renderer.shadowCastingMode);
                renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
            }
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
