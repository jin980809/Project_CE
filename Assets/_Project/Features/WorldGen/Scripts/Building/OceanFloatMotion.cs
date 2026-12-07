using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>
    /// 물에 얹힌 물체(좌초한 수상비행기 등)를 파도에 맞춰 흔듭니다.
    /// 물 셰이더의 잔물결(높이 0.12m, 파장 약 10m)만 따르면 자글자글 떨리기만 해서,
    /// 바다 쪽에서 밀려오는 긴 너울 여러 겹을 더하고 선체가 늦게 따라오게 해 "파도에 실려 출렁이는" 느낌을 냅니다.
    /// 기울기는 너울의 경사로 정하므로 오르내림보다 약 1/4 주기 앞서 고개를 들고 숙입니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class OceanFloatMotion : MonoBehaviour
    {
        [SerializeField] private Transform _visual;
        [SerializeField] private Material _oceanMaterial;

        [Header("너울 (바다 쪽에서 밀려오는 긴 파도)")]
        [Tooltip("너울이 나아가는 방향(월드 XZ). 0이면 물 셰이더의 _WavesDirection을 씁니다.")]
        [SerializeField] private Vector2 _swellDirection;
        [Tooltip("너울 전체 높이 배율. 좌초한 상태라 크게 떠다니지 않게 작게 둡니다.")]
        [SerializeField, Range(0f, 3f)] private float _swellStrength = 1f;
        [Tooltip("물 셰이더 잔물결을 얼마나 섞을지(1 = 셰이더 그대로).")]
        [SerializeField, Range(0f, 1f)] private float _chopStrength = 0.3f;
        [Tooltip("선체가 물결을 따라가는 느림(초). 클수록 무겁게 출렁입니다.")]
        [SerializeField, Range(0.05f, 2f)] private float _inertia = 0.45f;
        [Tooltip("기울기 최대값(도). 좌초한 비행기가 뒤집힐 듯 기울지 않게 막습니다.")]
        [SerializeField, Range(0f, 10f)] private float _maxTilt = 3.5f;

        // 너울 3겹: 진폭(m), 파장(m), 주기(초), 진행 방향 비틀기(도). 주기가 서로 나눠떨어지지 않아 같은 모양이 잘 반복되지 않습니다.
        private static readonly float[] SwellAmp = { 0.11f, 0.06f, 0.035f };
        private static readonly float[] SwellLength = { 34f, 21f, 13f };
        private static readonly float[] SwellPeriod = { 5.7f, 4.1f, 3.3f };
        private static readonly float[] SwellTurn = { 0f, 22f, -31f };

        // 선체 크기(m): 기수·꼬리, 좌우 날개 쪽 표본점 거리.
        private const float Fore = 2.4f;
        private const float Side = 1.68f;

        private Vector3 _restPosition;
        private Quaternion _restRotation;
        private float _phase;
        private float _heave, _pitch, _roll;
        private bool _settled;

        private void OnEnable()
        {
            if (_visual == null) return;
            _restPosition = _visual.localPosition;
            _restRotation = _visual.localRotation;
            // 위치로 시작 위상을 정해 여러 개를 놓아도 똑같이 움직이지 않게 합니다.
            var p = transform.position;
            _phase = Mathf.Repeat(p.x * 0.137f + p.z * 0.291f, Mathf.PI * 2f);
            _settled = false;
        }

        private void OnDisable()
        {
            if (_visual != null) _visual.SetLocalPositionAndRotation(_restPosition, _restRotation);
        }

        private void LateUpdate() => ApplyWave(Time.time, Time.deltaTime);

        private void ApplyWave(float time, float deltaTime)
        {
            if (_visual == null) return;

            float chopHeight = WaveParameter("_WavesHeight", .12f);
            float chopSpeed = WaveParameter("_WavesSpeed", 5f);
            float chopScale = WaveParameter("_WavesScale", 10f) * .01f;
            Vector2 dir = _swellDirection;
            if (dir.sqrMagnitude < 1e-4f) dir = WaveDirection();

            Vector3 bow = transform.TransformPoint(new Vector3(0f, 0f, Fore));
            Vector3 stern = transform.TransformPoint(new Vector3(0f, 0f, -Fore));
            Vector3 port = transform.TransformPoint(new Vector3(-Side, 0f, 0f));
            Vector3 starboard = transform.TransformPoint(new Vector3(Side, 0f, 0f));
            float front = Sample(bow), back = Sample(stern);
            float left = Sample(port), right = Sample(starboard);

            float heave = (front + back + left + right) * .25f;
            float pitch = Mathf.Atan2(back - front, Fore * 2f) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2(right - left, Side * 2f) * Mathf.Rad2Deg;
            // 아주 느린 좌우 흔들림(요): 너울에 선체가 살짝 비틀리는 정도.
            float yaw = 0.4f * Mathf.Sin(time * 0.23f + _phase);

            // 선체는 물보다 무거워 늦게 따라옵니다. 첫 프레임은 바로 맞춰 튀지 않게 합니다.
            float follow = _settled ? 1f - Mathf.Exp(-deltaTime / _inertia) : 1f;
            _settled = true;
            _heave += (heave - _heave) * follow;
            _pitch += (Mathf.Clamp(pitch, -_maxTilt, _maxTilt) - _pitch) * follow;
            _roll += (Mathf.Clamp(roll, -_maxTilt, _maxTilt) - _roll) * follow;

            _visual.SetLocalPositionAndRotation(_restPosition + Vector3.up * _heave,
                Quaternion.Euler(_pitch, yaw, _roll) * _restRotation);

            float Sample(Vector3 point)
            {
                // 너울: 바다 쪽에서 오는 진행파. 같은 점에서도 기수·꼬리가 다른 위상을 받아 앞뒤로 넘실댑니다.
                float swell = 0f;
                for (int i = 0; i < SwellAmp.Length; i++)
                {
                    float a = SwellTurn[i] * Mathf.Deg2Rad;
                    float dx = dir.x * Mathf.Cos(a) - dir.y * Mathf.Sin(a);
                    float dz = dir.x * Mathf.Sin(a) + dir.y * Mathf.Cos(a);
                    float along = point.x * dx + point.z * dz;
                    float k = Mathf.PI * 2f / SwellLength[i];
                    float w = Mathf.PI * 2f / SwellPeriod[i];
                    swell += SwellAmp[i] * Mathf.Sin(k * along - w * time + _phase * (i + 1));
                }
                // 잔물결: BK_Water가 정점마다 쓰는 것과 같은 월드 XZ 심플렉스 파도.
                float offset = time * chopSpeed;
                float chop = chopHeight * .5f * Simplex((point.x + offset) * chopScale, (point.z + offset) * chopScale);
                return swell * _swellStrength + chop * _chopStrength;
            }
        }

        private Vector2 WaveDirection()
        {
            if (_oceanMaterial != null && _oceanMaterial.HasProperty("_WavesDirection"))
            {
                Vector4 d = _oceanMaterial.GetVector("_WavesDirection");
                var v = new Vector2(d.x, d.y);
                if (v.sqrMagnitude > 1e-4f) return v.normalized;
            }
            return new Vector2(0.70710677f, 0.70710677f);
        }

        private float WaveParameter(string property, float fallback) =>
            _oceanMaterial != null && _oceanMaterial.HasProperty(property) ? _oceanMaterial.GetFloat(property) : fallback;

        private static float Simplex(float x, float y)
        {
            const float skew = .3660254038f;
            const float unskew = .2113248654f;
            float skewed = (x + y) * skew;
            float cellX = Mathf.Floor(x + skewed), cellY = Mathf.Floor(y + skewed);
            float unskewed = (cellX + cellY) * unskew;
            float x0 = x - cellX + unskewed, y0 = y - cellY + unskewed;
            float stepX = x0 > y0 ? 1f : 0f, stepY = 1f - stepX;
            float i = Mod289(cellX), j = Mod289(cellY);
            return 130f * (Corner(x0, y0, i, j) +
                Corner(x0 + unskew - stepX, y0 + unskew - stepY, i + stepX, j + stepY) +
                Corner(x0 + 2f * unskew - 1f, y0 + 2f * unskew - 1f, i + 1f, j + 1f));
        }

        private static float Corner(float x, float y, float i, float j)
        {
            float hash = Permute(Permute(j) + i) / 41f;
            float gradient = 2f * (hash - Mathf.Floor(hash)) - 1f;
            float h = Mathf.Abs(gradient) - .5f;
            float a = gradient - Mathf.Floor(gradient + .5f);
            float weight = Mathf.Max(.5f - x * x - y * y, 0f);
            weight *= weight;
            return weight * weight * (1.792842914f - .853734721f * (a * a + h * h)) * (a * x + h * y);
        }

        private static float Mod289(float value) => value - Mathf.Floor(value / 289f) * 289f;
        private static float Permute(float value) => Mod289((value * 34f + 1f) * value);
    }
}
