using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 횃불 하나의 모습: 자루 + 불꽃 + 불빛. 손에 든 횃불(SurvivorTorch)과 땅에 세운 횃불(PlacedTorch)이 같이 쓴다.
    // Root의 원점은 손잡이, +y가 타는 쪽이다.
    sealed class TorchVisual
    {
        const float LightIntensity = 2.2f;
        static Mesh stickMesh;

        readonly Transform flame;
        readonly Light glow;
        readonly Material flameMaterial;
        readonly Mesh flameMesh;
        float clock;

        public Transform Root { get; }

        /// <summary>불꽃을 뺀 자루.</summary>
        public Transform Stick { get; }

        public TorchVisual(Transform parent, Material paint)
        {
            Root = new GameObject("Torch").transform;
            Root.SetParent(parent, false);
            Stick = new GameObject("Stick").transform;
            Stick.SetParent(Root, false);
            bool model = BuildStick(Stick, paint);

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
            flame = Part("Flame", flameMesh, Root, flameMaterial ? flameMaterial : paint);
            flame.localPosition = new Vector3(0, model ? .33f : .28f, 0);
            flame.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            glow = new GameObject("Torch light").AddComponent<Light>();
            glow.transform.SetParent(Root, false);
            glow.transform.localPosition = new Vector3(0, .4f, 0);
            glow.type = LightType.Point;
            glow.color = new Color(1, .6f, .28f);
            glow.shadows = LightShadows.None;
        }

        /// <summary>자루만 만든다(놓기 미리보기도 씀). 손에 드는 모델이 있으면 true, 없어서 임시 모양이면 false.</summary>
        public static bool BuildStick(Transform parent, Material paint)
        {
            var visual = ItemHeldModels.CreateVisual(ResourceType.Torch, parent);
            if (visual != null)
            {
                // 모델 축이 어떻든 "원점 = 손잡이, 머리(타는 쪽) = +y"로 세운다.
                visual.localRotation = ItemHeldModels.UprightFix(visual) * visual.localRotation;
                return true;
            }
            if (stickMesh == null)
            {
                var s = new TreeCritters.Sculpt();
                s.Cone(new Vector3(0, -.14f, 0), new Vector3(0, .26f, 0), .022f, new Color(.42f, .29f, .17f), 5);
                // 끝에 감은 풀(타는 부분)
                s.Blob(new Vector3(0, .27f, 0), new Vector3(.04f, .055f, .04f), new Color(.25f, .18f, .1f), 6, 3);
                stickMesh = s.Build("Torch stick");
            }
            Part("Stick", stickMesh, parent, paint);
            return false;
        }

        public static Transform Part(string name, Mesh mesh, Transform parent, Material material)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(parent, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        /// <summary>불의 세기에 맞춰 불꽃과 빛을 흔든다. 자루가 기울어도 불꽃은 늘 위로 선다.</summary>
        public void Animate(float dt, FireSource fire)
        {
            clock += dt;
            float strength = fire.Strength;
            // 폭풍우에 꺼졌으면 자루만 남는다.
            bool lit = strength > 0;
            if (flame.gameObject.activeSelf != lit) flame.gameObject.SetActive(lit);
            glow.enabled = lit;
            if (!lit) return;
            float flicker = .85f + .1f * Mathf.Sin(clock * 13) + .07f * Mathf.Sin(clock * 29.3f + .7f);
            flame.localScale = new Vector3(1 + .1f * Mathf.Sin(clock * 10.3f), flicker * 1.1f, 1 + .1f * Mathf.Cos(clock * 8.1f)) * Mathf.Lerp(.35f, 1, strength);
            flame.rotation = Quaternion.Euler(0, clock * 60, 0);
            glow.intensity = LightIntensity * flicker * strength;
            glow.range = Mathf.Max(1.5f, fire.Radius);
        }

        public void Dispose()
        {
            if (flameMesh) Object.Destroy(flameMesh);
            if (flameMaterial) Object.Destroy(flameMaterial);
        }
    }
}
