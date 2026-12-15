using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ProjectCE.Features.WorldGen;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace ProjectCE.Editor.WorldGen
{
    /// <summary>
    /// 레벨 요청서 L01-01: 시드를 많이 만들어 보고 필수 구조물·크기 조건(IslandValidator)을 통과한 것만 목록으로 저장합니다.
    /// 생성 데이터만 만들고 Terrain·오브젝트는 만들지 않습니다(시드당 약 1초, CPU 코어 수만큼 동시에).
    /// 생성 규칙(GenVersion)이나 설정 값을 바꾸면 목록이 맞지 않게 되므로 다시 돌립니다.
    /// </summary>
    public static class IslandSeedValidation
    {
        public const string ListPath = "Assets/_Project/Data/WorldGen/IslandValidatedSeeds.json";
        private const int Target = 200;
        private const int MaxTries = 1000;

        [MenuItem("ProjectCE/WorldGen/연못 수심 및 바닥 검사")]
        public static void ValidatePonds()
        {
            var settings = AssetDatabase.LoadAssetAtPath<IslandSeedSettings>(PureNatureProfileBuilder.SettingsPath);
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(PureNatureProfileBuilder.ProfilePath);
            var rules = profile.CreateRules();
            var map = IslandMapGenerator.Generate(12345UL, settings.CreateParams(), rules);
            var ponds = map.Landmarks.Where(l => l.Kind == IslandLandmarkKind.Pond).ToArray();
            if (ponds.Length == 0 || ShaderUtil.ShaderHasError(profile.PondWaterMaterial.shader))
                throw new InvalidOperationException("연못 또는 수면 셰이더를 확인하세요.");
            var lake = ponds.Single(l => l.Radius >= IslandLandmarks.LakeRadius);
            float diameter = 0f;
            var shore = new float[128];
            for (int i = 0; i < 128; i++)
            {
                float angle = i * Mathf.PI / 64f;
                float dx = Mathf.Cos(angle), dz = Mathf.Sin(angle), r = .5f;
                while (r < 110f && map.Field.SampleHeight(lake.Position.x + dx * r, lake.Position.z + dz * r) < lake.Position.y)
                    r += .5f;
                if (r >= 110f) throw new InvalidOperationException("호수 물가가 닫혀 있지 않습니다.");
                diameter += r / 64f;
                shore[i] = r;
            }
            if (diameter < 135f || diameter > 165f)
                throw new InvalidOperationException($"호수 평균 지름 오류 {diameter:F1}m");

            int a = settings.AlphamapResolution, d = settings.DetailResolution;
            var alpha = IslandSurfacePainter.Paint(map, a);
            var buffer = new int[d, d];
            float minDepth = float.MaxValue;
            int Cell(float v, int size) => Mathf.FloorToInt((v - map.Field.Origin) * size / map.Field.Size);
            foreach (var pond in ponds)
            {
                Vector3 p = pond.Position;
                float depth = p.y - map.Field.SampleHeight(p.x, p.z);
                minDepth = Mathf.Min(minDepth, depth);
                int x = Cell(p.x, a), z = Cell(p.z, a);
                if (depth < 2.8f || alpha[z, x, rules.Surface.Grass] + alpha[z, x, rules.Surface.GrassAlt] > .001f)
                    throw new InvalidOperationException($"연못 중앙 수심 또는 바닥 오류 {p}, {depth}m");
            }
            for (int i = 0; i < rules.Details.Length; i++)
            {
                IslandDetailPainter.Fill(map, i, buffer);
                foreach (var pond in ponds)
                {
                    Vector3 p = pond.Position;
                    float cell = map.Field.Size / d;
                    float span = pond.Radius >= IslandLandmarks.LakeRadius ? 96f : 6f;
                    for (int z = Cell(p.z - span, d); z <= Cell(p.z + span, d); z++)
                    for (int x = Cell(p.x - span, d); x <= Cell(p.x + span, d); x++)
                    {
                        float wx = map.Field.Origin + (x + .5f) * cell;
                        float wz = map.Field.Origin + (z + .5f) * cell;
                        if (buffer[z, x] == 0 || map.Field.SampleHeight(wx, wz) >= p.y) continue;
                        var delta = new Vector2(wx - p.x, wz - p.z);
                        int ray = (Mathf.RoundToInt(Mathf.Atan2(delta.y, delta.x) * 64f / Mathf.PI) + 128) % 128;
                        if (delta.magnitude < (pond.Radius >= IslandLandmarks.LakeRadius ? shore[ray] - cell : 5f))
                            throw new InvalidOperationException($"연못 풀 분포 오류 {p}, {i}");
                    }
                }
            }
            Debug.Log($"[PondCheck] 호수 평균 지름 {diameter:F1}m, 수원 {ponds.Length}곳 통과, 최소 중앙 수심 {minDepth:F2}m, 풀 {rules.Details.Length}종");
        }

        [Serializable]
        private sealed class SeedList
        {
            public int genVersion;
            public string settings;
            public long[] seeds;
        }

        [MenuItem("ProjectCE/WorldGen/시드 검증 (검증된 시드 목록 만들기)")]
        public static void Run()
        {
            var settings = AssetDatabase.LoadAssetAtPath<IslandSeedSettings>(PureNatureProfileBuilder.SettingsPath);
            if (settings == null)
            {
                Debug.LogError("[IslandSeedValidation] 설정 에셋이 없습니다. ProjectCE > Test > Build WorldGen Test Scene을 먼저 실행하세요: " + PureNatureProfileBuilder.SettingsPath);
                return;
            }
            PureNatureProfileBuilder.ApplyMapSize(settings);
            AssetDatabase.SaveAssets();
            var p = settings.CreateParams();
            // 절벽 위 연료통은 돌산을, 단서·사다리 자리는 나무·바위가 차지한 자리를 보므로 게임과 같은 규칙으로 돌립니다.
            var profile = AssetDatabase.LoadAssetAtPath<IslandBiomeProfile>(PureNatureProfileBuilder.ProfilePath);
            if (profile == null)
            {
                Debug.LogError("[IslandSeedValidation] 바이옴 프로필이 없습니다. ProjectCE > Test > Build WorldGen Test Scene을 먼저 실행하세요: " + PureNatureProfileBuilder.ProfilePath);
                return;
            }
            var rules = profile.CreateRules();

            var passed = new List<long>();
            var reasons = new Dictionary<string, int>();
            var seen = new HashSet<ulong>();
            int tried = 0;
            int batch = Math.Max(1, Environment.ProcessorCount);
            var sw = Stopwatch.StartNew();
            try
            {
                while (passed.Count < Target && tried < MaxTries)
                {
                    if (EditorUtility.DisplayCancelableProgressBar("시드 검증", $"통과 {passed.Count}/{Target} · 시도 {tried}", (float)passed.Count / Target)) break;
                    var seeds = new ulong[batch];
                    for (int i = 0; i < batch; i++)
                    {
                        ulong s;
                        do s = IslandSeeds.NewRandom(); while (!seen.Add(s));
                        seeds[i] = s;
                    }
                    var results = new List<string>[batch];
                    Parallel.For(0, batch, i => results[i] = IslandValidator.Check(IslandMapGenerator.Generate(seeds[i], p, rules)));
                    for (int i = 0; i < batch; i++)
                    {
                        tried++;
                        if (results[i].Count == 0) passed.Add((long)seeds[i]);
                        foreach (var r in results[i])
                        {
                            // 숫자는 시드마다 달라 묶이지 않으므로 지웁니다.
                            string key = System.Text.RegularExpressions.Regex.Replace(r, @"[0-9]+m", "Nm");
                            reasons[key] = reasons.TryGetValue(key, out int c) ? c + 1 : 1;
                        }
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            var list = new SeedList { genVersion = IslandMapGenerator.GenVersion, settings = settings.Fingerprint(), seeds = passed.Take(Target).ToArray() };
            Directory.CreateDirectory(Path.GetDirectoryName(ListPath));
            File.WriteAllText(ListPath, JsonUtility.ToJson(list, true));
            AssetDatabase.ImportAsset(ListPath);

            // 열린 씬의 섬에도 바로 연결합니다.
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(ListPath);
            foreach (var world in UnityEngine.Object.FindObjectsByType<IslandWorld>(FindObjectsSortMode.None))
            {
                var so = new SerializedObject(world);
                so.FindProperty("_validatedSeeds").objectReferenceValue = asset;
                if (so.ApplyModifiedProperties()) EditorUtility.SetDirty(world);
            }

            string why = string.Join("\n", reasons.OrderByDescending(r => r.Value).Select(r => $"  {r.Value}회 {r.Key}"));
            Debug.Log($"[IslandSeedValidation] 통과 {list.seeds.Length}/{tried} ({sw.Elapsed.TotalSeconds:0}초, v{list.genVersion}) → {ListPath}\n떨어진 이유:\n{why}");
        }
    }
}
