using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 손에 드는 횃불(기획서 6장 장비 "들고 다니는 작은 빛", 12/3 결정: 1개 = 5분, 다 타면 사라짐).
    // - 퀵슬롯에서 횃불 칸을 들면 불을 붙인다(12-08, F 키 삭제). 다른 칸으로 바꿨다 다시 들면 타다 만 횃불을 이어서 쓴다(남은 시간 유지).
    //   가방의 횃불 1개는 다 탔을 때 줄어든다(IslandField).
    // - 타는 동안 불꽃과 빛이 처음부터 끝까지 서서히 작아져, 남은 시간을 숫자 없이 눈으로 알 수 있다.
    // - 빛은 Core의 FireSource로 등록되어, 나중에 밤 생물이 "빛 안"을 확인할 때 모닥불과 같이 쓴다.
    public sealed class SurvivorTorch : System.IDisposable
    {
        public const float BurnSeconds = 300, LightRadius = 6;
        const float LightIntensity = 2.2f;

        readonly Transform root, flame, owner;
        Animator animator;
        readonly Light glow;
        readonly Material flameMaterial;
        readonly Mesh stickMesh, flameMesh;
        readonly FireSource fire;
        float clock;

        public bool Held { get; private set; }
        // 타다 만 횃불이 남아 있으면 그 남은 시간(초). 0이면 새 횃불이 필요하다.
        public float Left => fire.Fuel;

        public SurvivorTorch(Transform parent, Material paint)
        {
            owner = parent;
            root = new GameObject("Torch").transform;
            // 손의 자식으로 두지 않는다(가져온 뼈대가 100배 크기라서). 매 프레임 손 위치로 옮긴다.
            root.SetParent(parent, false);
            var s = new TreeCritters.Sculpt();
            var bark = new Color(.42f, .29f, .17f);
            s.Cone(new Vector3(0, -.14f, 0), new Vector3(0, .26f, 0), .022f, bark, 5);
            // 끝에 감은 풀(타는 부분)
            s.Blob(new Vector3(0, .27f, 0), new Vector3(.04f, .055f, .04f), new Color(.25f, .18f, .1f), 6, 3);
            var visual = ItemHeldModels.CreateVisual(ResourceType.Torch, root);
            // 모델 축이 어떻든 "원점 = 손잡이, 머리(타는 쪽) = +y"로 세운다.
            if (visual != null) visual.localRotation = ItemHeldModels.UprightFix(visual) * visual.localRotation;
            if (visual == null)
            {
                stickMesh = s.Build("Torch stick");
                Part("Stick", stickMesh, root, paint);
            }

            var shader = Resources.Load<Shader>("Hunting/Shaders/CampFlame");
            flameMaterial = shader ? new Material(shader) : null;
            var f = new TreeCritters.Sculpt();
            for (int i = 0; i < 3; i++)
            {
                float a = i * 2.1f, r = i == 0 ? 0 : .018f;
                var foot = new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r);
                f.Cone(foot, foot + new Vector3(0, i == 0 ? .2f : .13f, 0), i == 0 ? .04f : .028f, i == 0 ? new Color(1, .72f, .25f) : new Color(1, .42f, .12f), 5);
            }
            flameMesh = f.Build("Torch flame");
            flame = Part("Flame", flameMesh, root, flameMaterial ? flameMaterial : paint);
            flame.localPosition = new Vector3(0, visual != null ? .33f : .28f, 0);
            flame.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            glow = new GameObject("Torch light").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(0, .4f, 0);
            glow.type = LightType.Point;
            glow.color = new Color(1, .6f, .28f);
            glow.shadows = LightShadows.None;

            fire = new FireSource("횃불", 0, BurnSeconds, LightRadius, BurnSeconds, false, false) { Enabled = false };
            fire.Register();
            root.gameObject.SetActive(false);
        }

        static Transform Part(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        // 든다. fresh면 새 횃불(5분)에 불을 붙이고, 아니면 타다 만 것을 다시 켠다.
        public void Light(bool fresh)
        {
            if (fresh) fire.SetFuel(BurnSeconds);
            fire.Enabled = true;
            Held = true;
            root.gameObject.SetActive(true);
        }

        // 넣는다(불이 꺼지고 남은 시간은 그대로).
        public void Stow()
        {
            fire.Enabled = false;
            Held = false;
            root.gameObject.SetActive(false);
        }

        // 타다 만 횃불도 잃는다(기절).
        public void Lose()
        {
            Stow();
            fire.SetFuel(0);
        }

        // 손 위치로 옮기고 태운다. 이번 프레임에 다 타서 꺼졌으면 true.
        public bool Tick(float dt, Vector3 hand, Vector3 forward)
        {
            if (!Held) return false;
            clock += dt;
            if (fire.Tick(dt))
            {
                Stow();
                return true;
            }
            if (animator == null) animator = owner.GetComponentInChildren<Animator>();
            if (HandGrip.TryGet(animator, true, out var grip, out _))
            {
                // 손가락 뼈로 잰 주먹을 따라가 횃불 애니메이션에서도 손에 쥔 채로 움직인다(타는 쪽이 검지 쪽).
                root.SetPositionAndRotation(grip, Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(12, 0, 0));
            }
            else
            {
                root.position = hand;
                // 손에서 위로 세우고 조금 앞으로 기울인다.
                root.rotation = Quaternion.LookRotation(forward, Vector3.up) * Quaternion.Euler(12, 0, 0);
            }
            fire.Position = root.position;
            float strength = fire.Strength;
            float flicker = .85f + .1f * Mathf.Sin(clock * 13) + .07f * Mathf.Sin(clock * 29.3f + .7f);
            flame.localScale = new Vector3(1 + .1f * Mathf.Sin(clock * 10.3f), flicker * 1.1f, 1 + .1f * Mathf.Cos(clock * 8.1f)) * Mathf.Lerp(.35f, 1, strength);
            // 횃불이 손을 따라 기울어도 불꽃은 늘 위로 선다.
            flame.rotation = Quaternion.Euler(0, clock * 60, 0);
            glow.intensity = LightIntensity * flicker * strength;
            glow.range = Mathf.Max(1.5f, fire.Radius);
            return false;
        }

        public void Dispose()
        {
            fire.Unregister();
            if (stickMesh) Object.Destroy(stickMesh);
            if (flameMesh) Object.Destroy(flameMesh);
            if (flameMaterial) Object.Destroy(flameMaterial);
        }
    }
}
