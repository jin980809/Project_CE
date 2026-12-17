using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// L01·L02 구조물 프리팹을 Resources에서 읽고, 모델에 맞춘 치수를 한곳에 모읍니다.
    /// 폴더: Assets/_Project/Features/WorldGen/Resources/WorldGen/Landmarks/ (모델마다 하위 폴더 하나)
    /// - GreatTree: 약 35m 거목. 통은 윗가지에 매단다. CliffPlateauR6: 7단 절벽(50x30.5x83.6m). RamRock: 박치기 바위(약 8m)와 새 둥지.
    ///   FallenTree: 부러진 나무. 넷은 LandmarkPrefabBuilder가 만든 프리팹입니다.
    /// - WolfDenR1: 속이 빈 바위 언덕(지름 28.4m), HabitatTracks: 멧돼지 흙 자국과 늑대 발자국. 받은 프리팹 그대로 씁니다.
    /// - CE_CaveEntrance: 고인돌 모양 바위 더미(20x15x7m). 굴 입구(폭 약 3.5m, 높이 약 3.8m) 가운데가 원점, 입구가 +Z를 봄.
    ///   모델은 입구 기준이라 한쪽(+X)으로 14.5m, 다른 쪽으로 5.5m 뻗습니다.
    /// 폴더 바로 아래의 CE_BigTree·CE_WolfDen·CE_CliffPlateau는 예전 모델로, 타이틀 배경만 씁니다.
    /// </summary>
    public static class LandmarkModels
    {
        private const string Folder = "WorldGen/Landmarks/";

        /// <summary>밑동이 땅에 묻히게 내리는 깊이(m).</summary>
        public const float TreeSink = 0.3f, RamRockSink = 0.05f;

        // ---- 동굴 입구 (모델 치수, 배율 1) ----
        /// <summary>입구 안쪽을 가리는 검은 막: 모델 기준 가운데·크기(m). 굴 안 천장 밑에 세워 밖에서 안이 보이지 않게 합니다.</summary>
        public static readonly Vector3 CaveDarkCenter = new Vector3(0f, 1.8f, 3.1f);
        public static readonly Vector2 CaveDarkSize = new Vector2(3.6f, 3.8f);

        private static readonly System.Collections.Generic.Dictionary<string, Material> Materials = new System.Collections.Generic.Dictionary<string, Material>();

        public static GameObject GreatTree => Resources.Load<GameObject>(Folder + "GreatTree/CE_GreatTree");
        public static GameObject CaveEntrance => Resources.Load<GameObject>(Folder + "CE_CaveEntrance");
        public static GameObject WolfDen => Resources.Load<GameObject>(Folder + "WolfDenR1/CastEmber_WolfDen");
        public static GameObject CliffPlateau => Resources.Load<GameObject>(Folder + "CliffPlateauR6/CE_CliffPlateauR6");
        public static GameObject RamRock => Resources.Load<GameObject>(Folder + "RamRock/CE_RamRock");
        public static GameObject FallenTree => Resources.Load<GameObject>(Folder + "FallenTree/CE_FallenTree");
        public static GameObject Track(string name) => Resources.Load<GameObject>(Folder + "HabitatTracks/" + name);
        public static Material Mud => Resources.Load<Material>(Folder + "MudWallow/CE_MudWallow");

        public static Material River => Resources.Load<Material>(Folder + "River/CE_River");

        /// <summary>강 안쪽에 깔린 바다를 가리는 셰이더.</summary>
        public static Shader RiverSeaMask => Resources.Load<Shader>(Folder + "River/CE_RiverSeaMask");

        /// <summary>강가 자갈 재질: 0 = 젖은 돌, 나머지는 마른 돌.</summary>
        public static Material[] RiverStones => System.Array.ConvertAll(new[] { "Wet", "Grey", "Pale", "Brown" }, name => Resources.Load<Material>(Folder + "River/CE_RiverStone_" + name));

        public static Material CaveMaterial(Material source) => TexturedMaterial("CE_CaveEntrance", source);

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
