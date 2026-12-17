using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 큰 나무 수관이 탑뷰에서 발판(연료통)과 사다리를 가리지 않도록, 화면 가운데(생존자 근처)가 나무에 가까워지면 수관을 반투명하게 합니다.
    /// 처음 흐려질 때 수관 재질을 투명(URP Lit Transparent) 복사본으로 바꾸고, 멀어져 다 차면 원래 재질로 되돌립니다.
    /// </summary>
    public sealed class BigTreeCanopyFade : MonoBehaviour
    {
        /// <summary>화면 가운데가 이 거리(m, 수평) 안이면 가장 흐리게, Far 밖이면 그대로.</summary>
        private const float Near = 22f, Far = 32f;
        private const float FadedAlpha = 0.25f, Speed = 3f;

        [SerializeField] private Renderer[] _canopy;

        private Material[][] _opaque;
        private Material[][] _faded;
        private float _alpha = 1f;
        private bool _usingFaded;

        public void SetCanopy(Renderer[] canopy) => _canopy = canopy;

        private void Update()
        {
            if (_canopy == null || _canopy.Length == 0) return;
            float target = 1f;
            // 기믹 카메라 연출 중 카메라가 나무 가까이 있으면 수관을 흐려 윗가지의 연료통이 보이게 한다(12-16).
            if (GimmickCutscene.Playing && CameraNear(CutsceneNear)) target = FadedAlpha;
            else if (FocusPoint(out var focus))
            {
                var d = focus - transform.position;
                d.y = 0f;
                float t = Mathf.InverseLerp(Near, Far, d.magnitude);
                target = Mathf.Lerp(FadedAlpha, 1f, t);
            }
            // 연출로 시간이 멈춰 있어도 흐려지게 멈추지 않는 시간으로 센다.
            _alpha = Mathf.MoveTowards(_alpha, target, Speed * Time.unscaledDeltaTime);
            Apply();
        }

        private const float CutsceneNear = 60f;

        private bool CameraNear(float range)
        {
            var cam = Camera.main;
            if (cam == null) return false;
            var d = cam.transform.position - transform.position;
            d.y = 0f;
            return d.sqrMagnitude <= range * range;
        }

        // 쿼터뷰 카메라는 생존자를 화면 가운데에 둡니다. 가운데 광선이 나무 밑동 높이 평면과 만나는 점을 생존자 자리로 봅니다.
        private bool FocusPoint(out Vector3 point)
        {
            point = default;
            var cam = Camera.main;
            if (cam == null) return false;
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            var plane = new Plane(Vector3.up, transform.position);
            if (!plane.Raycast(ray, out float enter)) return false;
            point = ray.GetPoint(enter);
            return true;
        }

        private void Apply()
        {
            bool wantFaded = _alpha < 0.995f;
            if (wantFaded && _faded == null) BuildFaded();
            if (wantFaded != _usingFaded)
            {
                for (int i = 0; i < _canopy.Length; i++)
                    if (_canopy[i] != null) _canopy[i].sharedMaterials = wantFaded ? _faded[i] : _opaque[i];
                _usingFaded = wantFaded;
            }
            if (!wantFaded) return;
            foreach (var set in _faded)
                foreach (var m in set)
                {
                    if (m == null) continue;
                    if (m.HasProperty("_BaseColor"))
                    {
                        var c = m.GetColor("_BaseColor");
                        c.a = _alpha;
                        m.SetColor("_BaseColor", c);
                    }
                    if (m.HasProperty("_Color"))
                    {
                        var c = m.GetColor("_Color");
                        c.a = _alpha;
                        m.SetColor("_Color", c);
                    }
                }
        }

        private void BuildFaded()
        {
            _opaque = new Material[_canopy.Length][];
            _faded = new Material[_canopy.Length][];
            for (int i = 0; i < _canopy.Length; i++)
            {
                var source = _canopy[i] != null ? _canopy[i].sharedMaterials : new Material[0];
                _opaque[i] = source;
                _faded[i] = new Material[source.Length];
                for (int k = 0; k < source.Length; k++)
                    _faded[i][k] = source[k] != null ? Transparent(source[k]) : null;
            }
        }

        // URP Lit을 반투명(Alpha 섞기)으로 바꾼 복사본. 빌드에서 투명 변형이 빠졌으면 불투명으로 보일 수 있습니다(Unity에서 확인 필요).
        private static Material Transparent(Material source)
        {
            var m = new Material(source) { name = source.name + " (반투명)" };
            if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 1f);
            if (m.HasProperty("_Blend")) m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return m;
        }

        private void OnDestroy()
        {
            if (_faded == null) return;
            foreach (var set in _faded)
                foreach (var m in set)
                    if (m != null) Destroy(m);
        }
    }
}
