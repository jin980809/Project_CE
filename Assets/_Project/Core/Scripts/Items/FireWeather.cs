using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 불 하나가 비·폭풍우를 얼마나 맞는지. 불을 가진 쪽(모닥불·든 횃불·세운 횃불)이 하나씩 들고 매 프레임 Tick을 부른다.
    /// - 비: 지붕이 없으면 연료가 빨리 탄다.
    /// - 폭풍우: 쉼터 밖이면 버티지 못한다. 쉼터 안이면 모닥불만 시트 Weather의 FirewoodBurnRate만큼 빨리 탄다.
    /// 날씨와 건축물은 모든 PC에서 같으므로 따로 보내지 않아도 결과가 같다.
    /// </summary>
    public sealed class FireWeather
    {
        /// <summary>비를 맞는 불이 타는 빠르기. 시트에 없어 임시값.</summary>
        public const float RainBurnRate = 2f;

        /// <summary>폭풍우를 맞는 횃불이 버티는 시간(초). 임시값.</summary>
        public const float TorchHoldSeconds = 10f;

        // 자리를 다시 보는 간격(초). 비가 올 때만 본다.
        private const float CheckEvery = .5f;

        private float _nextCheck, _exposed;
        private CoverKind _cover;

        /// <summary>쉼터 밖에서 폭풍우를 맞고 있는지.</summary>
        public bool Battered { get; private set; }

        /// <summary>모닥불의 연료가 타는 빠르기(평소 1).</summary>
        public float BurnRate { get; private set; } = 1f;

        /// <summary>횃불이 타는 빠르기(평소 1). 폭풍우여도 쉼터 안이면 평소와 같고, 지붕 밖에서 비를 맞을 때만 빨라진다(12-28 C84).</summary>
        public float TorchBurnRate { get; private set; } = 1f;

        /// <summary>횃불이 폭풍우를 못 버티고 꺼졌는지. 폭풍우가 그치거나 쉼터에 들어가면 풀린다.</summary>
        public bool TorchOut => _exposed >= TorchHoldSeconds;

        /// <summary>꺼져 가는 횃불의 세기(1 → .3).</summary>
        public float TorchStrength => Mathf.Lerp(1f, .3f, _exposed / TorchHoldSeconds);

        public void Tick(float dt, Vector3 at, float roofFrom, float wallFrom, Transform self)
        {
            var today = WorldWeather.Today;
            if (!WorldWeather.IsRain(today))
            {
                _nextCheck = _exposed = 0f;
                Battered = false;
                BurnRate = TorchBurnRate = 1f;
                return;
            }
            _nextCheck -= dt;
            if (_nextCheck <= 0f)
            {
                _nextCheck = CheckEvery;
                _cover = WeatherCover.At(at, roofFrom, wallFrom, self);
            }
            bool storm = today == WeatherKind.Storm;
            Battered = storm && _cover != CoverKind.Shelter;
            TorchBurnRate = _cover == CoverKind.Open ? RainBurnRate : 1f;
            BurnRate = storm ? StormBurnRate : TorchBurnRate;
            _exposed = Battered ? Mathf.Min(TorchHoldSeconds, _exposed + dt) : 0f;
        }

        private static float StormBurnRate => (Tables.Weather[7104].FirewoodBurnRate ?? 10000) / 10000f;
    }
}
