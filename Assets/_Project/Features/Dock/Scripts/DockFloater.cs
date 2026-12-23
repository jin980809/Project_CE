using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Features.Dock
{
    /// <summary>
    /// 물에 뜬 상자. 밟으면 퐁당 내려앉아 계속 가라앉고, 비키면 출렁이며 다시 떠오른다.
    ///
    /// 물리(Rigidbody 부력)를 쓰지 않는 이유: 몸이 CharacterController라 무게가 상자에 전해지지 않고,
    /// PC마다 물리 결과가 달라 서로 다른 자리에 뜬다. 사람이 선 자리만으로 움직이면 따로 맞출 것이 없다.
    /// </summary>
    [DefaultExecutionOrder(-10)] // 사람이 움직이기 전에 상자 자리를 정한다.
    public sealed class DockFloater : MonoBehaviour
    {
        // 상자 반폭과 높이(CE_Dock_Crate_Float 모델: 1.12 x 0.9 x 1.12m).
        private const float HalfWidth = .56f, Height = .9f;
        // 윗면에서 이 안에 발이 있으면 밟은 것으로 본다. 가장자리에 걸친 발도 치려고 폭에 조금 여유를 둔다.
        private const float FootAbove = .15f, FootBelow = .3f, EdgeReach = .15f, BodyRadius = .35f;
        private const float Spring = 18f, Drag = 2.4f, TiltRate = 5f, Settle = 5f;

        /// <summary>상자가 무게를 느낄 사람들(발 위치). 켜질 때 넣고 꺼질 때 뺀다.</summary>
        public static readonly List<Transform> People = new List<Transform>();

        [Tooltip("밟는 순간 내려앉는 빠르기(m/s)")]
        [SerializeField, Min(0f)] private float _plopSpeed = 1.6f;
        [Tooltip("계속 서 있을 때 가라앉는 빠르기(m/s)")]
        [SerializeField, Min(0f)] private float _sinkSpeed = .5f;
        [Tooltip("다시 떠오르는 가장 큰 빠르기(m/s)")]
        [SerializeField, Min(.1f)] private float _riseSpeed = 1.5f;
        [Tooltip("가장 깊이 가라앉는 거리(m)")]
        [SerializeField, Min(0f)] private float _maxSink = 1.75f;
        [Tooltip("밟은 쪽으로 기우는 각도(°)")]
        [SerializeField, Range(0f, 20f)] private float _tilt = 6f;
        [Tooltip("혼자 떠 있을 때 출렁이는 높이(m)")]
        [SerializeField, Min(0f)] private float _bob = .03f;

        private Vector3 _home;
        private Quaternion _turn, _lean = Quaternion.identity;
        private float _offset, _speed, _bobWeight = 1f;
        private bool _loaded;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() => People.Clear();

        private void Start()
        {
            _home = transform.position;
            _turn = transform.rotation;
            // 얕은 곳에서는 바닥에 얹힌다.
            var site = FindFirstObjectByType<DockSite>();
            if (site != null) _maxSink = Mathf.Clamp(_home.y - (site.SeaLevel - site.WaterDepth(_home)), 0f, _maxSink);
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, .05f);
            if (dt <= 0f) return;
            float top = transform.position.y + Height;
            bool loaded = false;
            // 가라앉은 상자 위에서 헤엄치는 사람을 밀어 올리지 않게, 그 발밑까지만 떠오른다.
            float ceiling = float.MaxValue;
            var lean = Vector3.zero;
            for (int i = 0; i < People.Count; i++)
            {
                if (People[i] == null) continue;
                var feet = People[i].position;
                var side = Quaternion.Inverse(_turn) * (feet - _home);
                float out_ = Mathf.Max(Mathf.Abs(side.x), Mathf.Abs(side.z));
                if (out_ > HalfWidth + BodyRadius || feet.y < top - FootBelow) continue;
                if (out_ <= HalfWidth + EdgeReach && feet.y <= top + FootAbove)
                {
                    loaded = true;
                    lean += new Vector3(side.z, 0f, -side.x) / HalfWidth;
                }
                else ceiling = Mathf.Min(ceiling, feet.y - .05f);
            }

            if (loaded)
            {
                if (!_loaded) _speed = Mathf.Min(_speed, -_plopSpeed);
                _speed = Mathf.MoveTowards(_speed, -_sinkSpeed, Settle * dt);
            }
            else
            {
                _speed += (-_offset * Spring - _speed * Drag) * dt;
                _speed = Mathf.Min(_speed, _riseSpeed);
            }

            _loaded = loaded;
            float next = Mathf.Max(-_maxSink, _offset + _speed * dt);
            if (!loaded && next > _offset) next = Mathf.Max(_offset, Mathf.Min(next, ceiling - Height - _home.y));
            if (Mathf.Approximately(next, _offset)) _speed = 0f;
            _offset = next;

            _bobWeight = Mathf.MoveTowards(_bobWeight, loaded ? 0f : 1f, dt);
            float bob = Mathf.Sin(Time.time * 1.3f + _home.x) * _bob * _bobWeight;
            _lean = Quaternion.Slerp(_lean, Quaternion.Euler(Vector3.ClampMagnitude(lean, 1f) * _tilt), 1f - Mathf.Exp(-TiltRate * dt));
            transform.SetPositionAndRotation(_home + Vector3.up * (_offset + bob), _turn * _lean);
            // 프로젝트가 자동 동기화를 꺼 두어, 알려 주지 않으면 이번 프레임의 발이 예전 윗면에 닿는다.
            if (loaded) Physics.SyncTransforms();
        }
    }
}
