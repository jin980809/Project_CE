using System;
using ProjectCE.Core;
using ProjectCE.Shared.Procedural;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01: 필수 구조물을 프랍으로 놓고, 검증된 시드 목록에서 시드를 고릅니다.
    /// 지형(고원·동굴 골·연못 바닥)은 생성 단계에서 이미 다듬어져 있으므로 여기서는 모델만 얹습니다.
    /// 인위적인 도형·벽은 쓰지 않습니다. 모델이 없는 사다리는 자리 데이터만 있고, 기장은 탈출 기능이 자리를 받아 세웁니다.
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
            // 돌산 꼭대기·나무 높이를 레이캐스트로 찾으므로 방금 만든 오브젝트의 충돌을 먼저 반영합니다.
            Physics.SyncTransforms();
            var root = new GameObject("Landmarks").transform;
            root.SetParent(_generated, false);
            // 연료통·기장 자리는 탈출 기능이 받아 쓴다(들기·급유·말풍선). 지난 섬의 자리를 먼저 지운다.
            EscapeSites.Begin(root);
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
                    {
                        // 동굴은 입구 모델만: 골 끝 비탈에 박아 넣고 골 쪽(바깥)을 보게 합니다.
                        var prefab = PickPrefab(_profile.CaveEntrancePrefabs, rng);
                        var forward = Quaternion.Euler(0f, l.Yaw, 0f) * Vector3.forward;
                        // 키운 모델의 뒤쪽 절반이 비탈에 묻히도록 골 끝보다 조금 앞에 놓습니다.
                        var p = l.Position + forward * (l.Radius - 1.5f);
                        p.y = Map.Field.SampleHeight(p.x, p.z);
                        var go = Place(prefab, root, p, Quaternion.Euler(0f, l.Yaw + 180f + _profile.CaveEntranceYawOffset, 0f), _profile.CaveEntranceScale);
                        if (go != null)
                        {
                            SetLayer(go.transform, WorldLayers.Obstacle);
                            BuildCaveDark(go.transform);
                        }
                        break;
                    }
                    case IslandLandmarkKind.BigTree:
                    {
                        var prefab = PickPrefab(_profile.BigTreePrefabs, rng);
                        var p = l.Position;
                        p.y = Map.Field.SampleHeight(p.x, p.z) - 0.3f;
                        var go = Place(prefab, root, p, Quaternion.Euler(0f, l.Yaw, 0f), _profile.BigTreeScale);
                        if (go != null)
                        {
                            go.name = "BigTree";
                            SetLayer(go.transform, WorldLayers.Obstacle);
                        }
                        break;
                    }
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
                    // 사다리는 모델이 없어 아직 그리지 않습니다(자리 데이터만 있음).
                    // 거점 터·고원·절벽 위는 지형·돌산 자체가 구조물입니다.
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
            if (l.Site == IslandLandmarkKind.CliffTop && TopOfRock(l.Position, 4f, out var top))
            {
                // 돌산 꼭대기 바위 표면 위.
                go = Place(prefab, root, top, Quaternion.Euler(0f, yaw, 0f), 1f);
            }
            else if (l.Site == IslandLandmarkKind.BigTree)
            {
                // 큰 나무 밑동 옆, 뿌리 사이에 끼어 있는 통.
                var p = l.Position + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (l.Radius * 0.6f + 0.6f);
                go = OnGround(prefab, root, p, yaw, 0f);
            }
            else
            {
                go = OnGround(prefab, root, l.Position, yaw, 0f);
            }
            if (go == null) return;
            go.name = "FuelCan_" + l.Site + (l.Small ? "_Small" : "");
            EscapeSites.AddFuelCan(go, l.Small);
        }

        /// <summary>돌산 중심 근처에서 가장 높은 바위 윗면을 찾습니다.</summary>
        private static bool TopOfRock(Vector3 center, float searchRadius, out Vector3 top)
        {
            top = center;
            bool found = false;
            for (int i = 0; i < 9; i++)
            {
                var offset = i == 0 ? Vector2.zero : new Vector2(Mathf.Cos(i * 45f * Mathf.Deg2Rad), Mathf.Sin(i * 45f * Mathf.Deg2Rad)) * searchRadius;
                var from = new Vector3(center.x + offset.x, 400f, center.z + offset.y);
                if (!Physics.Raycast(from, Vector3.down, out var hit, 500f, 1 << WorldLayers.Obstacle, QueryTriggerInteraction.Ignore)) continue;
                if (hit.normal.y < 0.6f) continue;
                if (!found || hit.point.y > top.y) top = hit.point;
                found = true;
            }
            return found;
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
            const int Rays = 48;
            const float Step = 0.5f, Overlap = 0.6f;
            float maxReach = l.Radius * 2f + 6f;
            var vertices = new Vector3[Rays + 1];
            var triangles = new int[Rays * 3];
            vertices[0] = Vector3.zero;
            for (int i = 0; i < Rays; i++)
            {
                float a = i * 2f * Mathf.PI / Rays;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float r = Step;
                while (r < maxReach && Map.Field.SampleHeight(l.Position.x + dir.x * r, l.Position.z + dir.z * r) < l.Position.y) r += Step;
                // 물가 아래로 조금 더 넣어 틈이 보이지 않게 합니다(넘친 부분은 지형에 가려짐).
                vertices[i + 1] = dir * (r + Overlap);
                triangles[i * 3] = 0;
                triangles[i * 3 + 1] = (i + 1) % Rays + 1;
                triangles[i * 3 + 2] = i + 1;
            }
            var mesh = new Mesh { name = "PondWater" };
            mesh.vertices = vertices;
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
                Spawn(_profile.PondShorePrefab, go.transform.position, go.transform.rotation, go.transform);
        }

        private Material _caveDarkMaterial;

        /// <summary>
        /// 동굴 입구 안쪽을 검게 막아 속이 보이지 않게 합니다. 나중에 장소 전환 트리거를 이 자리(CaveDark)에 붙입니다.
        /// 입구 모델 안에 자식으로 두어 모델 배율·방향을 그대로 따릅니다(모델 앞 = +Z, 막은 앞을 봄).
        /// </summary>
        private void BuildCaveDark(Transform entrance)
        {
            var dark = GameObject.CreatePrimitive(PrimitiveType.Quad);
            dark.name = "CaveDark";
            // 충돌 없음: 지금은 막기만 하고, 들어가는 기믹은 나중에 트리거로 만듭니다.
            Remove(dark.GetComponent<Collider>());
            var t = dark.transform;
            t.SetParent(entrance, false);
            var size = _profile.CaveDarkSize;
            // 아래 가장자리는 땅속으로 조금 넣어 바닥 틈이 보이지 않게 합니다.
            t.localPosition = new Vector3(0f, size.y * 0.5f - 0.3f, _profile.CaveDarkDepth);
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

        /// <summary>연못 수면 근처면 민물. IWaterMap.WaterNear가 바다보다 먼저 봅니다.</summary>
        private bool FreshWaterNear(Vector3 position, float reach)
        {
            foreach (var l in Map.Landmarks)
            {
                if (l.Kind != IslandLandmarkKind.Pond) continue;
                float dx = position.x - l.Position.x, dz = position.z - l.Position.z, r = l.Radius + reach;
                if (dx * dx + dz * dz <= r * r && position.y < l.Position.y + 2f) return true;
            }
            return false;
        }
    }
}
