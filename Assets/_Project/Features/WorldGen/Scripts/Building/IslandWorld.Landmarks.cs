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

        private void ReportValidation()
        {
            var problems = IslandValidator.Check(Map);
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
            // 연료통·기장 자리는 탈출 기능이 받아 쓴다(들기·급유·말풍선). 지난 섬의 자리를 먼저 지운다.
            EscapeSites.Begin(root);
            _plateau = null;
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
                            if (go != null) SetLayer(go.transform, WorldLayers.Obstacle);
                        }
                        break;
                    }
                    case IslandLandmarkKind.ClueCargo:
                    {
                        // 단서 잔해는 다음 단서(연료통) 쪽을 향해 하나만 둡니다.
                        var go = OnGround(PickPrefab(_profile.CargoPrefabs, rng), root, l.Position, l.Yaw, rng.Range(-10f, 10f));
                        if (go != null) SetLayer(go.transform, WorldLayers.Obstacle);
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
                        BuildCliffPlateau(root, l);
                        break;
                    case IslandLandmarkKind.BigTree:
                        BuildBigTree(root, l, rng);
                        break;
                    case IslandLandmarkKind.Ladder:
                        if (l.Site == IslandLandmarkKind.Plateau) BuildCliffLadderAnchor(root, l);
                        break;
                    case IslandLandmarkKind.Pond:
                        BuildPondSurface(root, l);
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
            if (l.Site == IslandLandmarkKind.BigTree)
            {
                // 큰 나무 둥지 발판 위(사다리로 올라감). 줄기가 발판 가운데를 지나므로 사다리 쪽에서 옆으로 돌린 자리에 둡니다.
                var p = l.Position;
                var toCamp = Map.CampPosition - p;
                toCamp.y = 0f;
                if (toCamp.sqrMagnitude < 1e-4f) toCamp = Vector3.back;
                p += Quaternion.Euler(0f, 70f, 0f) * toCamp.normalized * LandmarkModels.TreeCanRadius;
                p.y = Map.Field.SampleHeight(p.x, p.z) - LandmarkModels.TreeSink + LandmarkModels.TreePlatformTop;
                go = Place(prefab, root, p, Quaternion.Euler(0f, yaw, 0f), 1f);
            }
            else if (l.Site == IslandLandmarkKind.Plateau && _plateau != null && SurfaceUnder(l.Position, out var top))
            {
                // 절벽 고원 모델 아래층 윗면 위(사다리로 올라감).
                go = Place(prefab, root, top, Quaternion.Euler(0f, yaw, 0f), 1f);
            }
            else
            {
                go = OnGround(prefab, root, l.Position, yaw, 0f);
            }
            if (go == null) return;
            var site = FuelSiteOf(l);
            go.name = "FuelCan_" + site;
            EscapeSites.AddFuelCan(go, site);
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

        // ---------------- 늑대 굴 ----------------

        /// <summary>
        /// 늑대 서식지 가운데의 뼈 굴(예전 동굴 입구 모델)을 세웁니다. 입구(+Z)가 시작 위치 쪽을 보고, 뒤쪽은 생성 단계에서 둔덕을 올려 두었습니다.
        /// 입구 안쪽은 검은 막으로 가리고, 모델 모양대로 부딪히게 메시 충돌체를 붙입니다.
        /// </summary>
        private void BuildWolfDen(Transform root, in IslandLandmark l)
        {
            var model = LandmarkModels.WolfDen;
            if (model == null) return;
            var p = l.Position;
            p.y = Map.Field.SampleHeight(p.x, p.z) - 0.15f;
            var go = Place(model, root, p, Quaternion.Euler(0f, l.Yaw, 0f), 1f);
            if (go == null) return;
            go.name = "WolfDen";
            Texture(go, LandmarkModels.WolfDenMaterial);
            SetLayer(go.transform, WorldLayers.Obstacle);
            BuildCaveDark(go.transform, LandmarkModels.WolfDenDarkCenter, LandmarkModels.WolfDenDarkSize);
        }

        // ---------------- 절벽 고원 ----------------

        private GameObject _plateau;

        /// <summary>
        /// 절벽 고원 모델(12-10 사용자 모델)을 생성 단계가 고르게 편 땅에 세웁니다. 밑동은 PlateauSink만큼 묻고, 사다리 쪽(+Z)이 시작 위치를 봅니다.
        /// 올라서고 부딪히게 모델 모양 그대로 메시 충돌체를 붙입니다. 연료통·사다리 자리는 이 모델 윗면에 맞춥니다(SurfaceUnder).
        /// </summary>
        private void BuildCliffPlateau(Transform root, in IslandLandmark l)
        {
            _plateau = null;
            var model = LandmarkModels.CliffPlateau;
            if (model == null)
            {
                Debug.LogWarning("[IslandWorld] 절벽 고원 모델(CE_CliffPlateau)이 없습니다. Resources/WorldGen/Landmarks에 넣으세요.", this);
                return;
            }
            var p = l.Position;
            p.y -= IslandLandmarks.PlateauSink;
            var go = Place(model, root, p, Quaternion.Euler(0f, l.Yaw, 0f), 1f);
            if (go == null) return;
            go.name = "CliffPlateau";
            Texture(go, LandmarkModels.CliffPlateauMaterial);
            SetLayer(go.transform, WorldLayers.Obstacle);
            _plateau = go;
            Physics.SyncTransforms();
        }

        /// <summary>at 위에서 아래로 쏴 절벽 고원 모델 윗면을 찾습니다.</summary>
        private bool SurfaceUnder(Vector3 at, out Vector3 point)
        {
            point = at;
            if (_plateau == null) return false;
            var ray = new Ray(new Vector3(at.x, at.y + 60f, at.z), Vector3.down);
            foreach (var c in _plateau.GetComponentsInChildren<Collider>())
                if (c.Raycast(ray, out var hit, 200f))
                {
                    point = hit.point;
                    return true;
                }
            return false;
        }

        /// <summary>모델 재질에 텍스처를 넣고, 모양 그대로 부딪히게 메시 충돌체를 붙입니다.</summary>
        private static void Texture(GameObject go, Func<Material, Material> material)
        {
            foreach (var renderer in go.GetComponentsInChildren<MeshRenderer>())
            {
                var m = material(renderer.sharedMaterial);
                if (m != null) renderer.sharedMaterial = m;
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null && filter.sharedMesh != null && renderer.GetComponent<Collider>() == null)
                    renderer.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
            }
        }

        // ---------------- 큰 나무 ----------------

        /// <summary>
        /// 큰 나무 모델(배율 1)을 세웁니다. 둥지 발판에 올라설 수 있게 충돌체를 붙이고, 사다리 걸 쪽(가지 사이)이 시작 위치를 보게 돌립니다.
        /// 사다리 자리를 남기고, 수관은 가까이 가면 반투명해집니다. 모델이 없으면 프로필의 큰 나무(야자수 확대)를 씁니다.
        /// </summary>
        private void BuildBigTree(Transform root, in IslandLandmark l, DeterministicRandom rng)
        {
            var model = LandmarkModels.BigTree;
            var p = l.Position;
            p.y = Map.Field.SampleHeight(p.x, p.z) - LandmarkModels.TreeSink;
            if (model == null)
            {
                var old = Place(PickPrefab(_profile.BigTreePrefabs, rng), root, p, Quaternion.Euler(0f, l.Yaw, 0f), _profile.BigTreeScale);
                if (old == null) return;
                old.name = "BigTree";
                SetLayer(old.transform, WorldLayers.Obstacle);
                return;
            }
            var toCamp = Map.CampPosition - p;
            toCamp.y = 0f;
            if (toCamp.sqrMagnitude < 1e-4f) toCamp = Vector3.back;
            toCamp.Normalize();
            float campBearing = Mathf.Atan2(toCamp.x, toCamp.z) * Mathf.Rad2Deg;
            var go = Place(model, root, p, Quaternion.Euler(0f, campBearing - LandmarkModels.TreeLadderBearing, 0f), 1f);
            if (go == null) return;
            go.name = "BigTree";
            SetLayer(go.transform, WorldLayers.Obstacle);

            // 충돌: 줄기(판뿌리·가지 포함)와 발판은 모델 모양 그대로 둡니다. 수관·잔가지는 부딪히지 않습니다.
            // 12-11 사용자: 캡슐(반지름 2.6m)이 밑동(3~3.4m)·판뿌리보다 가늘어 줄기 안으로 들어가서 줄기 메시로 바꿨다(모델은 읽기 켬, LandmarkModelImport).
            bool trunkMesh = false;
            var canopy = new System.Collections.Generic.List<Renderer>();
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
            {
                string part = filter.gameObject.name;
                if (part.StartsWith("Trunk") && filter.sharedMesh != null && filter.sharedMesh.isReadable)
                {
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    trunkMesh = true;
                }
                if (part.StartsWith("Platform") && filter.sharedMesh != null)
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                if (part.StartsWith("Canopy"))
                {
                    var r = filter.GetComponent<Renderer>();
                    if (r != null) canopy.Add(r);
                }
            }
            if (canopy.Count > 0) go.AddComponent<BigTreeCanopyFade>().SetCanopy(canopy.ToArray());
            if (!trunkMesh)
            {
                // 줄기 메시를 못 읽으면 예전처럼 캡슐.
                var trunk = go.AddComponent<CapsuleCollider>();
                trunk.radius = LandmarkModels.TreeTrunkRadius;
                trunk.height = LandmarkModels.TreeTrunkHeight;
                trunk.center = new Vector3(0f, LandmarkModels.TreeTrunkHeight * 0.5f, 0f);
            }

            // 사다리 자리: 시작 위치 쪽 발판 가장자리에 윗부분을 걸치고, 발은 높이에 맞춰 줄기에서 떨어뜨립니다(사다리 기울기와 같은 비율).
            float topY = p.y + LandmarkModels.TreePlatformTop;
            var top = p + toCamp * LandmarkModels.TreePlatformEdge;
            top.y = topY;
            var foot = top;
            for (int i = 0; i < 2; i++)
            {
                float rise = topY - foot.y;
                foot = p + toCamp * (LandmarkModels.TreePlatformEdge + Mathf.Max(0.3f, rise * 0.27f));
                foot.y = Map.Field.SampleHeight(foot.x, foot.z);
            }
            var landing = p + toCamp * (LandmarkModels.TreePlatformEdge - 1f);
            landing.y = topY;
            AddLadderAnchor(root, "LadderSpot_BigTree", foot, top, landing, toCamp);
        }

        /// <summary>절벽 고원 사다리 자리: 생성 단계가 잰 벽 밑(발)과 가장자리까지의 거리로 만들고, 높이는 모델 윗면에서 잽니다.</summary>
        private void BuildCliffLadderAnchor(Transform root, in IslandLandmark l)
        {
            var front = Quaternion.Euler(0f, l.Yaw, 0f) * Vector3.forward;
            var foot = l.Position;
            foot.y = Map.Field.SampleHeight(foot.x, foot.z);
            var top = foot - front * l.Radius;
            var landing = top - front * 1.2f;
            if (_plateau != null && SurfaceUnder(top, out var topHit) && SurfaceUnder(landing, out var landHit))
            {
                top = topHit;
                landing = landHit;
            }
            else
            {
                top.y = Map.Field.SampleHeight(top.x, top.z);
                landing.y = Map.Field.SampleHeight(landing.x, landing.z);
            }
            AddLadderAnchor(root, "LadderSpot_CliffPlateau", foot, top, landing, front);
        }

        private static void AddLadderAnchor(Transform root, string name, Vector3 foot, Vector3 top, Vector3 landing, Vector3 front)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.position = foot;
            go.AddComponent<LadderAnchorMarker>().Set(foot, top, landing, front);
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
            if (l.Radius >= IslandLandmarks.LakeRadius)
            {
                Vector3 delta = l.Position - Map.CampPosition;
                Debug.Log($"[Lake] 호수 중심 {l.Position}, 시작 지점 기준 X {delta.x:F0}m, Z {delta.z:F0}m", this);
            }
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
            renderer.sharedMaterial = _profile.PondWaterMaterial != null ? _profile.PondWaterMaterial : PondMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (_profile.PondShorePrefab != null)
            {
                var bank = Spawn(_profile.PondShorePrefab, go.transform.position, go.transform.rotation, go.transform);
                if (l.Radius >= IslandLandmarks.LakeRadius && bank.TryGetComponent(out PondBankFit fit))
                    fit.BuildLakeShore(Map.Seed);
            }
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
            // 충돌 없음: 지금은 막기만 하고, 들어가는 기믹은 나중에 트리거로 만듭니다.
            Remove(dark.GetComponent<Collider>());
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
            return false;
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
                if (l.Kind == IslandLandmarkKind.Pond) _pondShapes.Add(new PondShape(Map.Field, l));
            return _pondShapes;
        }

        /// <summary>
        /// 연못 하나의 물가 모양. 가운데서 Rays 방향으로 지면이 수면보다 높아지는 곳까지의 거리(BuildPondSurface가 물을 그리는 범위).
        /// 연못은 노이즈로 흔든 모양이라 원으로 보면 물가가 좁은 쪽에서 실제 물보다 몇 m 밖까지 물로 잡힙니다.
        /// </summary>
        private sealed class PondShape
        {
            public const int Rays = 256;
            private const float Step = 0.5f;

            public readonly Vector3 Center;
            public readonly bool IsLake;
            private readonly float[] _shore;
            private readonly float _maxShore;

            public PondShape(IslandHeightField field, in IslandLandmark l)
            {
                Center = l.Position;
                IsLake = l.Radius >= IslandLandmarks.LakeRadius;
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
