using ProjectCE.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 섬의 낮밤(기획서: 낮 10분 + 밤 7분 = 17분, 날짜는 끝없이 이어짐). Core의 WorldClock을 돌리고 화면을 바꿉니다.
    /// - 낮에는 해가 동쪽에서 서쪽으로 지나가고, 해 지기 1분 전부터 어두워져 밤에는 푸른 달빛만 아주 약하게 남습니다.
    ///   해 뜨기 1분 전부터 다시 밝아집니다. 그래서 밤에는 모닥불·횃불 빛 안만 잘 보입니다(기획서 아트: 주황 불빛 vs 푸른 어둠).
    /// - 화면 위 가운데에 "n일째 · 낮 · 해 질 때까지 02:10"을 보여 줍니다(기획서 7-3: 해 질 때까지 남은 시간이 가장 중요).
    /// - 테스트용: 에디터에서 F10을 누르고 있는 동안 시간이 30배 빨리 갑니다.
    /// 씬에 없으면, 생존자(IEater)가 있는 씬에 자동으로 하나 만들어집니다. 끄면 조명을 처음대로 돌립니다.
    /// 아직 없는 것: 빛 경계선(바닥의 옅은 선, 셰이더), 밤 생물, 하루가 넘어갈 때 저장.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        [SerializeField] private Light _sun;
        [SerializeField] private Font _font;
        // 시작 시각(낮의 몇 %가 지난 때).
        [SerializeField, Range(0, 1)] private float _startDayFraction = .25f;
        [SerializeField, Min(1)] private float _fastForward = 30;
        private static readonly Color MoonColor = new Color(.45f, .55f, .95f);
        private static readonly Color NightAmbient = new Color(.05f, .07f, .13f);
        private static readonly Color NightFog = new Color(.03f, .045f, .08f);
        private const float MoonIntensity = .08f;

        private bool _captured;
        private float _sunIntensity;
        private Color _sunColor;
        private Quaternion _sunRotation;
        private float _sunYaw;
        private Color _ambientSky, _ambientEquator, _ambientGround, _ambientLight, _fogColor, _background;
        private float _ambientIntensity;
        private Camera _camera;
        private Material _skybox, _skyboxCopy;
        private GUIStyle _style;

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

        private void OnEnable()
        {
            WorldClock.Day = 1;
            WorldClock.Time = WorldClock.DaySeconds * _startDayFraction;
            WorldClock.Running = true;
        }

        // 다른 것들이 Start에서 조명·카메라 색을 정한 뒤에 처음 값을 기억한다.
        private void Capture()
        {
            _captured = true;
            if (_sun == null) _sun = RenderSettings.sun;
            if (_sun == null)
                foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (light.type == LightType.Directional)
                    {
                        _sun = light;
                        break;
                    }
            if (_sun != null)
            {
                _sunIntensity = _sun.intensity;
                _sunColor = _sun.color;
                _sunRotation = _sun.transform.rotation;
                _sunYaw = _sunRotation.eulerAngles.y;
            }
            _ambientSky = RenderSettings.ambientSkyColor;
            _ambientEquator = RenderSettings.ambientEquatorColor;
            _ambientGround = RenderSettings.ambientGroundColor;
            _ambientLight = RenderSettings.ambientLight;
            _ambientIntensity = RenderSettings.ambientIntensity;
            _fogColor = RenderSettings.fogColor;
            _camera = Camera.main;
            if (_camera != null) _background = _camera.backgroundColor;
            // 하늘 재질은 에셋이라 직접 바꾸면 에디터에서 그대로 남는다. 복사본을 쓰고 끌 때 되돌린다.
            _skybox = RenderSettings.skybox;
            if (_skybox != null && _skybox.HasProperty("_Exposure"))
            {
                _skyboxCopy = new Material(_skybox);
                RenderSettings.skybox = _skyboxCopy;
            }
        }

        private void Update()
        {
            if (!_captured) Capture();
            var keyboard = Keyboard.current;
            float speed = Application.isEditor && keyboard != null && keyboard.f10Key.isPressed ? _fastForward : 1;
            float time = WorldClock.Time + Time.deltaTime * speed;
            if (time >= WorldClock.CycleSeconds)
            {
                time -= WorldClock.CycleSeconds;
                WorldClock.Day++;
            }
            WorldClock.Time = time;
            Apply(WorldClock.Darkness);
        }

        private void Apply(float dark)
        {
            if (_sun != null)
            {
                float time = WorldClock.Time;
                float elevation;
                if (!WorldClock.IsNight) elevation = Mathf.Lerp(10, 170, time / WorldClock.DaySeconds);
                // 완전히 어두워진 동안은 높이 뜬 달, 그 앞뒤(해 진 직후·해 뜨기 직전)는 지평선 가까이.
                else if (dark >= .999f) elevation = 55;
                else elevation = time < WorldClock.DaySeconds + 60 ? 170 : 10;
                bool moon = WorldClock.IsNight && dark >= .999f;
                _sun.transform.rotation = Quaternion.Euler(elevation, moon ? _sunYaw + 140 : _sunYaw, 0);
                _sun.intensity = Mathf.Lerp(_sunIntensity, _sunIntensity * MoonIntensity, dark);
                _sun.color = Color.Lerp(_sunColor, MoonColor, dark);
            }
            RenderSettings.ambientSkyColor = Color.Lerp(_ambientSky, NightAmbient, dark);
            RenderSettings.ambientEquatorColor = Color.Lerp(_ambientEquator, NightAmbient * .8f, dark);
            RenderSettings.ambientGroundColor = Color.Lerp(_ambientGround, NightAmbient * .5f, dark);
            RenderSettings.ambientLight = Color.Lerp(_ambientLight, NightAmbient, dark);
            RenderSettings.ambientIntensity = Mathf.Lerp(_ambientIntensity, _ambientIntensity * .25f, dark);
            RenderSettings.fogColor = Color.Lerp(_fogColor, NightFog, dark);
            if (_camera != null) _camera.backgroundColor = Color.Lerp(_background, NightFog, dark);
            if (_skyboxCopy != null) _skyboxCopy.SetFloat("_Exposure", Mathf.Lerp(_skybox.GetFloat("_Exposure"), .05f, dark));
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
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

        private void OnDisable()
        {
            WorldClock.Running = false;
            if (!_captured) return;
            _captured = false;
            if (_sun != null)
            {
                _sun.transform.rotation = _sunRotation;
                _sun.intensity = _sunIntensity;
                _sun.color = _sunColor;
            }
            RenderSettings.ambientSkyColor = _ambientSky;
            RenderSettings.ambientEquatorColor = _ambientEquator;
            RenderSettings.ambientGroundColor = _ambientGround;
            RenderSettings.ambientLight = _ambientLight;
            RenderSettings.ambientIntensity = _ambientIntensity;
            RenderSettings.fogColor = _fogColor;
            if (_camera != null) _camera.backgroundColor = _background;
            if (_skyboxCopy != null)
            {
                RenderSettings.skybox = _skybox;
                Destroy(_skyboxCopy);
                _skyboxCopy = null;
            }
        }
    }
}
