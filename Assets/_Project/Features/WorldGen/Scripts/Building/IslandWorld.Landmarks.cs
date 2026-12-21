using System;
using ProjectCE.Core;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01·기준 섬 배치 L02: 필수 구조물을 프랍으로 놓고, 검증된 시드 목록에서 시드를 고릅니다.
    /// 지형(절벽 고원·동굴 뒤 둔덕·연못 바닥)은 생성 단계에서 이미 다듬어져 있으므로 여기서는 모델만 얹습니다.
    /// 인위적인 도형·벽은 쓰지 않습니다. 사다리는 플레이어가 만들어 놓고(정해진 자리에 붙음), 기장은 탈출 기능이 자리를 받아 세웁니다.
    /// </summary>
    public sealed partial class IslandWorld
    {
        [Tooltip("검증된 시드 목록(메뉴 ProjectCE > WorldGen > 시드 검증으로 만듦). 있으면 새 섬은 이 목록에서 고릅니다.")]
        [SerializeField] private TextAsset _validatedSeeds;

        [Serializable]
        private sealed class SeedList
        {
            public int genVersion;
            public string settings;
            public long[] seeds;
        }

        /// <summary>새 게임용 시드. 검증된 목록이 맞으면 거기서, 아니면 무작위로 고릅니다(L01-01).</summary>
        public ulong NewSeed()
        {
            if (_validatedSeeds != null)
            {
                var list = JsonUtility.FromJson<SeedList>(_validatedSeeds.text);
                string fingerprint = _settings != null ? _settings.Fingerprint() : "";
                if (list == null || list.seeds == null || list.seeds.Length == 0)
                    Debug.LogWarning("[IslandWorld] 검증된 시드 목록이 비어 있습니다. 무작위 시드를 씁니다.", this);
                else if (list.genVersion != IslandMapGenerator.GenVersion || list.settings != fingerprint)
                    Debug.LogWarning($"[IslandWorld] 검증된 시드 목록이 지금 생성 규칙(v{IslandMapGenerator.GenVersion})·설정과 맞지 않습니다. 시드 검증을 다시 돌리세요. 무작위 시드를 씁니다.", this);
                else
                    return (ulong)list.seeds[(int)(IslandSeeds.NewRandom() % (ulong)list.seeds.Length)];
            }
            return IslandSeeds.NewRandom();
        }

        // problems: 미리 계산한 검증 결과(IslandPrebuilt). 없으면 여기서 검사한다.
        private void ReportValidation(System.Collections.Generic.List<string> problems = null)
        {
            problems ??= IslandValidator.Check(Map);
            if (problems.Count == 0) Debug.Log($"[IslandWorld] 시드 {Map.Seed} 필수 구조물 검증 통과 (구조물 {Map.Landmarks.Count}개)", this);
            else Debug.LogWarning($"[IslandWorld] 시드 {Map.Seed} 필수 구조물 검증 실패 {problems.Count}건: " + string.Join(" / ", problems), this);
        }

        // ---------------- 프랍 배치 ----------------

        private static readonly Color PondFallbackColor = new Color(0.16f, 0.3f, 0.3f);
        private Material _pondMaterial;

        private void BuildLandmarks()
        {
            // 바닥 높이를 레이캐스트로 찾는 곳이 있어 방금 만든 오브젝트의 충돌을 먼저 반영합니다.
            Physics.SyncTransforms();
            var root = new GameObject("Landmarks").transform;
            root.SetParent(_generated, false);
            GimmickSpots.Clear();
            // 연료통·기장 자리는 탈출 기능이 받아 쓴다(들기·급유·말풍선). 지난 섬의 자리를 먼저 지운다.
            EscapeSites.Begin(root);
            _fuelSockets.Clear();
            _greatTreeDrop = null;
            _ramRock = null;
            _greatTreeShow = null;
            _ramRockShow = null;
            _denShow = null;
            // 지난 섬의 기믹 상태(박치기 횟수 등)를 지운다. 저장본·늦게 들어온 사람의 값은 섬을 다 만든 뒤에 들어온다.
            if (Application.isPlaying) GimmickStates.Clear();
            // 모양 선택만 시드에 묶습니다(배치 위치는 생성 데이터가 정함).
            var rng = new DeterministicRandom(SeedHash.Combine(Map.Seed, SeedHash.Id("landmark-props")));
            foreach (var l in Map.Landmarks)
            {
                switch (l.Kind)
                {
                    case IslandLandmarkKind.Plane:
                    {
                        var plane = _profile.DamagedPlanePrefab;
                        float yaw = l.Yaw;
                        if (plane != null)
                        {
                            // 파손된 쪽(모델 -X, 부러진 날개)이 캠프·섬을 보게 돌립니다. -X가 캠프를 보려면 앞(+Z)이 캠프 방향에서 90도 돌아가 있어야 합니다.
                            // 너무 반듯하지 않게 시드로 ±12도 흔듭니다. 별도 난수를 써서 다른 프랍 선택은 바뀌지 않게 합니다.
                            var toCamp = Map.CampPosition - l.Position;
                            if (toCamp.x * toCamp.x + toCamp.z * toCamp.z > 0.01f)
                            {
                                var wobble = new DeterministicRandom(SeedHash.Combine(Map.Seed, SeedHash.Id("plane-yaw")));
                                yaw = Mathf.Atan2(toCamp.x, toCamp.z) * Mathf.Rad2Deg + 90f + _profile.PlaneDamageYawOffset + wobble.Range(-12f, 12f);
                            }
                        }
                        var go = Place(plane != null ? plane : _profile.PlaneStandInPrefab, root, l.Position,
                            Quaternion.Euler(0f, yaw, 0f), plane != null ? 1f : _profile.PlaneStandInScale);
                        if (go != null) go.name = plane != null ? "CE_CoastalFloatplane_Damaged" : "Plane (임시: 동체 조각)";
                        // 12-10: 콜라이더가 없는 모델은 모양대로 넣는다(비행기를 뚫고 지나가지 않게).
                        ColliderFit.EnsureSolid(go);
                        // 엔딩: 연료통을 받으면 고치는 중·고친 모델로 바꾼다(탈출 기능). 같은 자리에 미리 꺼 두고 알린다.
                        // 에디터 메뉴로 섬을 만들 때는 씬에 모델이 늘지 않게 실행 중에만 놓는다.
                        GameObject repairing = null, repaired = null;
                        if (plane != null && Application.isPlaying)
                        {
                            repairing = PlaceHidden(_profile.RepairingPlanePrefab, root, l.Position, yaw, "CE_CoastalFloatplane_Repairing");
                            repaired = PlaceHidden(_profile.RepairedPlanePrefab, root, l.Position, yaw, "CE_CoastalFloatplane_Repaired");
                        }
                        EscapeSites.SetPlane(go, repairing, repaired);
                        break;
                    }
                    case IslandLandmarkKind.Cargo:
                    {
                        // 불시착 때 흩어진 화물: 2.5m 안에 4개를 기울여 흩뿌립니다.
                        for (int i = 0; i < 4; i++)
                        {
                            float a = rng.Range(0f, 360f) * Mathf.Deg2Rad, r = i == 0 ? 0f : rng.Range(1.2f, 2.6f);
                            var p = l.Position + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                            var go = OnGround(PickPrefab(_profile.CargoPrefabs, rng), root, p, rng.Range(0f, 360f), rng.Range(-8f, 8f));
                            PrepareCargo(go);
                        }
                        break;
                    }
                    case IslandLandmarkKind.ClueCargo:
                    {
                        // 단서 잔해는 다음 단서(연료통) 쪽을 향해 하나만 둡니다.
                        var go = OnGround(PickPrefab(_profile.CargoPrefabs, rng), root, l.Position, l.Yaw, rng.Range(-10f, 10f));
                        PrepareCargo(go);
                        break;
                    }
                    case IslandLandmarkKind.FuelCan:
                        BuildFuelCan(root, l, rng);
                        break;
                    case IslandLandmarkKind.Cave:
                        BuildCave(root, l, rng);
                        break;
                    case IslandLandmarkKind.WolfDen:
                        BuildWolfDen(root, l);
                        break;
                    case IslandLandmarkKind.Plateau:
                        BuildStructure(root, l, LandmarkModels.CliffPlateau, "CliffPlateau", IslandLandmarks.PlateauSink);
                        break;
                    case IslandLandmarkKind.BigTree:
                        BuildGreatTree(BuildStructure(root, l, LandmarkModels.GreatTree, "BigTree", LandmarkModels.TreeSink));
                        break;
                    case IslandLandmarkKind.RamRock:
                        BuildRamRock(BuildStructure(root, l, LandmarkModels.RamRock, "RamRock", LandmarkModels.RamRockSink));
                        break;
                    case IslandLandmarkKind.Pond:
                    case IslandLandmarkKind.BananaSpring:
                    case IslandLandmarkKind.MudWallow:
                        BuildPondSurface(root, l);
                        break;
                    case IslandLandmarkKind.River:
                        BuildRiver(root);
                        break;
                    case IslandLandmarkKind.Pilot:
                    {
                        // 기장 모델은 탈출 기능이 놓습니다(대화·말풍선이 그쪽에 있음). 여기서는 땅 높이와 방향만 알립니다.
                        var p = l.Position;
                        p.y = Map.Field.SampleHeight(p.x, p.z);
                        EscapeSites.SetCaptain(p, l.Yaw);
                        break;
                    }
                    // 거점 터는 빈 평지이고, 서식지는 구역 데이터만 있습니다(동물은 사냥 쪽이 IWildlifeHabitat.Zones로 냄).
                }
            }
            Physics.SyncTransforms();
            EscapeSites.Finish();
        }

        private void BuildFuelCan(Transform root, in IslandLandmark l, DeterministicRandom rng)
        {
            var prefab = l.Small && _profile.CrackedFuelCanPrefab != null ? _profile.CrackedFuelCanPrefab : _profile.FuelCanPrefab;
            if (prefab == null) return;
            float yaw = rng.Range(0f, 360f);
            GameObject go;
            if (_fuelSockets.TryGetValue(l.Site, out var socket))
            {
                // 나무 꼭대기, 고원 꼭대기, 바위 옆 둥지, 굴 안: 구조물 모델에 정해 둔 자리.
                go = Place(prefab, root, socket.position, Quaternion.Euler(0f, yaw, 0f), 1f);
            }
            else
            {
                go = OnGround(prefab, root, l.Position, yaw, 0f);
            }
            if (go == null) return;
            var site = IsFirstCan(l) ? FuelSite.Start : FuelSiteOf(l);
            go.name = "FuelCan_" + site;
            if (site == FuelSite.BigTree && _greatTreeDrop != null) _greatTreeDrop.Can = go;
            if (site == FuelSite.BoarHabitat && _ramRock != null) _ramRock.Can = go;
            // 기믹 카메라 연출(도입: 구조물 → 연료통).
            var show = site == FuelSite.BigTree ? _greatTreeShow : site == FuelSite.BoarHabitat ? _ramRockShow : site == FuelSite.WolfHabitat ? _denShow : null;
            if (show != null) show.Can = go;
            EscapeSites.AddFuelCan(go, site);
        }

        // 자연배치 통 가운데 시작 위치 200m 안의 첫 통인지. 생성이 첫 통을 가장 먼저 적으므로(IslandLandmarks.PlaceTraceFuel) 맨 앞의 것이다.
        // 첫 통은 탈출 개수에 들어가고 나머지 미량 통은 들어가지 않아서 구분한다(12-21 기획 C04).
        private bool IsFirstCan(in IslandLandmark l)
        {
            foreach (var other in Map.Landmarks)
                if (other.Kind == IslandLandmarkKind.FuelCan && other.Site == IslandLandmarkKind.FuelCan) return other.Position == l.Position;
            return false;
        }

        /// <summary>생성 데이터의 연료통 소속 → 탈출 기능이 양을 고르는 구조물 종류(L02).</summary>
        private static FuelSite FuelSiteOf(in IslandLandmark l)
        {
            switch (l.Site)
            {
                case IslandLandmarkKind.BaseSite: return FuelSite.Start;
                case IslandLandmarkKind.BigTree: return FuelSite.BigTree;
                case IslandLandmarkKind.Cave: return FuelSite.Cave;
                case IslandLandmarkKind.BoarHabitat: return FuelSite.BoarHabitat;
                case IslandLandmarkKind.WolfHabitat: return FuelSite.WolfHabitat;
                case IslandLandmarkKind.Plateau:
                case IslandLandmarkKind.CliffTop: return FuelSite.CliffPlateau;
                default: return FuelSite.Trace;
            }
        }

        // ---------------- 동굴 입구 ----------------

        /// <summary>
        /// 바위 굴 입구 모델(배율 1)을 고른 땅에 세우고 입구(+Z)가 시작 위치 쪽을 보게 합니다. 뒤쪽은 생성 단계에서 둔덕을 올려 두었습니다.
        /// 입구 안쪽은 검은 막으로 가리고, 모델 모양대로 부딪히게 메시 충돌체를 붙입니다. 모델이 없으면 프로필의 예전 입구를 씁니다.
        /// </summary>
        private void BuildCave(Transform root, in IslandLandmark l, DeterministicRandom rng)
        {
            var model = LandmarkModels.CaveEntrance;
            if (model == null)
            {
                BuildOldCave(root, l, rng);
                return;
            }
            var p = l.Position;
            p.y = Map.Field.SampleHeight(p.x, p.z) - 0.15f;
            var go = Place(model, root, p, Quaternion.Euler(0f, l.Yaw, 0f), 1f);
            if (go == null) return;
            go.name = "CaveEntrance";
            foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>())
            {
                var material = LandmarkModels.CaveMaterial(renderer.sharedMaterial);
                if (material != null) renderer.sharedMaterial = material;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null && renderer.GetComponent<Collider>() == null)
                    renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
            SetLayer(go.transform, WorldLayers.Obstacle);
            BuildCaveDark(go.transform, LandmarkModels.CaveDarkCenter, LandmarkModels.CaveDarkSize);
        }

        /// <summary>새 입구 모델이 없을 때: 프로필의 예전 입구(CE_Cave_01)를 같은 자리에 둡니다.</summary>
        private void BuildOldCave(Transform root, in IslandLandmark l, DeterministicRandom rng)
        {
            var prefab = PickPrefab(_profile.CaveEntrancePrefabs, rng);
            var p = l.Position;
            p.y = Map.Field.SampleHeight(p.x, p.z);
            var go = Place(prefab, root, p, Quaternion.Euler(0f, l.Yaw + _profile.CaveEntranceYawOffset, 0f), _profile.CaveEntranceScale);
            if (go == null) return;
            SetLayer(go.transform, WorldLayers.Obstacle);
            var size = _profile.CaveDarkSize;
            BuildCaveDark(go.transform, new Vector3(0f, size.y * 0.5f - 0.3f, _profile.CaveDarkDepth), size);
        }

        // ---------------- 통 자리가 있는 구조물 (늑대 굴·고원·큰 나무·박치기 바위) ----------------

        private const string FuelSocketName = "FuelSocket";
        private readonly System.Collections.Generic.Dictionary<IslandLandmarkKind, Transform> _fuelSockets = new System.Collections.Generic.Dictionary<IslandLandmarkKind, Transform>();

        /// <summary>
        /// 재질·충돌이 갖춰진 구조물 프리팹을 생성 단계가 고르게 편 땅에 세우고, 프리팹 안의 연료통 자리(이름이 FuelSocket으로 끝남)를 적어 둡니다.
        /// 프리팹은 메뉴 ProjectCE > WorldGen > 구조물 프리팹 만들기가 만듭니다(늑대 굴은 받은 것 그대로).
        /// </summary>
        private GameObject BuildStructure(Transform root, in IslandLandmark l, GameObject prefab, string name, float sink)
        {
            if (prefab == null)
            {
                Debug.LogWarning($"[IslandWorld] {name} 프리팹이 없습니다. 메뉴 ProjectCE > WorldGen > 구조물 프리팹 만들기를 실행하세요.", this);
                return null;
            }
            var go = Place(prefab, root, l.Position + Vector3.down * sink, Quaternion.Euler(0f, l.Yaw, 0f), 1f);
            go.name = name;
            foreach (var t in go.GetComponentsInChildren<Transform>())
                if (t.name.EndsWith(FuelSocketName)) _fuelSockets[l.Site] = t;
            return go;
        }

        // ---------------- 큰 나무 기믹 (GDD 4-1) ----------------

        /// <summary>쓰러뜨리는 데 찍는 횟수(레벨 디자인 피드백 12-17: 40회, 여럿이 찍으면 합쳐짐. 좌클릭을 누르고 있으면 계속 찍는다).</summary>
        public const int GreatTreeStrikes = 40;
        /// <summary>쓰러진 통나무를 자르는 횟수(목재 수). 서 있을 때처럼 40번이면 너무 많아 보통 큰 나무의 최대(8번)에 맞춘다.</summary>
        public const int GreatTreeLogPieces = 8;
        // 줄기 굵기를 잴 높이(m, 도끼가 닿는 높이)와 재는 방향 수.
        private const float TrunkProbeHeight = 1.1f;
        private const int TrunkProbes = 8;

        private GreatTreeFuelDrop _greatTreeDrop;

        /// <summary>
        /// 큰 나무를 도끼로 벨 수 있게 채집 쪽에 내놓고(Core ChoppableLandmarks), 쓰러지면 윗가지의 연료통이 떨어지게 한다.
        /// 에디터 메뉴로 섬을 만들 때는 장식으로만 둔다.
        /// </summary>
        private void BuildGreatTree(GameObject tree)
        {
            _greatTreeDrop = null;
            if (tree == null || !Application.isPlaying) return;
            float radius = TrunkRadius(tree);
            if (!ChoppableLandmarks.Offer(tree, GreatTreeStrikes, GreatTreeLogPieces, radius))
            {
                Debug.LogWarning("[IslandWorld] 큰 나무를 벨 수 있게 만들지 못했습니다(채집 기능 없음). 장식으로 둡니다.", this);
                return;
            }
            _greatTreeDrop = tree.AddComponent<GreatTreeFuelDrop>();
            var field = Map.Field;
            _greatTreeDrop.Setup((x, z) => field.SampleHeight(x, z));
            _greatTreeShow = tree.AddComponent<GimmickShowcase>();
            _greatTreeShow.Setup("bigtree", GreatTreeIntroRadius, "섬에서 가장 큰 나무", "꼭대기에 연료통이 걸려 있어요. 도끼로 베어 쓰러뜨리세요");
            _greatTreeShow.SetCanView(8f, 2.5f);
        }

        // ---------------- 박치기 바위 기믹 (GDD 4-1) ----------------

        // 멧돼지 주둥이 높이쯤에서 바위 밑동 굵기를 잰다(m).
        private const float RamProbeHeight = .6f;

        private RamRockGimmick _ramRock;

        /// <summary>멧돼지가 들이받을 수 있게 바위를 등록하고, 둥지가 떨어지게 한다. 에디터 메뉴로 섬을 만들 때는 장식으로만 둔다.</summary>
        private void BuildRamRock(GameObject rock)
        {
            if (rock == null || !Application.isPlaying) return;
            float radius = TrunkRadius(rock, RamProbeHeight);
            _ramRock = rock.AddComponent<RamRockGimmick>();
            var field = Map.Field;
            _ramRock.Setup(radius, (x, z) => field.SampleHeight(x, z));
            _ramRockShow = rock.AddComponent<GimmickShowcase>();
            _ramRockShow.Setup("ramrock", RamRockIntroRadius, "목이 가는 바위", "둥지 속에 연료통이 있어요. 멧돼지가 바위를 들이받게 유도하세요");
            _ramRockShow.SetCanView(6f, 1.5f);
        }

        // 도끼 높이에서 줄기 둘레를 여러 방향으로 재어 평균 반지름(m)을 구한다. 뿌리가 퍼진 모델이라 상자 크기로는 너무 크게 나온다.
        private static float TrunkRadius(GameObject tree, float height = TrunkProbeHeight)
        {
            Physics.SyncTransforms();
            var colliders = tree.GetComponentsInChildren<Collider>();
            var center = tree.transform.position + Vector3.up * height;
            const float From = 20f;
            float sum = 0f;
            int hits = 0;
            for (int i = 0; i < TrunkProbes; i++)
            {
                var dir = Quaternion.Euler(0f, i * 360f / TrunkProbes, 0f) * Vector3.forward;
                var ray = new Ray(center + dir * From, -dir);
                float nearest = From;
                foreach (var c in colliders)
                    if (c.enabled && !c.isTrigger && c.Raycast(ray, out var hit, nearest)) nearest = hit.distance;
                if (nearest >= From) continue;
                sum += From - nearest;
                hits++;
            }
            // 재지 못하면 예전 거목 줄기 굵기.
            return hits > 0 ? Mathf.Clamp(sum / hits, .5f, 5f) : 2.6f;
        }

        // 늑대 굴 겉면에 설 수 있는 가장 높은 발 높이(굴 바닥에서 m). 굴 안 바닥은 천장 밑이라 높이와 상관없이 선다(GimmickSpots.UnderRoof).
        // 12-18 사용자: 1.5m였을 때 굴 옆쪽 1~1.5m 높이의 넓은 턱에 올라설 수 있었다. 입구 턱(0.1~0.3m)만 넘게 0.5m로 낮춘다.
        private const float DenStandHeight = .5f;

        private void BuildWolfDen(Transform root, in IslandLandmark l)
        {
            var go = BuildStructure(root, l, LandmarkModels.WolfDen, "WolfDen", 0f);
            if (go == null) return;
            // 받은 프리팹은 모두 기본 레이어라, 길 찾기·건축이 알아보게 부딪히는 것만 장애물로 옮긴다.
            foreach (var c in go.GetComponentsInChildren<Collider>()) c.gameObject.layer = WorldLayers.Obstacle;
            if (!Application.isPlaying) return;
            // 기믹 카메라 연출: 입구 쪽(굴 방향 앞)에서 굴 안 연료통을 들여다본다. 우두머리를 잡으면 다시 보여 준다.
            var entrance = Quaternion.Euler(0f, l.Yaw, 0f) * Vector3.forward;
            _denShow = go.AddComponent<GimmickShowcase>();
            _denShow.Setup("wolfden", WolfDenIntroRadius, "늑대 굴", "굴 안에 연료통이 있어요. 우두머리 늑대를 잡아야 꺼낼 수 있어요", entrance);
            // 우두머리를 잡았을 때 굴을 비추는 해결 연출은 두지 않는다(12-17 사용자).
            // 굴 안 둥지: 새끼 늑대를 눕혀 둘 자리(사냥 기능이 읽음).
            foreach (var t in go.GetComponentsInChildren<Transform>())
            {
                if (!t.name.EndsWith("Nest")) continue;
                var bounds = new Bounds(t.position, Vector3.zero);
                foreach (var r in t.GetComponentsInChildren<Renderer>()) bounds.Encapsulate(r.bounds);
                GimmickSpots.Set(GimmickSpots.WolfDenNest, new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                break;
            }
            // 굴 지붕(바위 언덕 겉면) 위로는 올라가지 못하게 한다(12-17 사용자). 겉면은 굴 바닥에서 DenStandHeight까지만 설 수 있고
            // 그보다 높이 오르면 미끄러져 바깥으로 내려온다. 굴 안은 천장 밑이라 걸어 다닌다(사냥 기능의 생존자·짐승 이동이 읽음).
            float floor = go.transform.position.y;
            if (GimmickSpots.TryGet(GimmickSpots.WolfDenNest, out var nest)) floor = Mathf.Max(floor, nest.y);
            foreach (var c in go.GetComponentsInChildren<Collider>())
                if (!c.isTrigger) GimmickSpots.SetNoStand(c, go.transform.position, floor + DenStandHeight);
            if (_fuelSockets.TryGetValue(l.Site, out var socket))
            {
                float lookIn = DenLookIn(go, socket.position, entrance);
                _denShow.SetCanView(lookIn, 1.4f);
                // 도입: 굴 → 걸어 나오는 우두머리 → 입구를 따라 굴 안으로 들어가 연료통(12-17 사용자: 예전에는 위에서 굴 지붕을 뚫고 들어갔음).
                var inside = socket.position;
                float mouth = Mathf.Max(1f, lookIn - .8f);
                _denShow.SetIntro(show => DenIntro(show, inside, entrance, mouth));
            }
        }

        // ---------------- 기믹 카메라 연출 (12-16) ----------------

        // 늑대 굴 도입 컷 시간(초)과 자리(m): 우두머리를 입구 밖 DenBossView에서 보고, 입구 밖 DenEnterFrom에서 굴 안 통 앞 DenCanGap까지 들어간다.
        private const float DenWideSeconds = 2.2f, DenBossSeconds = 3.4f, DenEnterSeconds = 3.6f;
        private const float DenBossView = 7f, DenBossHeight = 2.2f, DenEnterFrom = 3f, DenEnterHeight = 1.5f, DenCanGap = 2.2f, DenCanHeight = 1.1f;

        private GimmickCutscene.Shot[] DenIntro(GimmickShowcase show, Vector3 inside, Vector3 entrance, float mouth)
        {
            // 입구(바닥 높이는 통 자리). 입구 밖 자리는 땅이 더 높으면 땅 위로.
            var door = inside + entrance * mouth;
            System.Func<Vector3> boss = () => (GimmickCutscene.SubjectAt("wolfden.boss") ?? door) + Vector3.up;
            var watch = Above(door + entrance * DenBossView, DenBossHeight);
            var enter = Above(door + entrance * DenEnterFrom, DenEnterHeight);
            var near = inside + entrance * DenCanGap + Vector3.up * DenCanHeight;
            var can = show.CanProp;
            System.Func<Vector3> canAt = () => (can != null ? can.transform.position : inside) + Vector3.up * .4f;
            return new[]
            {
                show.StructureShot(DenWideSeconds),
                new GimmickCutscene.Shot { Focus = boss, Eye = () => watch, Seconds = DenBossSeconds, Caption = "굴을 지키는 우두머리 늑대" },
                new GimmickCutscene.Shot { Focus = canAt, Eye = () => enter, EyeEnd = () => near, Seconds = DenEnterSeconds, Caption = show.CanCaption },
            };
        }

        private Vector3 Above(Vector3 p, float height)
        {
            p.y = Mathf.Max(p.y, Map.Field.SampleHeight(p.x, p.z)) + height;
            return p;
        }

        // 처음 이만큼(m) 안에 들어오면 도입 연출을 보여 준다.
        // 12-17 사용자: 모두 60m.
        private const float GreatTreeIntroRadius = 60f, RamRockIntroRadius = 60f, WolfDenIntroRadius = 60f;

        private GimmickShowcase _greatTreeShow, _ramRockShow, _denShow;

        // 굴 안 통을 입구 밖에서 들여다볼 거리(m): 입구 쪽 멀리서 통으로 쏜 선이 굴 벽에 막히면 그 바로 바깥, 막히지 않으면 6m.
        private static float DenLookIn(GameObject den, Vector3 socket, Vector3 entrance)
        {
            const float From = 25f;
            Physics.SyncTransforms();
            var start = socket + Vector3.up * 1.2f + entrance * From;
            var ray = new Ray(start, -entrance);
            float nearest = From;
            foreach (var c in den.GetComponentsInChildren<Collider>())
                if (c.enabled && !c.isTrigger && c.Raycast(ray, out var hit, nearest)) nearest = hit.distance;
            return nearest < From - .5f ? Mathf.Clamp(From - nearest + .8f, 3f, 20f) : 6f;
        }

        /// <summary>화물 잔해를 길을 막는 물체로 만들고, 한 번 뒤질 수 있게 채집 쪽에 내놓는다(Core SearchableWreckage).</summary>
        private void PrepareCargo(GameObject go)
        {
            if (go == null) return;
            SetLayer(go.transform, WorldLayers.Obstacle);
            var p = go.transform.position;
            SearchableWreckage.Offer(go, SeedHash.Combine(Seed, SeedHash.Id("wreckage-loot"), (ulong)(uint)Mathf.RoundToInt(p.x * 10f), (ulong)(uint)Mathf.RoundToInt(p.z * 10f)));
        }

        /// <summary>지면에 붙이고 지면 기울기를 따라 눕힙니다(조금 더 흔들어 떨어진 느낌).</summary>
        private GameObject OnGround(GameObject prefab, Transform parent, Vector3 position, float yaw, float tilt)
        {
            if (prefab == null) return null;
            position.y = Map.Field.SampleHeight(position.x, position.z);
            var normal = Map.Field.SampleNormal(position.x, position.z);
            var rot = Quaternion.FromToRotation(Vector3.up, normal) * Quaternion.Euler(tilt, yaw, tilt * 0.5f);
            return Place(prefab, parent, position, rot, 1f);
        }

        private static GameObject Place(GameObject prefab, Transform parent, Vector3 position, Quaternion rotation, float scale)
        {
            if (prefab == null) return null;
            var pt = prefab.transform;
            var go = Spawn(prefab, position, rotation * pt.localRotation, parent);
            go.transform.localScale = pt.localScale * scale;
            return go;
        }

        private static GameObject PlaceHidden(GameObject prefab, Transform parent, Vector3 position, float yaw, string name)
        {
            var go = Place(prefab, parent, position, Quaternion.Euler(0f, yaw, 0f), 1f);
            if (go == null) return null;
            go.name = name;
            ColliderFit.EnsureSolid(go);
            go.SetActive(false);
            return go;
        }

        private static GameObject PickPrefab(GameObject[] prefabs, DeterministicRandom rng)
        {
            if (prefabs == null || prefabs.Length == 0) return null;
            var p = prefabs[rng.Range(0, prefabs.Length)];
            if (p != null) return p;
            foreach (var other in prefabs) if (other != null) return other;
            return null;
        }

        /// <summary>
        /// 연못 수면. 바닥은 생성 단계에서 지형이 파 놓았으므로, 가운데서 방사형으로 물가(지면이 수면보다 높아지는 곳)까지
        /// 늘린 물 메시를 만듭니다. 사각 판이 둑 밖으로 비치지 않고 물가 모양을 그대로 따라갑니다.
        /// </summary>
        private void BuildPondSurface(Transform root, in IslandLandmark l)
        {
            const int Rays = PondShape.Rays;
            const float Overlap = 0.6f;
            var shore = PondShape.ShoreRadii(Map.Field, l);
            var vertices = new Vector3[Rays + 1];
            var triangles = new int[Rays * 3];
            vertices[0] = Vector3.zero;
            for (int i = 0; i < Rays; i++)
            {
                var dir = PondShape.Direction(i);
                // 물가 아래로 조금 더 넣어 틈이 보이지 않게 합니다(넘친 부분은 지형에 가려짐).
                vertices[i + 1] = dir * (shore[i] + Overlap);
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % Rays + 1;
                triangles[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = "PondWater" };
            var radial = new Vector2[vertices.Length];
            for (int i = 0; i < Rays; i++)
                radial[i + 1].x = (shore[i] + Overlap) / Mathf.Max(.1f, shore[i]);
            mesh.vertices = vertices;
            mesh.uv2 = radial;
            mesh.triangles = triangles;
            var uv = new Vector2[vertices.Length];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(vertices[i].x, vertices[i].z) * 0.1f;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            var go = new GameObject("PondWater");
            go.transform.SetParent(root, false);
            go.transform.position = l.Position;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (l.Kind == IslandLandmarkKind.MudWallow)
            {
                go.name = "MudWallow";
                renderer.sharedMaterial = LandmarkModels.Mud;
                // 둘레 진흙땅과 이어져 보이게 지면 진흙 그림을 같이 쓴다.
                int mud = Map.Rules.Surface.Mud;
                if (mud >= 0 && mud < _profile.Layers.Length && _profile.Layers[mud] != null)
                {
                    var look = new MaterialPropertyBlock();
                    look.SetTexture("_BaseMap", _profile.Layers[mud].diffuseTexture);
                    look.SetVector("_BaseMap_ST", new Vector4(2f, 2f, 0f, 0f));
                    renderer.SetPropertyBlock(look);
                }
                return;
            }
            renderer.sharedMaterial = _profile.PondWaterMaterial != null ? _profile.PondWaterMaterial : PondMaterial();
            // 물가 꾸미기 모델은 연못 크기에 맞춘 것이라 작은 샘에는 쓰지 않는다(바위로 둘러 있음).
            if (_profile.PondShorePrefab != null && l.Kind == IslandLandmarkKind.Pond)
            Spawn(_profile.PondShorePrefab, go.transform.position, go.transform.rotation, go.transform);
        }

        private Material _caveDarkMaterial;

        /// <summary>
        /// 동굴 입구 안쪽을 검게 막아 속이 보이지 않게 합니다. 나중에 장소 전환 트리거를 이 자리(CaveDark)에 붙입니다.
        /// 입구 모델 안에 자식으로 두어 모델 배율·방향을 그대로 따릅니다(모델 앞 = +Z, 막은 앞을 봄).
        /// </summary>
        private void BuildCaveDark(Transform entrance, Vector3 center, Vector2 size)
        {
            var dark = RuntimeMaterials.CreatePrimitive(PrimitiveType.Quad);
            dark.name = "CaveDark";
            // 안으로 들어가지 못하게 막는다(L01 3-2). 얇은 판은 뚫릴 수 있어 두께가 있는 상자로 바꾼다.
            Remove(dark.GetComponent<Collider>());
            dark.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, .6f);
            dark.layer = WorldLayers.Obstacle;
            var t = dark.transform;
            t.SetParent(entrance, false);
            // 아래 가장자리는 땅속으로 조금 넣어 바닥 틈이 보이지 않게 합니다.
            t.localPosition = center;
            // 기본 Quad는 앞면이 -Z를 봅니다. 입구 앞(+Z)에서 보이도록 뒤집습니다.
            t.localRotation = Quaternion.Euler(0f, 180f, 0f);
            t.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = dark.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _profile.CaveDarkMaterial != null ? _profile.CaveDarkMaterial : CaveDarkMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private Material CaveDarkMaterial()
        {
            if (_caveDarkMaterial != null) return _caveDarkMaterial;
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            _caveDarkMaterial = new Material(shader) { name = "CaveDark (임시)", color = Color.black };
            if (_caveDarkMaterial.HasProperty("_BaseColor")) _caveDarkMaterial.SetColor("_BaseColor", Color.black);
            return _caveDarkMaterial;
        }

        private Material PondMaterial()
        {
            if (_pondMaterial != null) return _pondMaterial;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            _pondMaterial = new Material(shader) { name = "PondWater (임시)", color = PondFallbackColor };
            if (_pondMaterial.HasProperty("_BaseColor")) _pondMaterial.SetColor("_BaseColor", PondFallbackColor);
            if (_pondMaterial.HasProperty("_Smoothness")) _pondMaterial.SetFloat("_Smoothness", 0.92f);
            return _pondMaterial;
        }

        // ---------------- 민물 ----------------

        /// <summary>
        /// 연못 수면 근처면 민물. IWaterMap.WaterNear가 바다보다 먼저 봅니다.
        /// 예전에는 연못 가운데서 반지름(PondRadius×1.4 ≈ 9.8m) 원으로만 봐서, 물가가 좁게 들어간 쪽에서는 물에서 몇 m 떨어져도
        /// 물을 뜰 수 있었습니다. 이제 수면 메시와 같은 물가 모양(PondShape)에서 reach 안인지 봅니다.
        /// </summary>
        private bool FreshWaterNear(Vector3 position, float reach)
        {
            foreach (var pond in PondShapes())
            {
                if (position.y >= pond.Center.y + 2f) continue;
                if (pond.Within(position.x, position.z, reach)) return true;
            }
            return Map.River != null && Map.River.Near(position.x, position.z, reach, out float river, out _) && Mathf.Abs(position.y - river) < 2f;
        }

        private IslandMap _pondShapesMap;
        private readonly System.Collections.Generic.List<PondShape> _pondShapes = new System.Collections.Generic.List<PondShape>();

        /// <summary>섬의 연못 물가 모양들. 섬을 새로 만들면 다음에 읽을 때 다시 잽니다.</summary>
        private System.Collections.Generic.List<PondShape> PondShapes()
        {
            if (_pondShapesMap == Map) return _pondShapes;
            _pondShapes.Clear();
            _pondShapesMap = Map;
            if (Map == null) return _pondShapes;
            foreach (var l in Map.Landmarks)
                if (l.Kind == IslandLandmarkKind.Pond || l.Kind == IslandLandmarkKind.BananaSpring) _pondShapes.Add(new PondShape(Map.Field, l));
            return _pondShapes;
        }

        /// <summary>
        /// 연못 하나의 물가 모양. 가운데서 Rays 방향으로 지면이 수면보다 높아지는 곳까지의 거리(BuildPondSurface가 물을 그리는 범위).
        /// 연못은 노이즈로 흔든 모양이라 원으로 보면 물가가 좁은 쪽에서 실제 물보다 몇 m 밖까지 물로 잡힙니다.
        /// </summary>
        private sealed class PondShape
        {
            public const int Rays = 48;
            private const float Step = 0.5f;

            public readonly Vector3 Center;
            private readonly float[] _shore;
            private readonly float _maxShore;

            public PondShape(IslandHeightField field, in IslandLandmark l)
            {
                Center = l.Position;
                _shore = ShoreRadii(field, l);
                foreach (float r in _shore) _maxShore = Mathf.Max(_maxShore, r);
            }

            public static Vector3 Direction(int i)
            {
                float a = i * 2f * Mathf.PI / Rays;
                return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            }

            public static float[] ShoreRadii(IslandHeightField field, in IslandLandmark l)
            {
                float maxReach = l.Radius * 2f + 6f;
                var shore = new float[Rays];
                for (int i = 0; i < Rays; i++)
                {
                    var dir = Direction(i);
                    float r = Step;
                    while (r < maxReach && field.SampleHeight(l.Position.x + dir.x * r, l.Position.z + dir.z * r) < l.Position.y) r += Step;
                    shore[i] = r;
                }
                return shore;
            }

            /// <summary>(x, z)가 물 안에 있는지. 이웃한 두 방향의 물가 거리를 각도로 섞어 그 방향 물가와 비교합니다.</summary>
            public bool Contains(float x, float z)
            {
                float dx = x - Center.x, dz = z - Center.z, d2 = dx * dx + dz * dz;
                if (d2 > _maxShore * _maxShore) return false;
                float a = Mathf.Atan2(dz, dx);
                if (a < 0f) a += 2f * Mathf.PI;
                float k = a / (2f * Mathf.PI) * Rays;
                int i = Mathf.FloorToInt(k) % Rays;
                float r = Mathf.Lerp(_shore[i], _shore[(i + 1) % Rays], k - Mathf.Floor(k));
                return d2 < r * r;
            }

            /// <summary>(x, z)가 물 안이거나, 물가선에서 reach(m) 안인지.</summary>
            public bool Within(float x, float z, float reach)
            {
                float dx = x - Center.x, dz = z - Center.z, outer = _maxShore + reach;
                if (dx * dx + dz * dz > outer * outer) return false;
                if (Contains(x, z)) return true;
                if (reach <= 0f) return false;
                var p = new Vector2(dx, dz);
                var prev = Edge(Rays - 1);
                for (int i = 0; i < Rays; i++)
                {
                    var cur = Edge(i);
                    if (SegmentDistanceSq(p, prev, cur) <= reach * reach) return true;
                    prev = cur;
                }
                return false;
            }

            private Vector2 Edge(int i)
            {
                var dir = Direction(i);
                return new Vector2(dir.x, dir.z) * _shore[i];
            }

            private static float SegmentDistanceSq(Vector2 p, Vector2 a, Vector2 b)
            {
                var ab = b - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                return (a + ab * t - p).sqrMagnitude;
            }
        }
    }
}
