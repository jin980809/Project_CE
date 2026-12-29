using System.Linq;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 손에 드는 나무 낚시대(12-08). 모양(대·줄·찌·걸린 물고기)만 맡고, 던지기·입질·낚기 판정은 IslandField(낚시대 낚시)가 한다.
    // - 대는 오른손에 손잡이 끝 가까이를 쥔다. 낚시 클립이 도는 동안은 오른 주먹 방향(엄지·검지 쪽)을 따르고, 아니면 앞으로 비스듬히 세워 든다.
    // - 줄은 대 끝에서 찌까지(던지기 전에는 대 끝에 짧게 늘어진 찌). 느슨하게 아래로 처진다.
    // - 찌는 물 위에서 천천히 출렁이고, 입질이 오면 물속으로 쑥쑥 들어간다. 걸린 물고기는 찌 아래에 매달려 올라온다.
    // 가져온 뼈대가 100배 크기라 손의 자식으로 두지 않고, 매 프레임 손 위치로 옮긴다(횃불·창과 같은 방식).
    public sealed class SurvivorRod : System.IDisposable
    {
        // 대 길이, 쥐는 곳(손잡이 끝에서), 평소 세우는 각도(수평에서 위로, 도), 줄을 감아 둔 길이(m).
        const float Length = 2.1f, Grip = .2f, CarryRaise = 55, HangLine = .35f;
        // 줄 처짐(줄 길이에 대한 비율), 줄 마디 수, 찌 출렁임 높이(m)·입질 때 잠기는 깊이(m).
        const float Sag = .08f;
        const int LineSegments = 14;
        const float Bob = .015f, BiteDip = .06f;
        // 대 방향이 손을 따라가는 빠르기(클 수록 바로).
        const float Follow = 18;
        // 걸린 물고기 크기(바다 물고기 기본 크기 대비).
        const float CaughtScale = .8f;

        readonly Transform rod, bobber, fish;
        readonly Transform rodTip, floatTie;
        readonly Vector3 gripOffset;
        readonly LineRenderer line;
        readonly Mesh rodMesh, bobberMesh, fishMesh;
        readonly Vector3[] points = new Vector3[LineSegments + 1];
        float clock;
        Vector3 shownDir = Vector3.forward;
        bool shownFresh = true;

        public SurvivorRod(Transform parent, Material paint)
        {
            var pole = WorldPropModels.Load("fishing_pole");
            if (pole != null)
            {
                rod = new GameObject("Fishing rod").transform;
                rod.SetParent(parent, false);
                var model = WorldPropModels.Create(pole, rod);
                var grip = Anchor(model, "RodGrip");
                rodTip = Anchor(model, "RodTip");
                if (grip != null && rodTip != null)
                {
                    var gripToTip = rod.InverseTransformVector(rodTip.position - grip.position);
                    var modelToRod = Quaternion.FromToRotation(gripToTip, Vector3.forward);
                    var bend = Anchor(model, "RodBend");
                    if (bend != null)
                    {
                        var gripToBend = rod.InverseTransformVector(bend.position - grip.position);
                        var arch = Vector3.ProjectOnPlane(gripToBend, gripToTip);
                        // 중간이 위로 볼록하면 마지막 구간은 아래로 꺾여 찌 쪽을 향한다.
                        if (arch.sqrMagnitude > .000001f)
                            modelToRod = Quaternion.Inverse(Quaternion.LookRotation(gripToTip, arch));
                    }
                    model.localRotation = modelToRod * model.localRotation;
                    model.localPosition -= rod.InverseTransformPoint(grip.position);
                    // 가져온 모델은 손을 쥐는 위치가 부모 원점이다.
                    gripOffset = Vector3.zero;
                }
                else gripOffset = Vector3.forward * Grip;
            }
            if (rod == null)
            {
                var s = new TreeCritters.Sculpt();
                var wood = new Color(.52f, .38f, .22f);
                var wrap = new Color(.7f, .62f, .45f);
                // 대(로컬 +z로 뻗음): 굵은 손잡이에서 끝으로 가늘어지고, 손잡이에 감은 끈.
                s.Cone(Vector3.zero, new Vector3(0, 0, Length), .022f, wood, 5);
                s.Blob(new Vector3(0, 0, Grip), new Vector3(.028f, .028f, .12f), wrap, 5, 3);
                rodMesh = s.Build("Fishing rod");
                rod = Part("Fishing rod", rodMesh, parent, paint);
                gripOffset = Vector3.forward * Grip;
            }

            bobber = WorldPropModels.Create("fishing_float", parent);
            if (bobber == null)
            {
                var b = new TreeCritters.Sculpt();
                // 찌: 위는 빨강, 아래는 흰색 작은 공.
                b.Blob(new Vector3(0, .012f, 0), new Vector3(.025f, .02f, .025f), new Color(.85f, .2f, .15f), 6, 3);
                b.Blob(new Vector3(0, -.008f, 0), new Vector3(.022f, .018f, .022f), new Color(.92f, .92f, .88f), 6, 3);
                bobberMesh = b.Build("Bobber");
                bobber = Part("Bobber", bobberMesh, parent, paint);
            }

            floatTie = Anchor(bobber, "FloatTie");

            // 걸린 물고기는 인벤토리의 물고기 모델(fish.fbx)이 있으면 그것을 쓴다.
            // 대와 찌에 배치된 연결점 사이를 LineRenderer가 잇는다.
            // 바다 물고기와 같은 Animal pack 모델을 먼저 쓴다(preview/animal 12-15).
            fish = PackModels.Caught("Hooked fish", bobber, CaughtScale)
                   ?? ItemModelShape.Fish(ProjectCE.Core.ResourceType.Fish, "Hooked fish", bobber)
                   ?? Part("Hooked fish", fishMesh = FishSchool.BuildMesh(1), bobber, paint);
            // 찌 아래 줄 끝에 머리를 위로 매단다.
            fish.localPosition = new Vector3(0, -.34f, 0);
            fish.localRotation = Quaternion.Euler(-90, 0, 0);

            line = new GameObject("Fishing line").AddComponent<LineRenderer>();
            line.transform.SetParent(parent, false);
            line.sharedMaterial = paint;
            line.positionCount = points.Length;
            line.widthMultiplier = .006f;
            line.startColor = line.endColor = new Color(.85f, .85f, .8f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.useWorldSpace = true;
            // 섬 재질(IslandPaint)은 법선으로 빛을 받는다.
            line.generateLightingData = true;

            Show(false);
        }

        private static Transform Anchor(Transform model, string name) =>
            model.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        static Transform Part(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return part;
        }

        /// <summary>
        /// show: 대를 들고 있는지. clipHands: 낚시 클립이 도는 중(두 손에 맞춰 쥠). forward: 몸 앞.
        /// bobberAt: 던진 찌가 있는 곳(던지기 전·거둔 뒤면 null, 대 끝에 늘어짐). bite: 입질 중(찌가 잠김). hooked: 물고기가 걸려 있음, caught: 걸린 종(다른 사람 것은 몰라서 연어로 보인다).
        /// </summary>
        public void Tick(float dt, bool show, Vector3 rightHand, Vector3 gripAxis, bool clipHands, Vector3 forward, Vector3? bobberAt, bool bite, bool hooked,
            ProjectCE.Core.ResourceType caught = ProjectCE.Core.ResourceType.Salmon)
        {
            Show(show);
            if (!show) return;
            clock += dt;
            var flat = forward;
            flat.y = 0;
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
            var side = Vector3.Cross(Vector3.up, flat);
            var dir = Quaternion.AngleAxis(-CarryRaise, side) * flat;
            // 낚시 클립 동안은 오른 주먹 방향(엄지·검지 쪽)을 그대로 따른다. 예전에는 두 손을 잇는 선을 썼는데,
            // 클립에서 두 손이 가까워지거나 엇갈리면 방향이 뒤집혀 대가 휙휙 돌았다(12-08).
            if (clipHands && gripAxis.sqrMagnitude > .5f) dir = gripAxis.normalized;
            // 한 프레임에 튀지 않게 빠르게 따라간다(처음 들 때는 바로).
            shownDir = shownFresh ? dir : Vector3.Slerp(shownDir, dir, 1 - Mathf.Exp(-Follow * dt));
            shownFresh = false;
            dir = shownDir;
            if (float.IsNaN(rightHand.x + rightHand.y + rightHand.z) || float.IsNaN(dir.x + dir.y + dir.z)) return;
            var rotation = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > .99f ? flat : Vector3.up);
            rod.SetPositionAndRotation(rightHand - rotation * gripOffset, rotation);
            var tip = Tip;

            Vector3 end;
            if (bobberAt.HasValue)
            {
                // 물 위에서 출렁이다가, 입질이면 툭툭 잠긴다.
                float wave = Mathf.Sin(clock * 2.3f) * Bob;
                float dip = bite ? BiteDip * (.6f + .4f * Mathf.Sin(clock * 22)) : 0;
                end = bobberAt.Value + Vector3.up * (wave - dip);
            }
            else end = tip + Vector3.down * HangLine;
            bobber.position = end;
            bobber.rotation = Quaternion.LookRotation(flat);
            if (hooked && !fish.gameObject.activeSelf) PackModels.ShowCaught(fish, caught);
            fish.gameObject.SetActive(hooked);
            // 물고기가 몸을 흔든다.
            if (hooked) fish.localRotation = Quaternion.Euler(-90, Mathf.Sin(clock * 15) * 25, 0);

            var lineEnd = floatTie != null ? floatTie.position : end;
            float span = Vector3.Distance(tip, lineEnd);
            for (int i = 0; i <= LineSegments; i++)
            {
                float t = i / (float)LineSegments;
                points[i] = Vector3.Lerp(tip, lineEnd, t) + Vector3.down * (span * Sag * 4 * t * (1 - t));
            }
            line.SetPositions(points);
        }

        /// <summary>대 끝(줄이 나오는 곳).</summary>
        public Vector3 Tip => rodTip != null ? rodTip.position : rod.TransformPoint(Vector3.forward * Length);

        void Show(bool show)
        {
            if (!show) shownFresh = true;
            if (rod.gameObject.activeSelf != show) rod.gameObject.SetActive(show);
            if (bobber.gameObject.activeSelf != show) bobber.gameObject.SetActive(show);
            if (line.gameObject.activeSelf != show) line.gameObject.SetActive(show);
        }

        public void Hide() => Show(false);

        public void Dispose()
        {
            if (rod) Object.Destroy(rod.gameObject);
            if (bobber) Object.Destroy(bobber.gameObject);
            if (line) Object.Destroy(line.gameObject);
            Object.Destroy(rodMesh);
            Object.Destroy(bobberMesh);
            if (fishMesh) Object.Destroy(fishMesh);
        }
    }
}
