using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// Pure Nature 데모 씬의 RenderSettings(하늘·안개·환경광)를 환경 프리팹과 같이 들고 다니다가 켜질 때 적용합니다.
    /// 씬마다 Lighting 창을 맞추지 않아도 프리팹만 놓으면 데모와 같은 분위기가 납니다. 값은 프로필 만들기 메뉴가 데모 씬에서 복사합니다.
    /// </summary>
    [DefaultExecutionOrder(-300)]
    public sealed class IslandAtmosphere : MonoBehaviour
    {
        [SerializeField] private Material _skybox;
        [SerializeField] private Light _sun;
        [SerializeField] private bool _fog = true;
        [SerializeField] private FogMode _fogMode = FogMode.Exponential;
        [SerializeField] private Color _fogColor = new Color(0.46f, 0.62f, 0.78f);
        [SerializeField] private float _fogDensity = 0.002f;
        [SerializeField] private float _fogStart = 300f;
        [SerializeField] private float _fogEnd = 1500f;
        [SerializeField] private AmbientMode _ambientMode = AmbientMode.Flat;
        [SerializeField] private Color _ambientSky = new Color(0.59f, 0.64f, 0.66f);
        [SerializeField] private Color _ambientEquator = new Color(0.11f, 0.13f, 0.13f);
        [SerializeField] private Color _ambientGround = new Color(0.05f, 0.04f, 0.04f);
        [SerializeField] private ReflectionProbe _reflectionProbe;

        public Light Sun => _sun;

        private void OnEnable() => Apply();

        public void Apply()
        {
            if (_skybox != null) RenderSettings.skybox = _skybox;
            if (_sun != null) RenderSettings.sun = _sun;
            RenderSettings.fog = _fog;
            RenderSettings.fogMode = _fogMode;
            RenderSettings.fogColor = _fogColor;
            RenderSettings.fogDensity = _fogDensity;
            RenderSettings.fogStartDistance = _fogStart;
            RenderSettings.fogEndDistance = _fogEnd;
            RenderSettings.ambientMode = _ambientMode;
            RenderSettings.ambientSkyColor = _ambientSky;
            RenderSettings.ambientLight = _ambientSky;
            RenderSettings.ambientEquatorColor = _ambientEquator;
            RenderSettings.ambientGroundColor = _ambientGround;
            DynamicGI.UpdateEnvironment();
        }

        /// <summary>섬을 새로 만들거나 낮밤이 바뀐 뒤 반사(물·젖은 바위)를 다시 찍습니다.</summary>
        public void RefreshReflections()
        {
            if (_reflectionProbe != null && _reflectionProbe.isActiveAndEnabled) _reflectionProbe.RenderProbe();
        }
    }
}
