using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEngine;

namespace ProjectCE.Editor.WorldGen
{
    /// <summary>
    /// L01·L02 구조물 모델(고원 R6, 큰 나무 R2, 박치기 바위, 쓰러진 나무)을 재질·충돌·연료통 자리까지 갖춘 프리팹으로 만듭니다.
    /// 모델을 새로 받으면 같은 이름으로 덮어쓰고 메뉴를 다시 누릅니다. 섬은 만들어진 프리팹을 놓기만 합니다.
    /// 늑대 굴과 발자국은 받은 프리팹을 그대로 씁니다.
    /// </summary>
    public static class LandmarkPrefabBuilder
    {
        private const string Folder = "Assets/_Project/Features/WorldGen/Resources/WorldGen/Landmarks/";

        [MenuItem("ProjectCE/WorldGen/구조물 프리팹 만들기")]
        public static void Build()
        {
            BuildPlateau();
            BuildTree();
            BuildRamRock();
            BuildFallenTree();
            BuildMud();
            BuildRiver();
            AssetDatabase.SaveAssets();
            Debug.Log("[LandmarkPrefabBuilder] 구조물 프리팹 완료: " + Folder);
        }

        private static void BuildPlateau()
        {
            const string Dir = Folder + "CliffPlateauR6/";
            var stone = Lit(Dir + "CE_CliffPlateauR6.mat", Dir + "CE_CliffPlateauR6_BaseColor.jpg", Dir + "CE_CliffPlateauR6_Normal.jpg");
            // 덩굴과 풀은 얇은 면이라 뒤에서도 보이게 한다.
            var plants = Lit(Dir + "CE_CliffPlateauR6_Plants.mat", Dir + "CE_CliffPlateauR6_BaseColor.jpg", null, doubleSided: true);
            var root = Model(Dir + "CE_CliffPlateauR6.fbx", "CE_CliffPlateauR6");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                // 연료 단서는 화물 잔해만 쓴다(L01 3-2). 모델에 딸린 흘린 연료 자국은 끈다.
                if (r.name.Contains("ResidualFuel")) { r.gameObject.SetActive(false); continue; }
                bool rock = r.name.StartsWith("CE_CliffPlateau");
                r.sharedMaterial = rock ? stone : plants;
                if (rock) AddCollision(r);
            }
            // 꼭대기 단 가운데(모델 안내문 값, Blender 좌표). 높이는 실제 윗면에서 잰다.
            Socket(root, "FuelSocket", TopOf(root, FromBlender(-4.2f, 5.7f, 80f)));
            Save(root, Dir + "CE_CliffPlateauR6.prefab");
        }

        private static void BuildTree()
        {
            const string Dir = Folder + "GreatTree/";
            var root = Model(Dir + "CE_BigTree_R2.prefab", "CE_GreatTree");
            var canopy = new List<Renderer>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name == "Canopy") canopy.Add(r);
                // 잎과 잔가지는 부딪히지 않는다.
                else if (r.name.StartsWith("Trunk") || r.name == "Platform") AddCollision(r);
            }
            root.AddComponent<BigTreeCanopyFade>().SetCanopy(canopy.ToArray());
            // 빈터에서 보이는 윗가지 가운데 가장 높은 곳의 바로 밑에 매단다(빈터 둘레에서 시야를 재서 고름).
            Socket(root, "FuelSocket", FromBlender(2.8f, 6.95f, 32.15f));
            Save(root, Dir + "CE_GreatTree.prefab");
        }

        private static void BuildRamRock()
        {
            const string Dir = Folder + "RamRock/";
            var strata = Lit(Dir + "CE_Strata.mat", Dir + "CE_Strata_BaseColor.png", Dir + "CE_Strata_Normal.png");
            var dry = Lit(Dir + "CE_Drywood_Foliage.mat", Dir + "CE_Drywood_Foliage_BaseColor.png", null, doubleSided: true);
            var twig = Lit(Dir + "CE_TwigNest.mat", Dir + "CE_TwigNest_BaseColor.png", null, doubleSided: true);
            var root = Model(Dir + "CE_RamRock_Intact.fbx", "CE_RamRock");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = r.name.StartsWith("Weathered") ? strata : dry;
                if (!r.name.Contains("Grasses")) AddCollision(r);
            }
            // 둥지와 통은 바위와 따로 둔다. 나중에 멧돼지가 들이받으면 둥지만 떨어뜨린다.
            var nest = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "CE_TwigNest.fbx"));
            nest.name = "Nest";
            nest.transform.SetParent(root.transform, true);
            nest.transform.position = Find(root, "Nest_Socket").position;
            foreach (var r in nest.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterial = twig;
            Socket(root, "FuelSocket", Find(nest, "FuelCan_Socket").position);
            Save(root, Dir + "CE_RamRock.prefab");
        }

        private static void BuildFallenTree()
        {
            const string Dir = Folder + "FallenTree/";
            var wood = Lit(Dir + "CE_FallenTree.mat", Dir + "CE_FallenTree_BaseColor.jpg", Dir + "CE_FallenTree_Normal.jpg");
            var root = Model(Dir + "CE_FallenTree.fbx", "CE_FallenTree");
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>())
            {
                r.sharedMaterial = wood;
                AddCollision(r);
            }
            Save(root, Dir + "CE_FallenTree.prefab");
        }

        private static void BuildMud()
        {
            System.IO.Directory.CreateDirectory(Folder + "MudWallow");
            var m = Lit(Folder + "MudWallow/CE_MudWallow.mat", null, null);
            m.SetColor("_BaseColor", new Color(.6f, .47f, .36f));
            m.SetFloat("_Smoothness", .45f);
            EditorUtility.SetDirty(m);
        }

        private static void BuildRiver()
        {
            const string Path = Folder + "River/CE_River.mat";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "River/CE_River.shader");
            if (shader == null) throw new InvalidOperationException("강 셰이더가 없습니다: " + Folder + "River/CE_River.shader");
            if (AssetDatabase.LoadAssetAtPath<Material>(Path) == null) AssetDatabase.CreateAsset(new Material(shader), Path);
            foreach (var (name, color, smooth) in new[]
            {
                ("Wet", new Color(.33f, .33f, .3f), .42f), ("Grey", new Color(.47f, .47f, .45f), .12f),
                ("Pale", new Color(.66f, .62f, .54f), .1f), ("Brown", new Color(.42f, .35f, .28f), .12f),
            })
            {
                var m = Lit(Folder + "River/CE_RiverStone_" + name + ".mat", null, null);
                m.SetColor("_BaseColor", color);
                m.SetFloat("_Smoothness", smooth);
                EditorUtility.SetDirty(m);
            }
        }

        // ---------------- 도구 ----------------

        /// <summary>Blender 좌표(m) → 모델 프리팹의 로컬 좌표. 모델은 앞 -Z·위 Y로 내보내 Unity에서 X가 뒤집힙니다.</summary>
        private static Vector3 FromBlender(float x, float y, float z) => new Vector3(-x, z, -y);

        private static GameObject Model(string path, string name)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (source == null) throw new InvalidOperationException("모델이 없습니다: " + path);
            var root = new GameObject(name);
            ((GameObject)PrefabUtility.InstantiatePrefab(source)).transform.SetParent(root.transform, false);
            return root;
        }

        // 멀리서도 보이게 모델은 기본 레이어에 두고, 부딪히는 것만 장애물 레이어에 둔다(카메라가 장애물 레이어를 220m 밖에서 끈다).
        private static void AddCollision(MeshRenderer r)
        {
            var go = new GameObject("Collision") { layer = WorldLayers.Obstacle };
            go.transform.SetParent(r.transform, false);
            go.AddComponent<MeshCollider>().sharedMesh = r.GetComponent<MeshFilter>().sharedMesh;
        }

        private static void Socket(GameObject root, string name, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root.transform, false);
            go.transform.position = at;
        }

        private static Vector3 TopOf(GameObject root, Vector3 above)
        {
            Physics.SyncTransforms();
            var ray = new Ray(new Vector3(above.x, 200f, above.z), Vector3.down);
            foreach (var c in root.GetComponentsInChildren<Collider>())
                if (c.Raycast(ray, out var hit, 400f)) return hit.point;
            throw new InvalidOperationException(root.name + ": 윗면을 찾지 못했습니다.");
        }

        private static Transform Find(GameObject root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            throw new InvalidOperationException($"{root.name}에 {name}이(가) 없습니다.");
        }

        private static void Save(GameObject root, string path)
        {
            PrefabUtility.SaveAsPrefabAsset(root, path);
            UnityEngine.Object.DestroyImmediate(root);
        }

        private static Material Lit(string path, string color, string normal, bool doubleSided = false)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", .1f);
            if (color != null) m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(color));
            if (normal != null)
            {
                m.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                m.EnableKeyword("_NORMALMAP");
            }
            if (doubleSided)
            {
                m.SetFloat("_Cull", 0f);
                m.doubleSidedGI = true;
            }
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
