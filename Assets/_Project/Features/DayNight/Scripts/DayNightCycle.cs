using System;
using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 섬의 낮밤. 시간은 Core의 WorldClock이 기준입니다(기획서: 낮 10분 + 밤 7분 = 17분, 날짜는 끝없이 이어짐).
    /// 생존 수치(체온·수분)는 WorldClock을 읽고, 여기서는 그 시간을 하루 비율로 바꿔 해와 달을 돌립니다.
    /// 하늘·안개·해 색은 Pure Nature의 BK_EnvironmentManager가 해 각도를 읽어 바꾸므로 여기서는 각도와 밝기만 다룹니다.
    /// 하루 비율: 0 = 자정, 0.25 = 해 뜸, 0.5 = 정오, 0.75 = 해 짐. 낮 10분이 0.25~0.75, 밤 7분이 0.75~1.25에 대응합니다.
    /// 아침·밤이 시작될 때 다른 기능에 알리는 일은 WorldClock.MorningStarted·NightStarted가 합니다(기능끼리 직접 참조하지 않게 Core에 둠).
    /// - 테스트용: 에디터에서 F10을 누르고 있는 동안 시간이 빨리 갑니다(시간 기준인 호스트·싱글에서만).
    /// 씬에 없으면, 생존자(IEater)가 있는 씬에 자동으로 하나 만들어집니다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class DayNightCycle : MonoBehaviour
    {
        [SerializeField] private Light _sun;
        [SerializeField] private Light _moon;
        [Tooltip("시작 시각(하루 비율). 0.25 = 해 뜸, 0.5 = 정오")]
        [SerializeField, Range(0f, 1f)] private float _time = 0.35f;
        [Tooltip("켜면 위 시작 시각과 상관없이 1일차 해 뜰 때(낮 10분을 꽉 채워서) 시작합니다. 위 값은 에디터에서 조명을 미리 볼 때만 씁니다.")]
        [SerializeField] private bool _startAtSunrise = true;
        [SerializeField] private bool _autoAdvance = true;
        [SerializeField, Min(1f)] private float _fastForward = 30f;
        [Tooltip("한낮 해 높이(도). 쿼터뷰에서 그림자가 잘 보이게 90보다 낮게 둡니다.")]
        [SerializeField, Range(10f, 90f)] private float _maxSunElevation = 60f;
        [Tooltip("해가 지나가는 방향(도). 정오에 해가 이 방향에서 비춥니다.")]
        [SerializeField] private float _sunAzimuth = 30f;
        [SerializeField] private float _sunIntensity = 0.85f;
        [SerializeField] private float _moonIntensity = 0.35f;
        [SerializeField] private Color _moonColor = new Color(0.55f, 0.65f, 1f);
        [Tooltip("밤에도 이보다 어두워지지 않게 하는 환경광")]
        [SerializeField] private Color _nightAmbientFloor = new Color(0.1f, 0.12f, 0.18f);
        [Tooltip("버튼으로 바꿀 때 낮·밤 시각(하루 비율)")]
        [SerializeField, Range(0f, 1f)] private float _toggleDayTime = 0.4f;
        [SerializeField, Range(0f, 1f)] private float _toggleNightTime = 0.95f;

        // 두 개가 씬에 있어도 시간은 하나만 돌립니다(둘 다 돌리면 시간이 두 배로 갑니다).
        private static DayNightCycle _driver;
        private bool _isNight;
        private float _night;

        /// <summary>밤이 되거나 낮이 될 때 한 번 부릅니다(true = 밤).</summary>
        public event Action<bool> NightChanged;

        public float TimeOfDay => _time;
        public bool IsNight => _isNight;
        public bool AutoAdvance { get => _autoAdvance; set => _autoAdvance = value; }

        /// <summary>시:분 문자열(게임 내 시각).</summary>
        public string ClockText
        {
            get
            {
                int minutes = (int)(_time * 24f * 60f) % (24 * 60);
                return $"{minutes / 60:00}:{minutes % 60:00}";
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoCreate()
        {
            if (FindAnyObjectByType<DayNightCycle>() != null) return;
            foreach (var behaviour in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (!(behaviour is IEater)) continue;
                new GameObject("DayNight").AddComponent<DayNightCycle>();
                return;
            }
        }

        private void Reset() => _sun = FindFirstObjectByType<Light>();

        private void OnEnable()
        {
            if (_sun == null) _sun = RenderSettings.sun;
            EnsureMoon();
            if (_driver == null && Application.isPlaying)
            {
                _driver = this;
                // 참가자는 곧 NetworkWorldClock이 호스트 시간으로 맞춥니다.
                WorldClock.Begin(1, _startAtSunrise ? 0f : ToClock(_time));
            }
            Apply(true);
        }

        private void OnDisable()
        {
            if (_driver != this) return;
            _driver = null;
            WorldClock.Running = false;
        }

        private void Update()
        {
            if (Application.isPlaying)
            {
                if (_driver == null) OnEnable();
                if (_driver == this && _autoAdvance)
                {
                    var keyboard = Keyboard.current;
                    bool fast = Application.isEditor && WorldClock.IsAuthority && keyboard != null && keyboard.f10Key.isPressed;
                    WorldClock.Advance(Time.deltaTime * (fast ? _fastForward : 1f));
                }
                _time = ToFraction(WorldClock.Time);
            }
            Apply(false);
        }

        private void LateUpdate()
        {
            // BK_EnvironmentManager가 Update에서 환경광을 정한 뒤, 밤에 너무 어둡지 않게 바닥값만 올립니다.
            if (_night <= 0f) return;
            var floor = _nightAmbientFloor * _night;
            var a = RenderSettings.ambientLight;
            RenderSettings.ambientLight = new Color(Mathf.Max(a.r, floor.r), Mathf.Max(a.g, floor.g), Mathf.Max(a.b, floor.b), a.a);
        }

        /// <summary>시간을 바로 바꿉니다(하루 비율 0~1, 같은 날 안에서). 게임 중에는 호스트·싱글에서만 됩니다.</summary>
        public void SetTime(float time01)
        {
            if (Application.isPlaying && !WorldClock.IsAuthority) return;
            _time = Mathf.Repeat(time01, 1f);
            if (Application.isPlaying) WorldClock.Sync(WorldClock.Day, ToClock(_time));
            Apply(false);
        }

        /// <summary>
        /// 디버그: 낮이면 그날 밤으로, 밤이면 다음 날 아침으로 바로 건너뜁니다. 시간은 늘 앞으로만 가므로 아침·밤 이벤트와 일차도 함께 넘어갑니다.
        /// 게임 중에는 호스트·싱글에서만 됩니다.
        /// </summary>
        public void ToggleDayNight()
        {
            if (!Application.isPlaying)
            {
                SetTime(_isNight ? _toggleDayTime : _toggleNightTime);
                return;
            }
            if (!WorldClock.IsAuthority) return;
            if (WorldClock.IsNight) WorldClock.Sync(WorldClock.Day + 1, ToClock(_toggleDayTime));
            else WorldClock.Sync(WorldClock.Day, ToClock(_toggleNightTime));
            _time = ToFraction(WorldClock.Time);
            Apply(false);
        }

        /// <summary>WorldClock 초 → 하루 비율. 낮(0~DaySeconds)이 0.25~0.75, 밤이 0.75~1.25.</summary>
        private static float ToFraction(float seconds)
        {
            float day = WorldClock.DaySeconds, night = WorldClock.CycleSeconds - WorldClock.DaySeconds;
            float f = seconds < day ? 0.25f + 0.5f * seconds / day : 0.75f + 0.5f * (seconds - day) / night;
            return Mathf.Repeat(f, 1f);
        }

        private static float ToClock(float fraction)
        {
            float day = WorldClock.DaySeconds, night = WorldClock.CycleSeconds - WorldClock.DaySeconds;
            float f = Mathf.Repeat(fraction - 0.25f, 1f);
            return f < 0.5f ? f / 0.5f * day : day + (f - 0.5f) / 0.5f * night;
        }

        private void Apply(bool force)
        {
            float elevation = _maxSunElevation * Mathf.Sin((_time - 0.25f) * Mathf.PI * 2f);
            float azimuth = _sunAzimuth + (_time - 0.5f) * 160f;
            if (_sun != null)
            {
                _sun.transform.rotation = Quaternion.Euler(elevation, azimuth, 0f);
                _sun.intensity = _sunIntensity * Mathf.Clamp01(elevation / 8f + 0.3f);
                _sun.enabled = elevation > -6f;
            }

            _night = Mathf.Clamp01(-elevation / 10f);
            if (_moon != null)
            {
                _moon.enabled = _night > 0.01f;
                _moon.intensity = _moonIntensity * _night;
                _moon.color = _moonColor;
                _moon.transform.rotation = Quaternion.Euler(Mathf.Max(25f, -elevation), azimuth + 180f, 0f);
            }

            // 생존 규칙(체온 등)과 같은 기준을 쓰도록, 게임 중에는 WorldClock의 낮밤을 따릅니다.
            bool night = Application.isPlaying && WorldClock.Running ? WorldClock.IsNight : elevation < -2f;
            if (night == _isNight && !force) return;
            _isNight = night;
            NightChanged?.Invoke(night);
        }

        private void EnsureMoon()
        {
            if (_moon != null) return;
            var go = new GameObject("Moon");
            go.transform.SetParent(transform, false);
            _moon = go.AddComponent<Light>();
            _moon.type = LightType.Directional;
            _moon.shadows = LightShadows.Soft;
            _moon.shadowStrength = 0.6f;
            _moon.enabled = false;
        }
    }
}
