using UnityEngine;

namespace ProjectCE.Features.WorldGen
{
    /// <summary>시작 캠프 모닥불 빛이 일렁이게 합니다.</summary>
    [RequireComponent(typeof(Light))]
    public sealed class CampfireFlicker : MonoBehaviour
    {
        [SerializeField] private float _baseIntensity = 2.5f;
        [SerializeField, Range(0f, 1f)] private float _flicker = 0.25f;
        [SerializeField] private float _speed = 7f;
        private Light _light;
        private float _offset;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _offset = transform.position.x * 0.37f + transform.position.z * 0.11f;
        }

        private void Update()
        {
            float t = Time.time * _speed + _offset;
            float n = Mathf.PerlinNoise(t, _offset) * 0.7f + Mathf.PerlinNoise(t * 2.3f, _offset + 5f) * 0.3f;
            _light.intensity = _baseIntensity * (1f - _flicker + _flicker * 2f * n);
        }
    }
}
