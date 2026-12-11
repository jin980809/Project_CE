using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// L02 구조물 모델을 Resources에서 읽고, 모델에 맞춘 치수를 한곳에 모읍니다.
    /// 모델: Assets/_Project/Features/WorldGen/Resources/WorldGen/Landmarks/
    /// - CE_BigTree.fbx: AI가 Blender로 만든 로우폴리 거목. 밑동 가운데가 원점, 높이 약 34m. 자식 Trunk·Platform(둥지 발판)·Twigs·Canopy(수관).
    /// - CE_CaveEntrance.fbx: 고인돌 모양 바위 더미(StoneDolmen, 20×15×7m, 12-10). 중거리 동굴 자리. 굴 입구(폭 약 3.5m, 높이 약 3.8m, 깊이 약 2.6m)
    ///   가운데가 원점, 입구가 +Z를 봄. 모델은 입구 기준이라 한쪽(+X)으로 14.5m, 다른 쪽으로 5.5m 뻗습니다.
    /// - CE_WolfDen.fbx: 뼈·발톱 자국이 있는 낮은 바위 굴(StoneCaveEntrance, 15×11×5m). 늑대 서식지 가운데. 입구가 +Z를 봄.
    /// - CE_CliffPlateau.fbx: 절벽 고원(12-10 사용자 모델 CastEmber_CliffPlateau_50x, 50×30×17.5m). 바닥 가운데가 원점,
    ///   긴 쪽이 X. 아래층 윗면 약 7.4m, 위층 약 15m. 사다리 쪽이 +Z(치수는 IslandLandmarks.Plateau…).
    /// 모든 FBX는 Blender에서 앞 -Z·위 Y로 내보내 Unity에서 회전 없이 섭니다. 텍스처는 옆 파일(이름_BaseColor·_Normal).
    /// </summary>
    public static class LandmarkModels
    {
        private const string Folder = "WorldGen/Landmarks/";

        // ---- 큰 나무 (모델 치수, 배율 1) ----
        /// <summary>둥지 발판 윗면 높이(m, 밑동 원점 기준). 사다리 최대 12m 안.</summary>
        public const float TreePlatformTop = 9f;
        /// <summary>발판 가장자리 반지름(가장 좁은 쪽, m). 사다리 윗부분이 여기에 걸칩니다.</summary>
        public const float TreePlatformEdge = 5.25f;
        /// <summary>사다리를 걸 쪽(모델 기준 방위각, 도). 굵은 가지 두 개 사이, 둥지 잔가지가 비어 있는 쪽입니다.</summary>
        public const float TreeLadderBearing = 148f;
        // 거목(12-10 "엄청 커야"): 높이 약 34m, 수관 반지름 약 17m(20m 위). 줄기 충돌은 갈래(약 20m)까지.
        public const float TreeTrunkRadius = 2.6f;
        public const float TreeTrunkHeight = 20.5f;
        /// <summary>발판 위 연료통 자리: 줄기 가운데에서 떨어진 거리(m). 사다리 쪽에서 옆으로 돌린 곳에 둡니다.</summary>
        public const float TreeCanRadius = 3.9f;
        /// <summary>뿌리가 땅에 묻히게 내리는 깊이(m).</summary>
        public const float TreeSink = 0.3f;

        // ---- 동굴 입구 (모델 치수, 배율 1) ----
        /// <summary>입구 안쪽을 가리는 검은 막: 모델 기준 가운데·크기(m). 굴 안 천장 밑에 세워 밖에서 안이 보이지 않게 합니다.</summary>
        public static readonly Vector3 CaveDarkCenter = new Vector3(0f, 1.8f, 3.1f);
        public static readonly Vector2 CaveDarkSize = new Vector2(3.6f, 3.8f);

        // ---- 늑대 굴 (모델 치수, 배율 1) ----
        public static readonly Vector3 WolfDenDarkCenter = new Vector3(0.4f, 0.95f, 0.3f);
        public static readonly Vector2 WolfDenDarkSize = new Vector2(6.4f, 2.5f);

        private static readonly System.Collections.Generic.Dictionary<string, Material> Materials = new System.Collections.Generic.Dictionary<string, Material>();

        public static GameObject BigTree => Resources.Load<GameObject>(Folder + "CE_BigTree");
        public static GameObject CaveEntrance => Resources.Load<GameObject>(Folder + "CE_CaveEntrance");
        public static GameObject WolfDen => Resources.Load<GameObject>(Folder + "CE_WolfDen");
        public static GameObject CliffPlateau => Resources.Load<GameObject>(Folder + "CE_CliffPlateau");

        public static Material CaveMaterial(Material source) => TexturedMaterial("CE_CaveEntrance", source);
        public static Material WolfDenMaterial(Material source) => TexturedMaterial("CE_WolfDen", source);
        public static Material CliffPlateauMaterial(Material source) => TexturedMaterial("CE_CliffPlateau", source);

        /// <summary>
        /// 구조물 재질: 모델에 딸려 온 재질(URP Lit)을 복사해 이름_BaseColor·이름_Normal 텍스처를 넣습니다.
        /// 금속 맵은 거의 0이고 거칠기는 높아서 값으로만 둡니다. 모델마다 하나만 만들어 같이 씁니다.
        /// </summary>
        private static Material TexturedMaterial(string name, Material source)
        {
            if (Materials.TryGetValue(name, out var made) && made != null) return made;
            if (source == null) return null;
            var m = new Material(source) { name = name + " (텍스처)" };
            var baseColor = Resources.Load<Texture2D>(Folder + name + "_BaseColor");
            var normal = Resources.Load<Texture2D>(Folder + name + "_Normal");
            if (baseColor != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", baseColor);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", baseColor);
            }
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            if (m.HasProperty("_Color")) m.SetColor("_Color", Color.white);
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
            Materials[name] = m;
            return m;
        }
    }
}
