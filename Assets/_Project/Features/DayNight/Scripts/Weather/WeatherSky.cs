using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.DayNight
{
    /// <summary>
    /// 날씨가 보이고 들리게 한다: 흐린 하늘·안개·어두워진 햇빛, 빗줄기, 비·바람 소리. 나무 흔들기는 StormWind, 번개는 Lightning이 맡는다. 규칙(체온·젖음)은 생존 쪽이 WorldWeather를 직접 읽는다.
    /// DayNightCycle이 붙인다. 아트·소리 파일이 아직 없어서 모두 코드로 만든다.
    /// </summary>
    public sealed class WeatherSky : MonoBehaviour
    {
        // 날씨가 바뀔 때 하늘이 한 번에 튀지 않게 이만큼(초)에 걸쳐 바뀐다.
        private const float ChangeSeconds = 12f;
        private const float RainPerSecond = 900f, StormScale = 1.8f;
        private const float RainArea = 34f, RainAbove = 8f, RainSpeed = 21f, RainAhead = 9f;
        private const float RainLoudness = .3f, WindLoudness = .5f;
        // 비 오는 날의 바람 세기(폭풍우 = 1).
        private const float RainWind = .18f;
        // 폭풍우 때 비가 눕는 각도(도)와 바람이 부는 방향.
        private const float StormSlant = 26f, WindYaw = 65f;
        private static readonly Color CloudyDay = new Color(.62f, .66f, .7f);
        private static readonly Color RainyDay = new Color(.42f, .46f, .51f);
        private static readonly Color StormyDay = new Color(.25f, .28f, .33f);
        private static readonly Color FlashColor = new Color(.8f, .87f, 1f);

        private float _cloud, _rain, _storm, _windy;
        private bool _started;
        private Camera _camera;
        private Transform _dome;
        private Material _domeMaterial, _rainMaterial;
        private Mesh _domeMesh;
        private ParticleSystem _drops;
        private AudioSource _rainSound, _windSound;
        private AudioLowPassFilter _rainMuffle, _windMuffle;
        private AudioClip _rainClip, _windClip;
        private StormWind _wind;
        private Lightning _lightning;
        private Kept<Color> _fogColor, _ambient;
        private Kept<float> _fogDensity;

        /// <summary>햇빛·달빛에 곱하는 밝기. DayNightCycle이 읽는다.</summary>
        public float LightScale => Mathf.Lerp(1f, .45f, _cloud) * Mathf.Lerp(1f, .75f, _rain) + _lightning.Flash * 1.6f;

        /// <summary>그림자 진하기에 곱한다. 흐리면 그림자가 옅다.</summary>
        public float ShadowScale => Mathf.Lerp(1f, .3f, _cloud);

        private void Awake()
        {
            _wind = new StormWind();
            _lightning = new Lightning(transform);
        }

        private void LateUpdate()
        {
            var today = WorldWeather.Today;
            float cloud = today == WeatherKind.Clear ? 0f : 1f;
            float rain = today == WeatherKind.Storm ? 1f : today == WeatherKind.Rain ? .6f : 0f;
            // 섬에 막 들어왔거나 자고 일어난 아침에는 바뀌는 모습 없이 바로 그날 하늘이다.
            float step = _started && NightSleep.Dark < .9f ? Time.deltaTime / ChangeSeconds : 1f;
            _started = true;
            _cloud = Mathf.MoveTowards(_cloud, cloud, step);
            _rain = Mathf.MoveTowards(_rain, rain, step);
            _storm = Mathf.MoveTowards(_storm, today == WeatherKind.Storm ? 1f : 0f, step);
            _windy = Mathf.MoveTowards(_windy, today == WeatherKind.Storm ? 1f : today == WeatherKind.Rain ? RainWind : 0f, step);

            if (_camera == null || !_camera.isActiveAndEnabled) _camera = Camera.main;
            _wind.Tick(_windy);
            // 하늘이 충분히 어두워진 뒤부터 친다.
            _lightning.Tick(_storm > .6f, _camera);
            TintAir();
            if (_camera != null)
            {
                MoveDome();
                MoveRain();
            }
            PlaySound();
        }

        private Color SkyColor()
        {
            // 밤에는 낮밤이 정한 안개 색만큼 어둡게.
            return Color.Lerp(Color.Lerp(CloudyDay, RainyDay, _rain), StormyDay, _storm) * Mathf.Lerp(1f, .16f, WorldClock.Darkness);
        }

        private void TintAir()
        {
            var fog = _fogColor.Original(RenderSettings.fogColor);
            var gray = SkyColor();
            gray.a = fog.a;
            float flash = _lightning.Flash;
            RenderSettings.fogColor = Color.Lerp(Color.Lerp(fog, gray, _cloud * .9f), FlashColor, flash * .4f);
            _fogColor.Written(RenderSettings.fogColor);

            RenderSettings.fogDensity = _fogDensity.Original(RenderSettings.fogDensity) * (1f + _cloud * .5f + _rain * 1.8f);
            _fogDensity.Written(RenderSettings.fogDensity);

            // 밤은 이미 어두워서 낮에만 더 어둡게 한다.
            var ambient = _ambient.Original(RenderSettings.ambientLight);
            float dim = Mathf.Lerp(1f, .82f, _cloud * (1f - WorldClock.Darkness));
            RenderSettings.ambientLight = new Color(ambient.r * dim, ambient.g * dim, ambient.b * dim, ambient.a) + FlashColor * (flash * .55f);
            _ambient.Written(RenderSettings.ambientLight);
        }

        // 하늘 재질(BK/Sky)은 푸른 하늘만 그릴 수 있어, 먼 배경 앞에 구름 색 반구를 겹쳐 덮는다.
        private void MoveDome()
        {
            if (_cloud <= 0f)
            {
                if (_dome != null) _dome.gameObject.SetActive(false);
                return;
            }
            if (_dome == null) MakeDome();
            _dome.gameObject.SetActive(true);
            _dome.position = _camera.transform.position;
            _dome.localScale = Vector3.one * (_camera.farClipPlane * .9f);
            var color = Color.Lerp(SkyColor(), FlashColor, _lightning.Flash * .7f);
            color.a = _cloud * .94f;
            _domeMaterial.color = color;
        }

        private void MoveRain()
        {
            bool show = _rain > 0f && !WorldWeather.Submerged;
            if (_drops == null)
            {
                if (!show) return;
                MakeRain();
            }
            var view = _camera.transform;
            var ahead = view.forward;
            ahead.y = 0f;
            float slant = Mathf.Lerp(3f, StormSlant, _wind.Gust);
            var blow = Quaternion.Euler(0f, WindYaw, 0f);
            // 비스듬히 날아온 비가 보는 자리에 떨어지게, 그만큼 바람이 불어오는 쪽에서 뿌린다.
            var upwind = blow * Vector3.back * (Mathf.Tan(slant * Mathf.Deg2Rad) * RainAbove);
            _drops.transform.SetPositionAndRotation(view.position + Vector3.up * RainAbove + ahead.normalized * RainAhead + upwind, blow * Quaternion.Euler(-slant, 0f, 0f));
            var emission = _drops.emission;
            emission.rateOverTime = show ? RainPerSecond * StormScale * _rain : 0f;
            _drops.GetComponent<Renderer>().enabled = !WorldWeather.Submerged;
        }

        private void PlaySound()
        {
            float room = 1f - .6f * Mathf.Sqrt(_lightning.Rolling);
            Loop(ref _rainSound, ref _rainMuffle, ref _rainClip, "RainSound", _rain * RainLoudness * room);
            // 비 오는 날의 약한 바람은 소리 없이 나무만 흔든다.
            Loop(ref _windSound, ref _windMuffle, ref _windClip, "WindSound", _storm * (.35f + .65f * _wind.Gust) * WindLoudness * room);
        }

        private static void Muffled(out float volume, out float cutoff)
        {
            // 지붕 아래와 물속에서는 작고 먹먹하게.
            volume = WorldWeather.Submerged ? .25f : WorldWeather.UnderRoof ? .55f : 1f;
            cutoff = WorldWeather.Submerged ? 500f : WorldWeather.UnderRoof ? 1600f : 9000f;
        }

        private void Loop(ref AudioSource source, ref AudioLowPassFilter muffle, ref AudioClip clip, string label, float loudness)
        {
            if (loudness <= 0f)
            {
                if (source != null && source.isPlaying) source.Stop();
                return;
            }
            if (source == null)
            {
                clip = label == "RainSound" ? WeatherSounds.Rain() : WeatherSounds.Wind();
                source = WeatherSounds.Source(label, transform, out muffle, clip);
            }
            if (!source.isPlaying) source.Play();
            Muffled(out float volume, out float cutoff);
            source.volume = Mathf.MoveTowards(source.volume, loudness * volume * GameSettings.AmbientScale, Time.unscaledDeltaTime);
            muffle.cutoffFrequency = Mathf.MoveTowards(muffle.cutoffFrequency, cutoff, Time.unscaledDeltaTime * 12000f);
        }

        private void MakeDome()
        {
            const int Around = 32, Up = 10;
            var points = new Vector3[(Around + 1) * (Up + 1)];
            var colors = new Color[points.Length];
            var triangles = new int[Around * Up * 6];
            for (int y = 0, i = 0; y <= Up; y++)
                for (int x = 0; x <= Around; x++, i++)
                {
                    // 수평선 아래까지 조금 내려 바다 끝이 비지 않게.
                    float up = Mathf.Lerp(-20f, 90f, y / (float)Up) * Mathf.Deg2Rad, around = x / (float)Around * Mathf.PI * 2f;
                    points[i] = new Vector3(Mathf.Cos(up) * Mathf.Cos(around), Mathf.Sin(up), Mathf.Cos(up) * Mathf.Sin(around));
                    float shade = Mathf.Lerp(1f, .8f, Mathf.Clamp01(points[i].y));
                    colors[i] = new Color(shade, shade, shade, 1f);
                }
            for (int y = 0, t = 0; y < Up; y++)
                for (int x = 0; x < Around; x++)
                {
                    int a = y * (Around + 1) + x, b = a + Around + 1;
                    triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1;
                    triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1;
                }
            _domeMesh = new Mesh { name = "CloudDome", hideFlags = HideFlags.DontSave, vertices = points, colors = colors, triangles = triangles };
            // 하늘을 그린 다음, 물·연기 같은 다른 반투명보다는 먼저 그려야 한다.
            _domeMaterial = new Material(Shader.Find("Sprites/Default")) { name = "CloudDome", hideFlags = HideFlags.DontSave, renderQueue = 2501 };

            var go = new GameObject("CloudDome");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = _domeMesh;
            Plain(go.AddComponent<MeshRenderer>(), _domeMaterial);
            _dome = go.transform;
        }

        private void MakeRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            _drops = go.AddComponent<ParticleSystem>();
            var main = _drops.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = RainSpeed;
            // 카메라가 높은 시점(탑뷰)에서도 땅에 닿을 만큼.
            main.startLifetime = 1.6f;
            main.startSize = .022f;
            main.startColor = new Color(.78f, .85f, .92f, .4f);
            main.maxParticles = 2600;

            var shape = _drops.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            // 상자는 앞(Z)으로 뿜으므로 아래를 보게 돌린다. 바람에 기울이는 것은 MoveRain이 한다.
            shape.rotation = new Vector3(90f, 0f, 0f);
            shape.scale = new Vector3(RainArea, RainArea, 1f);

            // 지붕·땅에 닿으면 사라져서 집 안에는 비가 내리지 않는다.
            var collision = _drops.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.collidesWith = 1 | (1 << WorldLayers.Ground);
            collision.lifetimeLoss = 1f;
            collision.bounce = 0f;

            var look = go.GetComponent<ParticleSystemRenderer>();
            look.renderMode = ParticleSystemRenderMode.Stretch;
            look.velocityScale = .03f;
            look.lengthScale = 1f;
            _rainMaterial = new Material(Shader.Find("Sprites/Default")) { name = "Rain", hideFlags = HideFlags.DontSave };
            Plain(look, _rainMaterial);
            if (!_drops.isPlaying) _drops.Play();
        }

        internal static void Plain(Renderer look, Material material)
        {
            look.sharedMaterial = material;
            look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            look.receiveShadows = false;
            look.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            look.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        }

        private void OnDisable()
        {
            if (_fogColor.Restore(RenderSettings.fogColor, out var fog)) RenderSettings.fogColor = fog;
            if (_fogDensity.Restore(RenderSettings.fogDensity, out float density)) RenderSettings.fogDensity = density;
            if (_ambient.Restore(RenderSettings.ambientLight, out var ambient)) RenderSettings.ambientLight = ambient;
            _wind.Restore();
            _lightning.Stop();
            _started = false;
        }

        private void OnDestroy()
        {
            foreach (var made in new Object[] { _domeMesh, _domeMaterial, _rainMaterial, _rainClip, _windClip })
                if (made != null) Destroy(made);
            _lightning.Dispose();
        }
    }
}
