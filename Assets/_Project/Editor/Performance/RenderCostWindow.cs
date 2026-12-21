using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using ProjectCE.Core;
using ProjectCE.Features.WorldGen;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectCE.Editor.Performance
{
    /// <summary>
    /// Play 중에 렌더링 설정을 하나씩 바꿔 가며 프레임 시간을 재는 창.
    /// 시간·동물 때문에 값이 조금씩 흐르므로, 항목마다 앞뒤로 원래 설정을 다시 재어 그 평균과 비교한다.
    /// 바꾼 값은 메모리에만 두고(에셋을 더럽히지 않음) 항목이 끝날 때, 중단할 때, Play를 끝낼 때 되돌린다.
    /// </summary>
    public sealed class RenderCostWindow : EditorWindow
    {
        // 설정을 바꾼 직후의 흔들림(셰이더 컴파일, 버퍼 재할당)을 버리는 시간과 재는 시간(초).
        private const double SettleSeconds = 1.5, SampleSeconds = 2.5;
        // 앞뒤 기준값의 차이가 작아도 이보다 작은 변화는 믿지 않는다(ms).
        private const float MinNoise = .2f;
        private const float MovedMeters = .5f, MovedDegrees = 2f;

        private enum Metric { PlayerLoop, RenderThread, Gpu, Frame }
        private const int MetricCount = 4;
        private static readonly string[] MetricNames = { "게임 CPU", "렌더 스레드", "GPU", "전체 프레임" };

        private sealed class Case
        {
            public string Name;
            /// <summary>설정을 바꾸고, 바꿀 대상이 있었는지 돌려준다.</summary>
            public Func<bool> Apply;
        }

        private sealed class Result
        {
            public string Name;
            public bool Skipped;
            // 잴 수 없던 값은 NaN.
            public float[] Before, During, After;
            // 뒤 기준값을 재기 전(측정 중, 중단)에는 NaN이라 표에 -로 나온다.
            public float Base(int m) => During == null || After == null ? float.NaN : (Before[m] + After[m]) * .5f;
            public float Saved(int m) => During == null ? float.NaN : Base(m) - During[m];
            public bool Noisy(int m) => Mathf.Abs(Saved(m)) <= Mathf.Max(MinNoise, Mathf.Abs(Before[m] - After[m]));
        }

        private readonly List<Action> _restore = new List<Action>();
        private readonly List<Result> _results = new List<Result>();
        private readonly List<float>[] _samples = new List<float>[MetricCount];
        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private List<Case> _cases;
        private ProfilerRecorder _playerLoop;
        private int _case, _lastFrame;
        private bool _running, _measuringCase, _moved;
        private double _phaseStart;
        private float[] _baseline;
        private Vector3 _cameraPosition;
        private Quaternion _cameraRotation;
        private string _message, _savedPath;
        private Vector2 _scroll;

        [MenuItem("ProjectCE/Test/렌더링 비용 측정")]
        private static void Open() => GetWindow<RenderCostWindow>("렌더링 비용 측정");

        private void OnEnable()
        {
            for (int i = 0; i < MetricCount; i++) _samples[i] = new List<float>(1024);
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload += StopSilently;
        }

        private void OnDisable()
        {
            StopSilently();
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            AssemblyReloadEvents.beforeAssemblyReload -= StopSilently;
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingPlayMode && _running) Stop("Play가 끝나 측정을 중단했습니다.");
            Repaint();
        }

        private void StopSilently()
        {
            if (_running) Stop("측정을 중단했습니다.");
        }

        // ---------------- 화면 ----------------

        private void OnGUI()
        {
            if (!Application.isPlaying && !_running)
                EditorGUILayout.HelpBox("Play를 눌러 섬에 들어간 뒤, 무거운 곳을 바라보고 시작하세요.", MessageType.Info);
            else if (!_running)
                EditorGUILayout.HelpBox("측정하는 약 1분 동안 움직이거나 시점을 돌리지 말고, 창도 바꾸지 마세요. 화면이 바뀌는 것은 정상입니다.", MessageType.Info);
            if (UnityEngine.Profiling.Profiler.enabled)
                EditorGUILayout.HelpBox("프로파일러가 기록 중이면 그 비용이 섞입니다. 기록을 끄고 재는 것이 정확합니다.", MessageType.Warning);

            if (_running)
            {
                var name = _measuringCase ? _cases[_case].Name : "원래 설정";
                var bar = EditorGUILayout.GetControlRect(false, 20);
                EditorGUI.ProgressBar(bar, (_case * 2 + (_measuringCase ? 1 : 0)) / (float)(_cases.Count * 2 + 1), name);
                if (GUILayout.Button("중단하고 되돌리기")) Stop("측정을 중단했습니다.");
            }
            else
            {
                using (new EditorGUI.DisabledScope(!Application.isPlaying || EditorApplication.isPaused))
                    if (GUILayout.Button("측정 시작", GUILayout.Height(28))) Begin();
            }
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _moved ? MessageType.Warning : MessageType.None);
            if (_results.Count == 0) return;

            EditorGUILayout.LabelField("줄어든 시간(ms). 클수록 효과가 큽니다. ~ 표시는 오차 범위입니다.", EditorStyles.wordWrappedMiniLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            Row("항목", m => MetricNames[m], EditorStyles.boldLabel);
            foreach (var r in _results) Row(r.Name, m => Cell(r, m), EditorStyles.label);
            EditorGUILayout.EndScrollView();
            if (_running) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("결과 복사")) EditorGUIUtility.systemCopyBuffer = Report();
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(_savedPath)))
                    if (GUILayout.Button("저장된 파일 보기")) EditorUtility.RevealInFinder(_savedPath);
            }
        }

        private static void Row(string name, Func<int, string> cell, GUIStyle style)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(name, style, GUILayout.MinWidth(220));
                for (int m = 0; m < MetricCount; m++) EditorGUILayout.LabelField(cell(m), style, GUILayout.Width(80));
            }
        }

        private static string Cell(Result r, int m)
        {
            if (r.Skipped) return "대상 없음";
            float saved = r.Saved(m);
            if (float.IsNaN(saved)) return "-";
            return (r.Noisy(m) ? "~" : "") + saved.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
        }

        // ---------------- 측정 ----------------

        private void Begin()
        {
            var camera = Camera.main;
            if (camera == null || Terrain.activeTerrain == null)
            {
                _message = "카메라나 섬 지형이 없습니다. 섬에 들어간 뒤 시작하세요.";
                return;
            }
            _cases = BuildCases();
            _results.Clear();
            _savedPath = null;
            _message = null;
            _moved = false;
            _case = 0;
            _baseline = null;
            _measuringCase = false;
            _cameraPosition = camera.transform.position;
            _cameraRotation = camera.transform.rotation;
            StartPlayerLoopRecorder();
            _running = true;
            StartPhase();
            EditorApplication.update += Tick;
        }

        private void Stop(string message)
        {
            EditorApplication.update -= Tick;
            _running = false;
            Restore();
            if (_playerLoop.Valid) _playerLoop.Dispose();
            _playerLoop = default;
            _message = message;
            Repaint();
        }

        private void StartPhase()
        {
            foreach (var list in _samples) list.Clear();
            _phaseStart = EditorApplication.timeSinceStartup;
            _lastFrame = Time.frameCount;
            Repaint();
        }

        private void Tick()
        {
            try
            {
                Step();
            }
            catch (Exception e)
            {
                // 도중에 실패해도 바꾼 설정이 남지 않게 먼저 되돌린다.
                Stop("측정 중 오류가 나서 중단했습니다. Console을 확인하세요.");
                Debug.LogException(e);
            }
        }

        private void Step()
        {
            double now = EditorApplication.timeSinceStartup;
            // 일시정지나 셰이더 컴파일 중에는 재지 않고 처음부터 다시 기다린다.
            if (EditorApplication.isPaused || ShaderUtil.anythingCompiling)
            {
                StartPhaseClock(now);
                return;
            }
            if (Time.frameCount == _lastFrame) return;
            _lastFrame = Time.frameCount;
            FrameTimingManager.CaptureFrameTimings();
            if (now - _phaseStart < SettleSeconds) return;
            CheckCamera();
            Sample();
            if (now - _phaseStart < SettleSeconds + SampleSeconds) return;
            Advance(Medians());
        }

        private void StartPhaseClock(double now)
        {
            _phaseStart = now;
            foreach (var list in _samples) list.Clear();
        }

        private void Advance(float[] values)
        {
            if (_measuringCase)
            {
                _results[_results.Count - 1].During = values;
                Restore();
                _measuringCase = false;
                _case++;
                StartPhase();
                return;
            }
            // 방금 잰 기준값은 앞 항목의 '뒤'이자 다음 항목의 '앞'이다.
            for (int i = _results.Count - 1; i >= 0; i--)
                if (!_results[i].Skipped)
                {
                    _results[i].After ??= values;
                    break;
                }
            _baseline = values;
            while (_case < _cases.Count)
            {
                var result = new Result { Name = _cases[_case].Name, Before = values };
                _results.Add(result);
                if (_cases[_case].Apply())
                {
                    // 재는 동안 표에는 '-'로 보이게 둔다.
                    result.During = Unknown();
                    _measuringCase = true;
                    StartPhase();
                    return;
                }
                result.Skipped = true;
                Restore();
                _case++;
            }
            Finish();
        }

        private void Finish()
        {
            string note = _moved ? "측정 중 시점이 움직여 결과가 부정확할 수 있습니다. 다시 재는 것을 권합니다." : "측정이 끝났고 설정을 모두 되돌렸습니다.";
            Stop(note);
            // Logs/는 git에서 제외된 폴더라 측정 기록이 커밋에 섞이지 않는다.
            string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/RenderCost"));
            Directory.CreateDirectory(folder);
            _savedPath = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".md");
            string report = Report();
            File.WriteAllText(_savedPath, report, new UTF8Encoding(false));
            Debug.Log("[RenderCost] " + _savedPath + "\n" + report);
        }

        private void CheckCamera()
        {
            var camera = Camera.main;
            if (camera == null) return;
            var t = camera.transform;
            if (Vector3.Distance(t.position, _cameraPosition) > MovedMeters || Quaternion.Angle(t.rotation, _cameraRotation) > MovedDegrees) _moved = true;
        }

        private void Sample()
        {
            if (_playerLoop.Valid && _playerLoop.LastValue > 0) Add(Metric.PlayerLoop, _playerLoop.LastValue * 1e-6);
            Add(Metric.Frame, Time.unscaledDeltaTime * 1000.0);
            if (FrameTimingManager.GetLatestTimings(1, _timing) == 0) return;
            Add(Metric.RenderThread, _timing[0].cpuRenderThreadFrameTime);
            Add(Metric.Gpu, _timing[0].gpuFrameTime);
        }

        private void Add(Metric metric, double ms)
        {
            // 0은 이 PC나 그래픽 API에서 값을 주지 않았다는 뜻이다.
            if (ms > 0) _samples[(int)metric].Add((float)ms);
        }

        // 평균은 한두 번 튄 프레임에 끌려가므로 가운데 값을 쓴다.
        private float[] Medians()
        {
            var values = Unknown();
            for (int m = 0; m < MetricCount; m++)
            {
                var list = _samples[m];
                if (list.Count == 0) continue;
                list.Sort();
                values[m] = list[list.Count / 2];
            }
            return values;
        }

        private static float[] Unknown()
        {
            var values = new float[MetricCount];
            for (int m = 0; m < MetricCount; m++) values[m] = float.NaN;
            return values;
        }

        // PlayerLoop는 에디터 창을 그리는 비용(EditorLoop)이 빠진 게임 쪽 CPU 시간이다.
        private void StartPlayerLoopRecorder()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var handle in handles)
            {
                if (ProfilerRecorderHandle.GetDescription(handle).Name != "PlayerLoop") continue;
                _playerLoop = new ProfilerRecorder(handle, 1, ProfilerRecorderOptions.Default);
                _playerLoop.Start();
                return;
            }
        }

        // ---------------- 바꿔 볼 설정 ----------------

        private List<Case> BuildCases() => new List<Case>
        {
            new Case { Name = "SSAO 끄기", Apply = DisableSsao },
            new Case { Name = "SSAO 가볍게 (Depth·After Opaque·고정 노이즈)", Apply = LightSsao },
            new Case { Name = "지형 정밀도 1 → 5", Apply = () => CoarseTerrain(5f) },
            new Case { Name = "풀 거리 50m·밀도 0.6", Apply = () => Grass(50f, .6f) },
            new Case { Name = "풀 끄기", Apply = () => Grass(0f, 0f) },
            new Case { Name = "해·달 그림자 끄기", Apply = DisableSunShadows },
            new Case { Name = "그림자 부드러움 중간", Apply = MediumSoftShadows },
            new Case { Name = "그림자 거리 25m", Apply = () => ShadowDistance(25f) },
            new Case { Name = "지형 그림자 끄기", Apply = DisableTerrainShadows },
            new Case { Name = "나무 그림자 끄기", Apply = () => DisablePlacedShadows(true) },
            new Case { Name = "바위·소품 그림자 끄기", Apply = () => DisablePlacedShadows(false) },
            new Case { Name = "캐릭터·동물 그림자 끄기", Apply = DisableCharacterShadows },
            new Case { Name = "나무·바위 거리 140m", Apply = () => CullObjects(140f) },
            new Case
            {
                Name = "추천 조합 (SSAO 가볍게+지형 5+풀 줄이기+140m)",
                Apply = () => LightSsao() | CoarseTerrain(5f) | Grass(50f, .6f) | CullObjects(140f),
            },
        };

        private void Restore()
        {
            for (int i = _restore.Count - 1; i >= 0; i--)
            {
                // 하나가 실패해도 나머지는 되돌린다.
                try { _restore[i](); }
                catch (Exception e) { Debug.LogException(e); }
            }
            _restore.Clear();
        }

        private static List<ScreenSpaceAmbientOcclusion> ActiveSsao()
        {
            var found = new List<ScreenSpaceAmbientOcclusion>();
            if (!(GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)) return found;
            foreach (var data in urp.rendererDataList)
            {
                if (data == null) continue;
                foreach (var feature in data.rendererFeatures)
                    if (feature is ScreenSpaceAmbientOcclusion ssao && ssao.isActive) found.Add(ssao);
            }
            return found;
        }

        private bool DisableSsao()
        {
            var features = ActiveSsao();
            foreach (var feature in features)
            {
                _restore.Add(() => feature.SetActive(true));
                feature.SetActive(false);
            }
            return features.Count > 0;
        }

        // SSAO 설정은 URP 안에서만 열려 있어 리플렉션으로 바꾼다. SerializedObject를 쓰면 에셋이 저장 대상이 된다.
        private bool LightSsao()
        {
            const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            bool any = false;
            foreach (var feature in ActiveSsao())
            {
                var settings = typeof(ScreenSpaceAmbientOcclusion).GetField("m_Settings", Flags)?.GetValue(feature);
                var source = settings?.GetType().GetField("Source", Flags);
                var afterOpaque = settings?.GetType().GetField("AfterOpaque", Flags);
                var downsample = settings?.GetType().GetField("Downsample", Flags);
                var method = settings?.GetType().GetField("AOMethod", Flags);
                if (source == null || afterOpaque == null || downsample == null || method == null)
                {
                    Debug.LogWarning("[RenderCost] URP 버전이 달라 SSAO 세부 설정을 바꿀 수 없습니다.");
                    continue;
                }
                object oldSource = source.GetValue(settings), oldAfter = afterOpaque.GetValue(settings), oldDown = downsample.GetValue(settings), oldMethod = method.GetValue(settings);
                _restore.Add(() =>
                {
                    source.SetValue(settings, oldSource);
                    afterOpaque.SetValue(settings, oldAfter);
                    downsample.SetValue(settings, oldDown);
                    method.SetValue(settings, oldMethod);
                });
                source.SetValue(settings, Enum.Parse(source.FieldType, "Depth"));
                afterOpaque.SetValue(settings, true);
                downsample.SetValue(settings, false);
                method.SetValue(settings, Enum.Parse(method.FieldType, "InterleavedGradient"));
                any = true;
            }
            return any;
        }

        private bool CoarseTerrain(float pixelError)
        {
            bool any = false;
            foreach (var terrain in Terrain.activeTerrains)
            {
                float old = terrain.heightmapPixelError;
                if (old >= pixelError) continue;
                _restore.Add(() => { if (terrain != null) terrain.heightmapPixelError = old; });
                terrain.heightmapPixelError = pixelError;
                any = true;
            }
            return any;
        }

        private bool Grass(float distance, float density)
        {
            bool any = false;
            foreach (var terrain in Terrain.activeTerrains)
            {
                float oldDistance = terrain.detailObjectDistance, oldDensity = terrain.detailObjectDensity;
                if (oldDistance <= distance && oldDensity <= density) continue;
                _restore.Add(() =>
                {
                    if (terrain == null) return;
                    terrain.detailObjectDistance = oldDistance;
                    terrain.detailObjectDensity = oldDensity;
                });
                terrain.detailObjectDistance = Mathf.Min(oldDistance, distance);
                terrain.detailObjectDensity = Mathf.Min(oldDensity, density);
                any = true;
            }
            return any;
        }

        private bool DisableSunShadows()
        {
            bool any = false;
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (light.type != LightType.Directional || light.shadows == LightShadows.None) continue;
                var old = light.shadows;
                _restore.Add(() => { if (light != null) light.shadows = old; });
                light.shadows = LightShadows.None;
                any = true;
            }
            return any;
        }

        // 부드러움 설정은 URP 안에서만 열려 있어 리플렉션으로 바꾼다. SerializedObject를 쓰면 에셋이 저장 대상이 된다.
        private bool MediumSoftShadows()
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            var field = typeof(UniversalRenderPipelineAsset).GetField("m_SoftShadowQuality", BindingFlags.Instance | BindingFlags.NonPublic);
            if (urp == null || field == null || !Equals(field.GetValue(urp), SoftShadowQuality.High)) return false;
            _restore.Add(() => field.SetValue(urp, SoftShadowQuality.High));
            field.SetValue(urp, SoftShadowQuality.Medium);
            return true;
        }

        private bool ShadowDistance(float distance)
        {
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp == null || urp.shadowDistance <= distance) return false;
            float old = urp.shadowDistance;
            _restore.Add(() => urp.shadowDistance = old);
            urp.shadowDistance = distance;
            return true;
        }

        private bool DisableTerrainShadows()
        {
            bool any = false;
            foreach (var terrain in Terrain.activeTerrains)
            {
                var old = terrain.shadowCastingMode;
                if (old == ShadowCastingMode.Off) continue;
                _restore.Add(() => { if (terrain != null) terrain.shadowCastingMode = old; });
                terrain.shadowCastingMode = ShadowCastingMode.Off;
                any = true;
            }
            return any;
        }

        // 섬에 배치한 나무(trees) 또는 나무가 아닌 것(바위·소품)만. 덤불은 Terrain이 그려서 여기 들어가지 않는다.
        private bool DisablePlacedShadows(bool trees)
        {
            bool any = false;
            foreach (var world in FindObjectsByType<IslandWorld>(FindObjectsSortMode.None))
                foreach (var root in world.GetComponentsInChildren<Transform>())
                {
                    if (root.name != "Objects" && root.name != "FormationPlants") continue;
                    foreach (Transform placed in root)
                    {
                        if (ColliderFit.LooksLikeTree(placed.name) != trees) continue;
                        foreach (var r in placed.GetComponentsInChildren<MeshRenderer>()) any |= DisableShadow(r);
                    }
                }
            return any;
        }

        private bool DisableCharacterShadows()
        {
            bool any = false;
            foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None)) any |= DisableShadow(r);
            return any;
        }

        // 그림자만 그리는 것(가려진 물체)은 끄면 다시 보이게 되므로 건너뛴다.
        private bool DisableShadow(Renderer r)
        {
            var old = r.shadowCastingMode;
            if (old == ShadowCastingMode.Off || old == ShadowCastingMode.ShadowsOnly) return false;
            _restore.Add(() => { if (r != null) r.shadowCastingMode = old; });
            r.shadowCastingMode = ShadowCastingMode.Off;
            return true;
        }

        private bool CullObjects(float distance)
        {
            var camera = Camera.main;
            if (camera == null) return false;
            var old = camera.layerCullDistances;
            // 0은 '카메라 끝까지'라는 뜻이라 줄일 대상이다.
            if (old[WorldLayers.Obstacle] > 0f && old[WorldLayers.Obstacle] <= distance) return false;
            var changed = (float[])old.Clone();
            changed[WorldLayers.Obstacle] = distance;
            _restore.Add(() => { if (camera != null) camera.layerCullDistances = old; });
            camera.layerCullDistances = changed;
            return true;
        }

        // ---------------- 결과 ----------------

        private string Report()
        {
            var text = new StringBuilder();
            text.AppendLine("# 렌더링 비용 측정").AppendLine();
            text.AppendLine("- 그래픽: " + SystemInfo.graphicsDeviceName + ", " + SystemInfo.graphicsDeviceType);
            text.AppendLine("- 카메라 위치: " + _cameraPosition.ToString("F0", CultureInfo.InvariantCulture) + ", 방향: " + _cameraRotation.eulerAngles.ToString("F0", CultureInfo.InvariantCulture));
            if (_moved) text.AppendLine("- 주의: 측정 중 시점이 움직였음");
            if (_baseline != null)
            {
                text.Append("- 원래 설정(마지막 측정):");
                for (int m = 0; m < MetricCount; m++)
                    text.Append(" ").Append(MetricNames[m]).Append(" ").Append(float.IsNaN(_baseline[m]) ? "-" : _baseline[m].ToString("0.00", CultureInfo.InvariantCulture) + "ms");
                text.AppendLine();
            }
            text.AppendLine().AppendLine("줄어든 시간(ms). ~는 오차 범위.").AppendLine();
            text.AppendLine("| 항목 | " + string.Join(" | ", MetricNames) + " |");
            text.AppendLine("| --- | --- | --- | --- | --- |");
            foreach (var r in _results)
            {
                text.Append("| ").Append(r.Name);
                for (int m = 0; m < MetricCount; m++) text.Append(" | ").Append(Cell(r, m));
                text.AppendLine(" |");
            }
            return text.ToString();
        }
    }
}
