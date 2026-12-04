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
    /// - 화면 위 가운데에 "n일째 · 낮 · 해 질 때까지 02:10"을 보여 줍니다(기획서 7-3: 해 질 때까지 남은 시간이 가장 중요).
    /// - 테스트용: 에디터에서 F10을 누르고 있는 동안 시간이 빨리 갑니다.
    /// 씬에 없으면, 생존자(IEater)가 있는 씬에 자동으로 하나 만들어집니다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class DayNightCycle : MonoBehaviour
    {
        [SerializeField] private Light _sun;
        [SerializeField] private Light _moon;
        [SerializeField] private Font _font;
        [Tooltip("시작 시각(하루 비율). 0.25 = 해 뜸, 0.5 = 정오")]
        [SerializeField, Range(0f, 1f)] private float _time = 0.35f;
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
        private GUIStyle _style;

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
                WorldClock.Day = 1;
                WorldClock.Time = ToClock(_time);
                WorldClock.Running = true;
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
                    float speed = Application.isEditor && keyboard != null && keyboard.f10Key.isPressed ? _fastForward : 1f;
                    float time = WorldClock.Time + Time.deltaTime * speed;
                    if (time >= WorldClock.CycleSeconds)
                    {
                        time -= WorldClock.CycleSeconds;
                        WorldClock.Day++;
                    }
                    WorldClock.Time = time;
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

        /// <summary>시간을 바로 바꿉니다(하루 비율 0~1).</summary>
        public void SetTime(float time01)
        {
            _time = Mathf.Repeat(time01, 1f);
            if (Application.isPlaying) WorldClock.Time = ToClock(_time);
            Apply(false);
        }

        /// <summary>낮이면 밤으로, 밤이면 낮으로 바로 바꿉니다. 자동 진행은 그 시각부터 이어집니다.</summary>
        public void ToggleDayNight() => SetTime(_isNight ? _toggleDayTime : _toggleNightTime);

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

        private void OnGUI()
        {
            if (_driver != this || Event.current.type != EventType.Repaint) return;
            float s = Mathf.Clamp(Screen.height / 720f, .7f, 1.6f);
            if (_style == null)
                _style = new GUIStyle(GUI.skin.label) { font = _font, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            _style.fontSize = Mathf.RoundToInt(17 * s);
            int left = Mathf.CeilToInt(WorldClock.Left);
            string clock = (left / 60).ToString("00") + ":" + (left % 60).ToString("00");
            bool night = WorldClock.IsNight;
            string text = WorldClock.Day + "일째  ·  " + (night ? "밤  ·  해 뜰 때까지 " : "낮  ·  해 질 때까지 ") + clock;
            var rect = new Rect(Screen.width * .5f - 170 * s, 8 * s, 340 * s, 30 * s);
            var old = GUI.color;
            GUI.color = new Color(.055f, .075f, .075f, .7f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
            // 해 지기 1분 전부터는 주황색으로 알린다.
            _style.normal.textColor = night ? new Color(.7f, .8f, 1f) : left <= 60 ? new Color(1, .7f, .35f) : Color.white;
            GUI.Label(rect, text, _style);
        }
    }
}
