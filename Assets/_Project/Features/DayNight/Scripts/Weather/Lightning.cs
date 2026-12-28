using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 폭풍우의 번개와 천둥. 보여 주기만 하고 사람·나무에 피해는 없다.
    /// 치는 때와 자리는 섬 시드와 섬 시각으로 정해서 같이 있는 사람들이 같은 번개를 본다. 천둥은 떨어진 거리만큼 늦게 들린다.
    /// </summary>
    internal sealed class Lightning
    {
        // 섬 시각을 이만큼(초)씩 나눠, 칸마다 한 번 칠지 정한다. 두 번개 사이는 가장 가까워도 4초가 넘는다.
        private const float SlotSeconds = 14f, SlotUse = .7f, Chance = .8f;
        private const float NearRing = 850f, FarRing = 1400f, Height = 420f;
        private const float FlashSeconds = .55f, BoltSeconds = .22f;
        private const float SoundSpeed = 340f, MaxDelay = 4f, Loudness = 1f, RollSeconds = 4f;

        private readonly Transform _parent;
        private int _slot = -1;
        private float _strikeAt;
        private float _age = float.PositiveInfinity;
        private Vector3 _ground;
        private float _thunderIn = -1f, _closeness;
        private LineRenderer _bolt, _branch;
        private Material _material;
        private AudioSource _sound;
        private AudioLowPassFilter _muffle;
        private AudioClip _boom, _rumble;

        public Lightning(Transform parent) => _parent = parent;

        /// <summary>지금 번쩍임 밝기(0~1).</summary>
        public float Flash { get; private set; }

        /// <summary>천둥이 울리는 정도(1 → 0). 그동안 비·바람 소리를 줄여 천둥이 묻히지 않게 한다.</summary>
        public float Rolling { get; private set; }

        public void Tick(bool storm, Camera view)
        {
            if (storm) Schedule(view);
            else _slot = -1;

            _age += Time.deltaTime;
            Flash = FlashAt(_age);
            Rolling = Mathf.Max(0f, Rolling - Time.deltaTime / RollSeconds);
            DrawBolt(view);
            if (_thunderIn >= 0f)
            {
                _thunderIn -= Time.deltaTime;
                if (_thunderIn < 0f) Thunder();
            }
        }

        private void Schedule(Camera view)
        {
            float now = WorldClock.Time;
            int slot = Mathf.FloorToInt(now / SlotSeconds);
            if (slot != _slot)
            {
                _slot = slot;
                _strikeAt = WorldWeather.Roll(slot * 4) < Chance ? (slot + WorldWeather.Roll(slot * 4 + 1) * SlotUse) * SlotSeconds : float.PositiveInfinity;
                // 칸 중간에 폭풍우가 시작됐거나 막 들어왔으면 이미 지난 번개는 건너뛴다.
                if (now - _strikeAt > 1f) _strikeAt = float.PositiveInfinity;
            }
            if (now < _strikeAt) return;
            _strikeAt = float.PositiveInfinity;
            // 시간을 빨리 돌려도(에디터 F10) 눈부시게 연달아 번쩍이지 않게.
            if (_age < 3f) return;
            Strike(slot, view);
        }

        // 섬 바깥 바다에 떨어뜨린다. 가까이 떨어지면 맞을 것처럼 보이는데 피해 규칙은 없다.
        private void Strike(int slot, Camera view)
        {
            float around = WorldWeather.Roll(slot * 4 + 2) * Mathf.PI * 2f, far = Mathf.Lerp(NearRing, FarRing, WorldWeather.Roll(slot * 4 + 3));
            _ground = new Vector3(Mathf.Cos(around) * far, 0f, Mathf.Sin(around) * far);
            _age = 0f;
            float distance = view != null ? Vector3.Distance(view.transform.position, _ground) : far;
            _thunderIn = Mathf.Min(MaxDelay, distance / SoundSpeed);
            _closeness = 1f - Mathf.InverseLerp(200f, 2000f, distance);
            if (view == null) return;
            if (_bolt == null)
            {
                _material = new Material(Shader.Find("Sprites/Default")) { name = "Lightning", hideFlags = HideFlags.DontSave, renderQueue = 2502 };
                _bolt = MakeLine("Lightning");
                _branch = MakeLine("LightningBranch");
            }
            Shape(slot);
        }

        // 짧게 번쩍, 잠깐 어두웠다가 한 번 더 밝고 천천히 꺼진다. 눈이 아프지 않게 두 번까지만.
        private static float FlashAt(float age)
        {
            if (age >= FlashSeconds) return 0f;
            float first = Mathf.Clamp01(1f - age / .09f) * .7f;
            float second = age < .16f ? 0f : Mathf.Clamp01((age - .16f) / .03f) * Mathf.Pow(1f - Mathf.InverseLerp(.19f, FlashSeconds, age), 2f);
            return Mathf.Max(first, second);
        }

        private void Shape(int slot)
        {
            var random = new System.Random(unchecked(slot * 7919 + WorldClock.Day));
            float Off(float size) => ((float)random.NextDouble() * 2f - 1f) * size;
            const int Count = 16;
            var points = new Vector3[Count];
            var at = new Vector3(Off(90f), Height, Off(90f));
            for (int i = 0; i < Count; i++)
            {
                float t = i / (Count - 1f);
                points[i] = new Vector3(at.x * (1f - t), Height * (1f - t), at.z * (1f - t));
                if (i > 0 && i < Count - 1) points[i] += new Vector3(Off(22f), Off(9f), Off(22f));
            }
            _bolt.positionCount = Count;
            _bolt.SetPositions(points);

            int from = random.Next(4, 9);
            var side = new Vector3(Off(1f), 0f, Off(1f)).normalized;
            const int Twigs = 6;
            _branch.positionCount = Twigs;
            for (int i = 0; i < Twigs; i++)
                _branch.SetPosition(i, points[from] + side * (24f * i) + new Vector3(Off(6f), -20f * i, Off(6f)) * Mathf.Min(1, i));
        }

        private void DrawBolt(Camera view)
        {
            if (_bolt == null) return;
            bool show = _age < BoltSeconds && view != null && !WorldWeather.Submerged;
            _bolt.enabled = _branch.enabled = show;
            if (!show) return;
            // 카메라가 그리는 거리보다 멀면, 같은 방향·같은 크기로 보이게 앞으로 당겨 그린다.
            var eye = view.transform.position;
            float scale = Mathf.Min(1f, view.farClipPlane * .8f / Mathf.Max(1f, Vector3.Distance(eye, _ground + Vector3.up * Height)));
            var color = new Color(.86f, .91f, 1f, Mathf.Clamp01(1.4f - _age / BoltSeconds));
            Place(_bolt, eye, scale, 5f, color);
            Place(_branch, eye, scale, 2.6f, color);
        }

        private void Place(LineRenderer line, Vector3 eye, float scale, float width, Color color)
        {
            line.transform.position = eye + (_ground - eye) * scale;
            line.transform.localScale = Vector3.one * scale;
            line.widthMultiplier = width * scale;
            line.startColor = line.endColor = color;
        }

        private LineRenderer MakeLine(string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_parent, false);
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.numCornerVertices = 1;
            WeatherSky.Plain(line, _material);
            return line;
        }

        private void Thunder()
        {
            Rolling = 1f;
            if (_sound == null)
            {
                _boom = WeatherSounds.Boom();
                _rumble = WeatherSounds.Rumble();
                _sound = WeatherSounds.Source("Thunder", _parent, out _muffle);
            }
            bool roof = WorldWeather.UnderRoof, water = WorldWeather.Submerged;
            _muffle.cutoffFrequency = water ? 400f : roof ? 2500f : 11000f;
            _sound.pitch = Random.Range(.85f, 1.05f);
            float volume = GameSettings.AmbientScale * Loudness * (water ? .3f : roof ? .85f : 1f);
            // 멀수록 쾅쾅이 조금 작아진다. 멀어도 우르르는 크게 들린다.
            _sound.PlayOneShot(_boom, volume * Mathf.Lerp(.7f, 1f, _closeness));
            _sound.PlayOneShot(_rumble, volume * Mathf.Lerp(.85f, 1f, _closeness));
        }

        public void Stop()
        {
            _slot = -1;
            _age = float.PositiveInfinity;
            _thunderIn = -1f;
            Flash = 0f;
            Rolling = 0f;
            if (_bolt != null) _bolt.enabled = _branch.enabled = false;
        }

        public void Dispose()
        {
            foreach (var made in new Object[] { _material, _boom, _rumble })
                if (made != null) Object.Destroy(made);
        }
    }
}
