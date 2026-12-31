using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 모닥불 세트를 놓는 방법(Core의 Facilities에 등록). 가방 창에서 "모닥불 피우기"를 고르면 놓기 화면이 이것을 찾아 쓴다.
    // 모닥불(굽기·연료)은 사냥 쪽 Camp라서, 자리 검사와 짓기는 IslandField에 맡긴다.
    // 설치하는 동안에는 나무를 비벼 불을 피우고(IFacilityInstallWork), 다 비비면 불 붙은 모닥불이 생긴다.
    sealed class CampfireBuilder : IFacilityBuilder, IFacilityBuildTime, IFacilityInstallWork
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        readonly IslandField field;

        public CampfireBuilder(IslandField field) => this.field = field;

        public string Name => "모닥불";

        // 돌 9개를 두른 고리와 장작 두 개, 바닥에 빛 반경 원(새로 밝아질 범위, 기획서 5-3 "설치 전 빛 반경 원").
        public GameObject BuildGhost()
        {
            var root = new GameObject("CampfirePreview");
            var body = new GameObject("Body").transform;
            body.SetParent(root.transform, false);
            body.localScale = Vector3.one * Camp.Size;
            var model = WorldPropModels.Load("campfire");
            if (model != null)
                WorldPropModels.Create(model, body, MakeTransparent(RuntimeMaterials.Lit));
            Material ghost = null;
            if (model == null)
            {
                for (int i = 0; i < 9; i++)
                {
                    float a = i * Mathf.PI * 2 / 9;
                    ghost = Part(body, PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * .3f, .05f, Mathf.Sin(a) * .3f), new Vector3(.14f, .1f, .14f), Quaternion.identity, ghost);
                }
                Part(body, PrimitiveType.Cylinder, new Vector3(0, .05f, 0), new Vector3(.06f, .22f, .06f), Quaternion.Euler(90, 30, 0), ghost);
                Part(body, PrimitiveType.Cylinder, new Vector3(0, .08f, 0), new Vector3(.06f, .22f, .06f), Quaternion.Euler(90, -40, 0), ghost);
            }
            // 빛 반경 원: 아주 얇은 원판.
            Part(root.transform, PrimitiveType.Cylinder, new Vector3(0, .02f, 0), new Vector3(Camp.LightRadius * 2, .005f, Camp.LightRadius * 2), Quaternion.identity, null, .25f);
            return root;
        }

        Material Part(Transform parent, PrimitiveType shape, Vector3 position, Vector3 size, Quaternion rotation, Material shared, float alpha = 1)
        {
            var part = RuntimeMaterials.CreatePrimitive(shape);
            Object.Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.transform.localScale = size;
            var renderer = part.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var material = shared != null ? shared : MakeTransparent(renderer.sharedMaterial);
            // 원판은 따로 옅게(색은 SetGhostColor가 알파를 이 비율로 줄여 칠함).
            if (alpha < 1) material.name = "Faint";
            renderer.sharedMaterial = material;
            return material;
        }

        public void SetGhostColor(GameObject ghost, Color color)
        {
            foreach (var renderer in ghost.GetComponentsInChildren<Renderer>())
            {
                if (OutlineMarker.IsPart(renderer)) continue;
                var material = renderer.sharedMaterial;
                var c = material.name == "Faint" ? new Color(color.r, color.g, color.b, color.a * .25f) : color;
                if (material.HasProperty(BaseColorId)) material.SetColor(BaseColorId, c);
                if (material.HasProperty(ColorId)) material.SetColor(ColorId, c);
            }
        }

        public bool CheckSpot(Vector3 at, Quaternion rotation, Transform person, out Vector3 floor, out string reason) =>
            field.CheckCampfireSpot(at, person, out floor, out reason);

        public void Build(Vector3 position, Quaternion rotation) => field.AddCampfire(position);

        public float BuildSeconds => IslandField.KindlingSeconds;

        public void InstallStarted(Vector3 position) => field.BeginKindling(position);

        public void InstallEnded() => field.EndKindling();

        // 다 비벼 불이 붙는 순간 모닥불이 한 번에 생긴다.
        public bool ShowsProgress => false;

        // 기본 도형의 URP Lit 재질을 복사해 반투명으로 바꾼다(셰이더를 이름으로 찾지 않아 빌드에서도 같은 셰이더를 쓴다).
        internal static Material MakeTransparent(Material source)
        {
            var material = new Material(source);
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }
    }
}
