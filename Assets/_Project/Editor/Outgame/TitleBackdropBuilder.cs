using System.Collections.Generic;
using System.IO;
using System.Linq;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ProjectCE.Editor
{
    /// <summary>
    /// 타이틀 배경(섬 일부가 보이는 장면)을 미리 구워 프리팹으로 만든다. 메뉴: ProjectCE/Outgame/Bake Title Backdrop
    ///
    /// 왜: 아웃게임이 열릴 때마다 시드로 섬을 만들면 타이틀이 늦게 뜬다. 섬 하나를 한 번만 만들어 고정해 두고,
    /// 타이틀 카메라에 안 보이는 것은 지워 가볍게 만든다(12/11 결정).
    ///
    /// 하는 일
    /// 1. 고정 시드(<see cref="Seed"/>)로 섬을 만든다. 섬 생성은 WorldGen의 IslandWorld.PlaceInScene을 그대로 쓴다(생성기 코드는 고치지 않음).
    /// 2. 카메라 자리 두 개를 정한다: 타이틀(<c>CameraPose</c>), 대기실(<c>LobbyCameraPose</c>, 캐릭터가 설 땅 <c>LobbyStage</c>를 비춤).
    ///    이미 구운 프리팹이 있으면 그 안의 자리를 그대로 쓴다 → 프리팹에서 옮기고 다시 구우면 그 자리 기준으로 다시 만든다.
    /// 3. 안 보이는 것을 지운다. "보인다" = 타이틀·대기실 자리와 그 사이를 옮겨 가는 길 어디서든 화면에 걸림.
    ///    - 나무·바위·소품: 안 보이면 지움. 대기실 무대를 가리는 것도 지움
    ///    - 지형: Terrain은 그대로 두고(풀·지면 질감 유지) 보이는 범위만 잘라 내고, 그 안의 안 보이는 칸은 구멍(BackdropTerrainCropper)
    ///    - 바다: 물 셰이더는 그대로, 안 보이는 바다 타일과 물속 효과만 지움
    ///    - 콜라이더·게임 스크립트(보기만 하니 필요 없음)
    /// 4. 환경(하늘·바다·해·안개)과 함께 프리팹으로 저장한다. 잘라 낸 지형은 따로 에셋으로 저장한다.
    ///
    /// 아웃게임 씬 빌더(<see cref="OutgameSceneBuilder"/>)가 이 프리팹이 있으면 씬에 깔고 카메라를 CameraPose에 둔다.
    /// 생성기가 바뀌면 이 메뉴를 다시 누르면 된다.
    /// </summary>
    public static class TitleBackdropBuilder
    {
        public const string PrefabPath = "Assets/_Project/Features/Outgame/Backdrop/TitleBackdrop.prefab";
        private const string TerrainDataPath = "Assets/_Project/Features/Outgame/Backdrop/TitleBackdrop_Terrain.asset";

        // WorldGen 에셋(메뉴 ProjectCE/WorldGen의 프로필 빌더가 만든 것). 그 빌더는 다른 에디터 어셈블리라 경로만 같게 둔다.
        internal const string SettingsPath = "Assets/_Project/Data/WorldGen/IslandSeedSettings_Default.asset";
        internal const string ProfilePath = "Assets/_Project/Data/WorldGen/IslandBiomeProfile_PureNature.asset";

        /// <summary>배경 섬 시드. 서버 기본 시드와 같은 섬. 바꾸면 다른 섬이 배경이 된다.</summary>
        public const ulong Seed = 12345;

        /// <summary>카메라에서 이보다 먼 것은 지운다(안개에 묻혀 안 보임).</summary>
        public const float FarDistance = 600f;

        /// <summary>타이틀 카메라 시야각. 아웃게임 씬 카메라도 같은 값을 써야 지운 부분이 화면에 안 드러난다.</summary>
        public const float FieldOfView = 60f;

        /// <summary>화면 가장자리에서 조금 밖에 있는 것도 남긴다(그림자·큰 나무가 잘려 보이지 않게).</summary>
        private const float EdgeMargin = 15f;

        public const string CameraPoseName = "CameraPose";
        public const string LobbyCameraPoseName = "LobbyCameraPose";
        public const string LobbyStageName = "LobbyStage";

        // 대기실 자리 4칸의 가운데 x와 발밑 y(1920x1080 화면, 왼쪽 아래가 0). OutgameSceneBuilder.WaitingRoomScreen의 자리 칸과 맞춘다.
        private static readonly float[] LobbySeatScreenX = { 960f - 759f, 960f - 543f, 960f - 327f, 960f - 111f };
        private const float LobbyFeetScreenY = 310f;

        // 타이틀에서도 움직여야 하는 꾸밈 스크립트만 남긴다(모닥불 깜빡임, 바다에 뜬 것 흔들림). 나머지 게임 스크립트는 지운다.
        private static readonly HashSet<string> KeepScripts = new HashSet<string>
        {
            "CampfireFlicker",
            "OceanFloatMotion",
            "IslandAtmosphere",
        };

        [MenuItem("ProjectCE/Outgame/Bake Title Backdrop")]
        public static void Bake()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            // 이전에 구운 프리팹의 카메라 자리를 먼저 읽는다(사람이 옮겨 둔 자리를 지키려고).
            var saved = ReadSavedPoses();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var settings = AssetDatabase.LoadAssetAtPath<IslandSeedSettings>(SettingsPath);
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(ProfilePath);
            if (settings == null || profile == null)
            {
                EditorUtility.DisplayDialog("타이틀 배경", "섬 설정·프로필 에셋이 없습니다. 메뉴 ProjectCE/Test/Build WorldGen Test Scene을 먼저 한 번 실행하세요.", "확인");
                return;
            }

            // IslandWorld가 Camera.main을 찾으므로 임시 카메라를 둔다(프리팹에는 넣지 않음).
            var camGo = new GameObject("BakeCamera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = FarDistance;
            cam.fieldOfView = FieldOfView;
            // 와이드 화면(21:9)에서도 가장자리가 비지 않게 넓게 잡고 지운다.
            cam.aspect = 21f / 9f;

            var root = new GameObject("TitleBackdrop");
            if (profile.EnvironmentPrefab != null)
            {
                var env = (GameObject)PrefabUtility.InstantiatePrefab(profile.EnvironmentPrefab, root.transform);
                env.name = profile.EnvironmentPrefab.name;
            }

            // 섬 만들기. 캠프 자리를 알려고 빈 대상을 넘긴다(생성기가 시작 캠프 앞으로 옮겨 줌).
            var campMarker = new GameObject("Camp").transform;
            var islandGo = new GameObject("Island");
            var world = islandGo.AddComponent<IslandWorld>();
            var so = new SerializedObject(world);
            so.FindProperty("_settings").objectReferenceValue = settings;
            so.FindProperty("_profile").objectReferenceValue = profile;
            so.FindProperty("_buildOnAwake").boolValue = false;
            so.FindProperty("_randomSeedOnPlay").boolValue = false;
            so.FindProperty("_spawnTarget").objectReferenceValue = campMarker;
            so.ApplyModifiedPropertiesWithoutUndo();

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            // 섬 전체 지형은 메모리에만 만든다. 보이는 범위만 잘라 낸 지형을 나중에 에셋으로 저장한다(BackdropTerrainCropper).
            world.PlaceInScene(Seed, _ => { });

            var generated = islandGo.transform.Find("Generated");
            if (generated == null)
            {
                Debug.LogError("[TitleBackdrop] 섬을 만들지 못했습니다(Console의 IslandWorld 오류를 보세요).");
                return;
            }

            // 섬 결과만 남기고 IslandWorld(게임용)는 뗀다.
            generated.SetParent(root.transform, true);
            generated.name = "Island";
            Object.DestroyImmediate(islandGo);

            // 카메라 자리 두 개. 저장된 자리가 있으면 그대로, 없으면 캠프를 기준으로 계산한 자리.
            // 타이틀: 캠프 앞바다에서 해변과 섬 안쪽을 본다. 대기실: 캠프 옆 땅을 내려다본다(나중에 캐릭터가 설 자리).
            var inland = campMarker.forward;
            var title = MakePose(root.transform, CameraPoseName, saved.Title, () =>
            {
                var position = campMarker.position - inland * 40f + Vector3.up * 6f;
                var target = campMarker.position + inland * 30f + Vector3.up * 10f;
                // 오른쪽에 메뉴가 있으니 섬이 화면 왼쪽·가운데에 오게 조금 오른쪽으로 돌린다.
                return new Pose { Position = position, Rotation = Quaternion.LookRotation(target - position) * Quaternion.Euler(0f, 18f, 0f) };
            });
            var lobby = MakePose(root.transform, LobbyCameraPoseName, saved.Lobby, () =>
            {
                // 캠프에서 섬 안쪽으로 몇 걸음 들어간 땅이 무대. 카메라는 그 앞 사람 키보다 조금 높은 곳에서 살짝 내려다본다.
                var stage = campMarker.position + inland * 6f;
                var position = stage - inland * 8f + Vector3.up * 2.4f;
                return new Pose { Position = position, Rotation = Quaternion.LookRotation(stage + Vector3.up * .9f - position) };
            });

            Object.DestroyImmediate(campMarker.gameObject);

            var terrain = generated.GetComponentInChildren<Terrain>();
            var lobbyCam = Object.Instantiate(cam);
            lobbyCam.transform.SetPositionAndRotation(lobby.position, lobby.rotation);
            lobbyCam.aspect = 16f / 9f; // 자리 칸은 1920x1080 기준으로 놓여 있다.
            var spots = PlaceLobbySpots(root.transform, lobbyCam, terrain);
            lobbyCam.aspect = cam.aspect;

            // 캐릭터가 설 자리와 카메라 사이는 비운다(바위·나무에 가리지 않게).
            var clear = new Bounds(lobby.position, Vector3.zero);
            foreach (var spot in spots)
            {
                clear.Encapsulate(spot.position);
                clear.Encapsulate(spot.position + Vector3.up * 2.2f);
            }

            clear.Expand(new Vector3(2.5f, 1f, 2.5f));

            // 보이는지 판단: 타이틀 자리, 대기실 자리, 그리고 그 사이를 옮겨 가는 도중의 자리들(OutgameCameraRig가 움직이는 길).
            cam.transform.SetPositionAndRotation(title.position, title.rotation);
            var view = PathView(cam, title, lobby);
            int removedObjects = CullObjects(view, clear, generated);

            var seaLevel = SeaLevel(root.transform);
            var crop = terrain != null
                ? BackdropTerrainCropper.Crop(terrain, b => view.Sees(b), clear, seaLevel, TerrainDataPath)
                : default;
            int removedWater = CullEnvironment(root.transform, view);
            int removedParts = StripGameParts(generated);

            Object.DestroyImmediate(lobbyCam.gameObject);
            Object.DestroyImmediate(camGo);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            AssetDatabase.SaveAssets();

            Debug.Log($"[TitleBackdrop] 완료: {PrefabPath} (시드 {Seed}, 지형 {crop.Resolution}x{crop.Resolution} 중 보이는 묶음 {crop.KeptBlocks}/{crop.TotalBlocks}, " +
                      $"지운 것: 오브젝트 {removedObjects}, 지형 나무 {crop.RemovedTrees}, 바다 타일·물속 효과 {removedWater}, 콜라이더·스크립트 {removedParts}). " +
                      "카메라 자리를 바꾸려면 프리팹을 열어 CameraPose(타이틀)·LobbyCameraPose(대기실)를 옮긴 뒤 다시 구우세요. 그다음 ProjectCE/Outgame/Build Outgame Scene.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }

        private struct Pose
        {
            public Vector3 Position;
            public Quaternion Rotation;
        }

        private struct SavedPoses
        {
            public Pose? Title;
            public Pose? Lobby;
        }

        private static SavedPoses ReadSavedPoses()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            return new SavedPoses { Title = Read(prefab, CameraPoseName), Lobby = Read(prefab, LobbyCameraPoseName) };
        }

        private static Pose? Read(GameObject prefab, string name)
        {
            var saved = prefab != null ? prefab.transform.Find(name) : null;
            if (saved == null) return null;
            return new Pose { Position = saved.position, Rotation = saved.rotation };
        }

        private static Transform MakePose(Transform root, string name, Pose? saved, System.Func<Pose> fallback)
        {
            var pose = saved ?? fallback();
            var t = new GameObject(name).transform;
            t.SetParent(root, false);
            t.SetPositionAndRotation(pose.Position, pose.Rotation);
            return t;
        }

        // 대기실 자리 4칸 아래 땅에 설 자리(LobbyStage/Spot1~4)를 둔다. 나중에 캐릭터 모델을 여기에 세운다.
        // 자리 칸 발밑(1920x1080 기준 화면 좌표)에서 카메라 광선을 쏴 땅에 닿는 곳. 캐릭터는 카메라를 본다.
        private static List<Transform> PlaceLobbySpots(Transform root, Camera lobbyCam, Terrain terrain)
        {
            var stage = new GameObject(LobbyStageName).transform;
            stage.SetParent(root, false);
            var spots = new List<Transform>();
            for (var i = 0; i < LobbySeatScreenX.Length; i++)
            {
                // 에디터에서는 Game 창 크기가 제각각이라 화면 비율(0~1)로 쏜다.
                var ray = lobbyCam.ViewportPointToRay(new Vector3(LobbySeatScreenX[i] / 1920f, LobbyFeetScreenY / 1080f, 0f));
                var point = HitGround(ray, terrain) ?? ray.GetPoint(8f);
                var spot = new GameObject($"Spot{i + 1}").transform;
                spot.SetParent(stage, false);
                var facing = lobbyCam.transform.position - point;
                facing.y = 0f;
                spot.SetPositionAndRotation(point, facing.sqrMagnitude > .01f ? Quaternion.LookRotation(facing) : Quaternion.identity);
                spots.Add(spot);
            }

            return spots;
        }

        // 지형 높이를 따라 광선을 조금씩 나아가 땅에 닿는 곳을 찾는다(콜라이더 없이).
        private static Vector3? HitGround(Ray ray, Terrain terrain)
        {
            if (terrain == null) return null;
            for (var d = .5f; d < 40f; d += .1f)
            {
                var p = ray.GetPoint(d);
                var ground = terrain.SampleHeight(p) + terrain.transform.position.y;
                if (p.y <= ground) return new Vector3(p.x, ground, p.z);
            }

            return null;
        }

        // 여러 카메라 자리 중 하나에라도 보이는지. 시야 평면은 한 번만 계산해 둔다.
        private sealed class ViewSet
        {
            private readonly List<(Vector3 Position, Plane[] Planes)> _views = new List<(Vector3, Plane[])>();

            public ViewSet(IEnumerable<Camera> cameras)
            {
                foreach (var cam in cameras)
                {
                    _views.Add((cam.transform.position, GeometryUtility.CalculateFrustumPlanes(cam)));
                }
            }

            public bool Sees(Bounds bounds)
            {
                bounds.Expand(EdgeMargin);
                foreach (var (position, planes) in _views)
                {
                    if ((bounds.ClosestPoint(position) - position).magnitude <= FarDistance && GeometryUtility.TestPlanesAABB(planes, bounds))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        // 카메라가 타이틀↔대기실을 옮겨 가는 길. 위치는 두 자리 사이를 고르게, 방향은 앞·중간·뒤 셋을 모두 본다
        // (OutgameCameraRig는 위치와 방향이 따로 따라가서 그 사이 어떤 조합이든 나올 수 있다).
        private static ViewSet PathView(Camera template, Transform title, Transform lobby)
        {
            const int steps = 8;
            var cameras = new List<Camera>();
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                var position = Vector3.Lerp(title.position, lobby.position, t);
                foreach (var r in new[] { 0f, t, 1f })
                {
                    var copy = new GameObject("PathView").AddComponent<Camera>();
                    copy.CopyFrom(template);
                    copy.aspect = template.aspect;
                    copy.transform.SetPositionAndRotation(position, Quaternion.Slerp(title.rotation, lobby.rotation, r));
                    cameras.Add(copy);
                }
            }

            var view = new ViewSet(cameras);
            foreach (var c in cameras)
            {
                Object.DestroyImmediate(c.gameObject);
            }

            return view;
        }

        // 바다 높이: 환경 프리팹의 바다 타일 높이.
        private static float? SeaLevel(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name.StartsWith("Water (")) return t.position.y;
            }

            return null;
        }

        // 환경: 바다 타일(5x5) 중 안 보이는 타일과 물속 효과(카메라가 물 밖에 있으니 안 보임)를 지운다. 물 셰이더는 그대로.
        // 환경 프리팹(WorldGen)과의 연결을 끊고 이 배경 안에서만 지운다. 원래 프리팹은 그대로다.
        private static int CullEnvironment(Transform root, ViewSet view)
        {
            var atmosphere = root.GetComponentInChildren<IslandAtmosphere>(true);
            if (atmosphere == null) return 0;
            var env = atmosphere.transform;
            while (env.parent != null && env.parent != root) env = env.parent;
            if (PrefabUtility.IsPartOfPrefabInstance(env.gameObject))
            {
                PrefabUtility.UnpackPrefabInstance(env.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }

            int removed = 0;
            foreach (var t in env.GetComponentsInChildren<Transform>(true))
            {
                if (t == null) continue;
                bool underwater = t.name.StartsWith("Underwater");
                bool hiddenTile = t.name.StartsWith("Water (") && !SeesRenderers(view, t);
                if (underwater || hiddenTile)
                {
                    Object.DestroyImmediate(t.gameObject);
                    removed++;
                }
            }

            return removed;
        }

        private static bool SeesRenderers(ViewSet view, Transform t)
        {
            var renderers = t.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return true;
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            // 물결이 위아래로 움직이니 높이를 넉넉히 본다.
            bounds.Expand(new Vector3(0f, 4f, 0f));
            return view.Sees(bounds);
        }

        // 섬 아래 오브젝트(나무·바위·소품·랜드마크) 중 어느 카메라에도 안 걸리는 것, 그리고 대기실 무대를 가리는 것을 지운다.
        // 한 오브젝트의 그림(Renderer)을 모두 묶은 상자로 본다. 지형(Terrain)은 따로 본다.
        private static int CullObjects(ViewSet view, Bounds clear, Transform island)
        {
            int removed = 0;
            foreach (var group in Groups(island))
            {
                var renderers = group.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0 || group.GetComponentInChildren<Terrain>(true) != null)
                {
                    continue;
                }

                var bounds = renderers[0].bounds;
                foreach (var r in renderers)
                {
                    bounds.Encapsulate(r.bounds);
                }

                if (bounds.Intersects(clear) || !view.Sees(bounds))
                {
                    Object.DestroyImmediate(group.gameObject);
                    removed++;
                }
            }

            return removed;
        }

        // 지울 단위: 섬 바로 아래 묶음(Objects 등)의 자식 하나하나. 묶음이 아닌 것은 그 자체.
        private static List<Transform> Groups(Transform island)
        {
            var groups = new List<Transform>();
            foreach (Transform child in island)
            {
                if (child.GetComponent<Renderer>() == null && child.childCount > 0 && child.GetComponent<Terrain>() == null)
                {
                    groups.AddRange(child.Cast<Transform>());
                }
                else
                {
                    groups.Add(child);
                }
            }

            return groups;
        }

        // 타이틀은 보기만 하므로 섬의 콜라이더와 게임 스크립트(채집, 사다리 등)를 뗀다. 환경(하늘·바다)은 손대지 않는다.
        // 다른 컴포넌트가 [RequireComponent]로 붙잡고 있는 것은 그 컴포넌트를 먼저 떼고 다음 차례에 뗀다.
        private static int StripGameParts(Transform island)
        {
            int removed = 0;
            for (int pass = 0; pass < 4; pass++)
            {
                var targets = new List<Component>();
                targets.AddRange(island.GetComponentsInChildren<Collider>(true));
                targets.AddRange(island.GetComponentsInChildren<MonoBehaviour>(true)
                    .Where(script => script != null && !KeepScripts.Contains(script.GetType().Name) && !IsRenderingPart(script)));
                bool any = false;
                foreach (var target in targets)
                {
                    if (target == null || IsRequiredByOther(target))
                    {
                        continue;
                    }

                    Object.DestroyImmediate(target);
                    removed++;
                    any = true;
                }

                if (!any)
                {
                    break;
                }
            }

            return removed;
        }

        private static bool IsRequiredByOther(Component target)
        {
            foreach (var other in target.GetComponents<Component>())
            {
                if (other == null || other == target)
                {
                    continue;
                }

                foreach (RequireComponent require in other.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                {
                    if (Requires(require.m_Type0, target) || Requires(require.m_Type1, target) || Requires(require.m_Type2, target))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool Requires(System.Type type, Component target) => type != null && type.IsInstanceOfType(target);

        // 그림에 필요한 Unity 컴포넌트(URP 볼륨·카메라 데이터·LOD 등)는 남긴다.
        private static bool IsRenderingPart(MonoBehaviour script)
        {
            var ns = script.GetType().Namespace ?? "";
            return ns.StartsWith("UnityEngine");
        }
    }
}
