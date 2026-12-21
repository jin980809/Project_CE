using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.LocalMulti
{
    /// <summary>
    /// 여럿이 접속했을 때의 성능 기록(12-21). 방장이 F9를 누르면 모든 PC가 함께 기록하고, 다시 누르면 결과를 방장에게 모아 파일 하나로 만든다.
    /// F7은 "방금 이상했다" 표시(누른 PC의 기록에만 남음).
    ///
    /// 에디터와 개발용 빌드(Development Build)에서만 켜진다. 일반 빌드는 실행할 때 -perf를 붙여야 켜진다.
    /// 씬에 두지 않고 스스로 생긴다. 로비에서 섬으로 넘어가는 동안에도 남아 있어야 섬 로딩 시간을 잴 수 있다.
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public sealed partial class PerfRecorder : MonoBehaviour
    {
        // 프레임 값을 메모리에 쌓으므로 끄는 것을 잊어도 끝없이 커지지 않게 한다.
        private const float MaxSeconds = 30 * 60;
        private const float ToastSeconds = 12f;
        private const int MaxScriptMarkers = 200;

        // 프로파일러가 주는 이름. 없는 이름은 표에서 빠진다.
        private static readonly string[] EngineMarkers =
        {
            "BehaviourUpdate", "LateBehaviourUpdate", "FixedBehaviourUpdate", "Physics.Simulate", "Physics.SyncTransforms", "Animators.Update",
            "ParticleSystem.Update", "GUI.Repaint", "GC.Collect", "GarbageCollector.CollectIncremental", "Inl_UniversalRenderTotal", "CullScriptable",
            "Terrain.Details.Render", "Gfx.WaitForPresentOnGfxThread", "GfxDeviceD3D12.WaitForLastPresentation",
        };

        public static PerfRecorder Instance { get; private set; }

        public bool Recording => _log != null;

        private PerfLog _log;
        // float 시각은 게임을 오래 켜 두면 0.5ms씩 뭉개져 프레임 시간을 잴 수 없다.
        private double _start, _lastFrame, _nextSecond;
        private int _collections;
        private bool _skipFrame, _wasFocused, _wasLoading;
        private int _wasPlayers;
        private double _buildStart = -1;
        private float _islandSeconds = -1f;
        private string _startedAt;

        private readonly FrameTiming[] _timing = new FrameTiming[1];
        private readonly List<(string name, ProfilerRecorder recorder)> _markers = new List<(string, ProfilerRecorder)>();
        private ProfilerRecorder _drawCalls, _triangles, _allocated, _memory, _graphics;
        private IslandField _field;
        private readonly List<WildlifeAnimal> _animals = new List<WildlifeAnimal>();

        private string _bar, _toast;
        private double _toastUntil;
        private GUIStyle _style;

        /// <summary>파일이 쌓이는 폴더. 에디터는 프로젝트의 Logs/(git 제외), 빌드는 실행 파일 옆 Logs/.</summary>
        public static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/MultiPerf"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            if (Instance != null) return;
            if (!Application.isEditor && !Debug.isDebugBuild && Array.IndexOf(Environment.GetCommandLineArgs(), "-perf") < 0) return;
            var owner = new GameObject("PerfRecorder");
            DontDestroyOnLoad(owner);
            Instance = owner.AddComponent<PerfRecorder>();
        }

        // 참가자는 방장이 켜고 끈다.
        private static bool Following => NetworkClient.active && !NetworkServer.active;

        /// <summary>F9와 같다(에디터 메뉴에서도 부름).</summary>
        public void Toggle()
        {
            if (Following)
            {
                Toast(Recording ? "성능 기록은 방장이 끝냅니다." : "성능 기록은 방장이 F9로 시작합니다.", 4f);
                return;
            }
            if (Recording) FinishAsHost();
            else StartAsHost();
        }

        private void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f9Key.wasPressedThisFrame) Toggle();
            WatchIslandBuild();
            SendReport();
            WaitReports();
            if (!Recording) return;

            if (keyboard != null && keyboard.f7Key.wasPressedThisFrame)
            {
                _log.Event(Elapsed, "★ 이상하다고 표시함 " + _log.Now.Place);
                Toast("표시했습니다.", 2f);
            }
            double now = Time.realtimeSinceStartupAsDouble;
            Sample(now);
            if (now >= _nextSecond) CloseSecond(now);
            if (Recording) WatchSession();
        }

        private float Elapsed => Recording ? _log.Offset + (float)(Time.realtimeSinceStartupAsDouble - _start) : 0f;

        private void WatchIslandBuild()
        {
            if (IslandLoadProgress.Building && _buildStart < 0) _buildStart = Time.realtimeSinceStartupAsDouble;
            else if (!IslandLoadProgress.Building && _buildStart >= 0)
            {
                _islandSeconds = (float)(Time.realtimeSinceStartupAsDouble - _buildStart);
                _buildStart = -1;
            }
        }

        // ---- 기록 ----

        private void Begin(float offset)
        {
            if (Recording) Release();
            OpenRecorders();
            NetworkDiagnostics.OutMessageEvent += OnMessageOut;
            NetworkDiagnostics.InMessageEvent += OnMessageIn;
            ListenTransport(true);

            _start = Time.realtimeSinceStartupAsDouble;
            _nextSecond = _start + 1;
            _startedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            _log = new PerfLog { Offset = offset };
            _log.NextSecond(offset);
            _collections = GC.CollectionCount(0);
            _wasLoading = IslandLoadProgress.Building;
            _wasFocused = Application.isFocused;
            _wasPlayers = Players;
            _log.Now.Players = _wasPlayers;
            _log.Now.Loading = _wasLoading;
            _log.Now.Focused = _wasFocused;
            _log.Event(offset, $"기록 시작, {_wasPlayers}명");
            // 측정 준비에 걸린 시간이 첫 프레임에 들어가지 않게 한 번 건너뛴다.
            _skipFrame = true;
            Bar();
        }

        private static int Players => Mathf.Max(1, NetworkSurvivor.All.Count);

        private void Sample(double now)
        {
            float ms = (float)((now - _lastFrame) * 1000.0);
            _lastFrame = now;
            int collections = GC.CollectionCount(0);
            bool collected = collections != _collections;
            _log.Now.Collections += collections - _collections;
            _collections = collections;
            // 이 함수는 기록을 시작한 프레임에도 불린다. 그때와 그 다음 프레임은 준비 시간이라 버린다.
            if (_skipFrame)
            {
                if (now - _start > .0005) _skipFrame = false;
                return;
            }
            _log.Frame(ms, collected);

            // GPU 값은 몇 프레임 늦게 오지만 1초 평균에는 영향이 없다.
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0)
                _log.Timing((float)_timing[0].cpuMainThreadFrameTime, (float)_timing[0].cpuMainThreadPresentWaitTime, (float)_timing[0].cpuRenderThreadFrameTime, (float)_timing[0].gpuFrameTime);

            _log.Now.AllocatedKb += Read(_allocated) / 1024f;
            foreach (var (name, recorder) in _markers)
                if (recorder.Valid) _log.Mark(name, recorder.LastValue * 1e-6f);
        }

        private void CloseSecond(double now)
        {
            ReadState();
            _log.NextSecond(Elapsed);
            _nextSecond = now + 1;
            Bar();
            if (now - _start < MaxSeconds || Following) return;
            Debug.Log("[MultiPerf] 30분이 지나 성능 기록을 끝냅니다.");
            FinishAsHost();
        }

        private void ReadState()
        {
            var s = _log.Now;
            s.Loading = IslandLoadProgress.Building;
            s.Focused = Application.isFocused;
            s.Players = Players;
            s.NetObjects = NetworkServer.active ? NetworkServer.spawned.Count : NetworkClient.spawned.Count;
            s.MemoryMb = Read(_memory) / 1048576f;
            s.GraphicsMb = Read(_graphics) / 1048576f;
            s.DrawCalls = Read(_drawCalls);
            s.Triangles = Read(_triangles);
            var camera = Camera.main;
            if (camera != null) s.Place = camera.transform.position.ToString("F0", CultureInfo.InvariantCulture);

            if (_field == null && !s.Loading) _field = FindFirstObjectByType<IslandField>();
            if (_field != null)
            {
                _field.CollectAnimals(_animals);
                foreach (var animal in _animals)
                    if (!animal.Dead) s.Animals++;
            }

            if (NetworkServer.active)
            {
                s.NetworkMs = (float)((NetworkServer.earlyUpdateDuration.average + NetworkServer.lateUpdateDuration.average) * 1000.0);
                foreach (var conn in NetworkServer.connections.Values)
                {
                    if (conn is LocalConnectionToClient || conn.rtt <= 0) continue;
                    float ms = (float)(conn.rtt * 1000.0);
                    _log.Rtt(NameOf(conn), ms);
                    s.RttMs = Mathf.Max(s.RttMs, ms);
                }
            }
            else if (NetworkClient.isConnected && NetworkTime.rtt > 0)
            {
                s.RttMs = (float)(NetworkTime.rtt * 1000.0);
                _log.Rtt("방장까지", s.RttMs);
            }

            if (s.Players != _wasPlayers) _log.Event(Elapsed, $"인원 {_wasPlayers}명 → {s.Players}명");
            if (s.Loading != _wasLoading) _log.Event(Elapsed, s.Loading ? "섬 만들기 시작" : "섬 만들기 끝");
            if (s.Focused != _wasFocused) _log.Event(Elapsed, s.Focused ? "창이 앞으로 옴" : "창이 뒤로 감");
            _wasPlayers = s.Players;
            _wasLoading = s.Loading;
            _wasFocused = s.Focused;
        }

        // 기록을 멈추고 이 PC의 결과를 글로 만든다.
        private string End()
        {
            var log = _log;
            log.Event(Elapsed, "기록 끝");
            // 덜 찬 마지막 1초는 메모리·동물 수를 아직 읽지 않아 표에 넣지 않는다.
            Release();
            log.IsHost = _hosted;
            log.Who = _hosted ? "방장" : _slot > 0 ? "참가자 " + _slot : "혼자";
            log.Gpu = SystemInfo.graphicsDeviceName;
            log.IslandSeconds = _islandSeconds;
            Describe(log.Facts);
            return log.Build();
        }

        private void Release()
        {
            NetworkDiagnostics.OutMessageEvent -= OnMessageOut;
            NetworkDiagnostics.InMessageEvent -= OnMessageIn;
            ListenTransport(false);
            CloseRecorders();
            _log = null;
        }

        private void Describe(List<string> facts)
        {
            // 컴퓨터 이름이나 계정 이름은 넣지 않는다. 결과를 다른 사람에게 보내기 때문이다.
            string build = Application.isEditor ? "Unity 에디터(빌드보다 느리게 나옴)" : Debug.isDebugBuild ? "개발용 빌드" : "일반 빌드(함수별 시간·GPU 값이 비어 있을 수 있음)";
            facts.Add($"{build}, 버전 {Application.version}, 시작 {_startedAt}");
            facts.Add($"CPU {SystemInfo.processorType} ({SystemInfo.processorCount}스레드), 메모리 {SystemInfo.systemMemorySize}MB");
            facts.Add($"그래픽 {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsMemorySize}MB, {SystemInfo.graphicsDeviceType}), {SystemInfo.operatingSystem}");
            string[] names = QualitySettings.names;
            int level = QualitySettings.GetQualityLevel();
            facts.Add($"화면 {Screen.width}x{Screen.height}, 품질 {(level < names.Length ? names[level] : level.ToString())}, 수직동기 {(QualitySettings.vSyncCount > 0 ? "켜짐" : "꺼짐")}, 프레임 제한 {(Application.targetFrameRate > 0 ? Application.targetFrameRate.ToString() : "없음")}");
            facts.Add("전원 " + (SystemInfo.batteryStatus == BatteryStatus.Discharging ? "배터리(노트북은 느려질 수 있음)" : "연결됨 또는 데스크톱"));
        }

        // ---- 프로파일러 값 ----

        private static float Read(ProfilerRecorder recorder) => recorder.Valid ? recorder.LastValue : 0f;

        private void OpenRecorders()
        {
            CloseRecorders();
            _drawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            _triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            _allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            _memory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            _graphics = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory");

            const ProfilerRecorderOptions options = ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately;
            var wanted = new HashSet<string>(EngineMarkers);
            var found = new HashSet<string>();
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            int scripts = 0;
            foreach (var handle in handles)
            {
                var about = ProfilerRecorderHandle.GetDescription(handle);
                if (about.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                string name = about.Name;
                bool script = scripts < MaxScriptMarkers && name.Contains("ProjectCE") && name.Contains("()");
                if (!script && !wanted.Contains(name)) continue;
                string label = script ? Short(name) : name;
                if (!found.Add(label)) continue;
                if (script) scripts++;
                _markers.Add((label, new ProfilerRecorder(handle, 1, options)));
            }
        }

        // 우리 스크립트 이름에는 어셈블리·네임스페이스가 다 들어 있어 "클래스.함수()"만 남긴다.
        private static string Short(string name)
        {
            int from = name.LastIndexOf("::", StringComparison.Ordinal);
            return (from >= 0 ? name.Substring(from + 2) : name).Replace(" [Invoke]", "");
        }

        private void CloseRecorders()
        {
            foreach (var (_, recorder) in _markers) recorder.Dispose();
            _markers.Clear();
            _drawCalls.Dispose();
            _triangles.Dispose();
            _allocated.Dispose();
            _memory.Dispose();
            _graphics.Dispose();
        }

        // ---- 화면 ----

        private void Bar() => _bar = "● 성능 기록 " + PerfLog.Clock(Elapsed) + (Following ? "   F7: 방금 이상함" : "   F9: 끝내기   F7: 방금 이상함");

        private void Toast(string text, float seconds = ToastSeconds)
        {
            _toast = text;
            _toastUntil = Time.realtimeSinceStartupAsDouble + seconds;
            Debug.Log("[MultiPerf] " + text);
        }

        private void OnGUI()
        {
            bool toast = _toast != null && Time.realtimeSinceStartupAsDouble < _toastUntil;
            if (Event.current.type != EventType.Repaint || !Recording && !toast) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, wordWrap = true };
                _style.normal.textColor = Color.white;
            }
            _style.fontSize = Mathf.RoundToInt(13 * s);
            if (Recording) Box(_bar, 340 * s, 8 * s, 24 * s);
            if (toast) Box(_toast, 560 * s, 38 * s, 56 * s);
        }

        private void Box(string text, float width, float top, float height)
        {
            var box = new Rect((Screen.width - width) * .5f, top, width, height);
            GUI.color = new Color(0f, 0f, 0f, .6f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(box, text, _style);
        }

        // ---- 파일 ----

        private static string Save(string fileName, string text)
        {
            try
            {
                return SaveIn(Folder, fileName, text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // 빌드를 쓰기 금지 폴더(Program Files 등)에 두었을 때.
                return SaveIn(Path.Combine(Application.persistentDataPath, "MultiPerf"), fileName, text);
            }
        }

        private static string SaveIn(string folder, string fileName, string text)
        {
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, fileName);
            File.WriteAllText(path, text, new UTF8Encoding(false));
            return path;
        }

        // 게임을 끄면 그때까지의 기록이라도 남긴다.
        private void OnApplicationQuit()
        {
            if (Recording) FinishAlone("게임을 꺼서 여기까지만 기록했다.");
        }

        private void OnDestroy()
        {
            if (Recording) Release();
            if (Instance == this) Instance = null;
        }
    }
}
