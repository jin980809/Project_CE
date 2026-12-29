using UnityEngine;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 날씨에 따라 나무·덤불·풀을 흔든다. BK 식물 셰이더는 평소에도 정점마다 바람을 계산하므로, 그 전역값만 키운다.
    /// 그래서 나무를 하나씩 움직이거나 가까운 나무를 고르지 않아도 되고, 폭풍우라고 GPU 일이 늘지 않는다.
    /// 흔들리는 그림자는 그림자 거리(PC 35m) 안에서만 그려진다.
    /// </summary>
    internal sealed class StormWind
    {
        // 폭풍우가 가장 셀 때 평소의 몇 배인지. 세기는 휘는 폭, 빠르기는 흔들리는 주기.
        private const float SwayPower = 3.6f, SwaySpeed = 2.6f, GustSpeed = 6f, LeafPower = 3.2f, LeafSpeed = 3.5f;

        private static readonly int WindPower = Shader.PropertyToID("WindPower");
        private static readonly int MicroPower = Shader.PropertyToID("MicroPower");

        private Kept<float> _sway, _leaf;
        private Phase _swayPhase = new Phase("WindSpeed"), _gustPhase = new Phase("WindBurstsSpeed"), _leafPhase = new Phase("MicroSpeed");
        private bool _blowing;

        /// <summary>지금 돌풍 세기(0~1). 나무·바람 소리가 같이 커졌다 작아진다.</summary>
        public float Gust { get; private set; }

        /// <summary>BK_EnvironmentManager가 Update에서 평소 값을 적은 뒤(LateUpdate) 부른다. strength: 0 잔잔함 ~ 1 폭풍우.</summary>
        public void Tick(float strength)
        {
            float now = Time.time;
            Gust = strength * Mathf.Lerp(.55f, 1f, Mathf.PerlinNoise(now * .35f, 3.7f));
            if (strength > 0f) _blowing = true;
            // 바람이 한 번도 안 불었으면 원래 값 그대로 둔다.
            if (!_blowing) return;

            Shader.SetGlobalFloat(WindPower, _sway.Written(_sway.Original(Shader.GetGlobalFloat(WindPower)) * Mathf.Lerp(1f, SwayPower, Gust)));
            Shader.SetGlobalFloat(MicroPower, _leaf.Written(_leaf.Original(Shader.GetGlobalFloat(MicroPower)) * Mathf.Lerp(1f, LeafPower, Gust)));
            _swayPhase.Tick(now, Mathf.Lerp(1f, SwaySpeed, strength));
            _gustPhase.Tick(now, Mathf.Lerp(1f, GustSpeed, strength));
            _leafPhase.Tick(now, Mathf.Lerp(1f, LeafSpeed, strength));
        }

        public void Restore()
        {
            if (!_blowing) return;
            _blowing = false;
            if (_sway.Restore(Shader.GetGlobalFloat(WindPower), out float sway)) Shader.SetGlobalFloat(WindPower, sway);
            if (_leaf.Restore(Shader.GetGlobalFloat(MicroPower), out float leaf)) Shader.SetGlobalFloat(MicroPower, leaf);
            _swayPhase.Restore();
            _gustPhase.Restore();
            _leafPhase.Restore();
        }

        // 셰이더는 "게임 시간 × 빠르기"로 흔들림 위치를 정한다. 빠르기를 그냥 바꾸면 지난 시간 전체에 곱해져 나무가 덜덜 떤다.
        // 그래서 흔들린 만큼을 여기서 쌓고, 시간을 곱했을 때 그 값이 나오는 빠르기를 거꾸로 구해 넘긴다.
        private struct Phase
        {
            private readonly int _id;
            private Kept<float> _speed;
            private double _phase;
            private float _last;
            private bool _started;

            public Phase(string name) : this() => _id = Shader.PropertyToID(name);

            public void Tick(float now, float scale)
            {
                if (now < .01f) return;
                float normal = _speed.Original(Shader.GetGlobalFloat(_id));
                if (!_started)
                {
                    _started = true;
                    _phase = (double)now * normal;
                }
                else _phase += (double)(now - _last) * normal * scale;
                _last = now;
                Shader.SetGlobalFloat(_id, _speed.Written((float)(_phase / now)));
            }

            public void Restore()
            {
                _started = false;
                if (_speed.Restore(Shader.GetGlobalFloat(_id), out float normal)) Shader.SetGlobalFloat(_id, normal);
            }
        }
    }
}
