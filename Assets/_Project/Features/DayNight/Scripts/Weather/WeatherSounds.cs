using UnityEngine;

namespace ProjectCE.Features.DayNight
{
    /// <summary>빗소리·바람·천둥. 소리 파일이 아직 없어서 잡음을 깎아 만든다. 파일이 생기면 여기만 바꾸면 된다.</summary>
    internal static class WeatherSounds
    {
        private const int Rate = 22050;

        public static AudioSource Source(string name, Transform parent, out AudioLowPassFilter muffle, AudioClip loop = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.loop = loop != null;
            source.clip = loop;
            if (loop != null) source.volume = 0f;
            muffle = go.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = 9000f;
            return source;
        }

        // 부드럽게 깎은 잡음 위에 가까운 방울 소리를 드문드문 얹는다.
        public static AudioClip Rain()
        {
            var random = new System.Random(11);
            float soft = 0f, low = 0f, drop = 0f;
            return Loop("Rain", 5, _ =>
            {
                float noise = Noise(random);
                soft += (noise - soft) * .45f;
                low += (noise - low) * .04f;
                if (random.NextDouble() < .0025) drop = .3f + .5f * (float)random.NextDouble();
                drop *= .988f;
                return soft * .5f + low * .9f + noise * drop * .35f;
            });
        }

        // 낮게 깎은 잡음이 천천히 커졌다 작아지고, 그에 맞춰 높은 휘파람 소리가 조금 섞인다.
        public static AudioClip Wind()
        {
            var random = new System.Random(23);
            float low = 0f, lower = 0f, band = 0f, under = 0f;
            return Loop("Wind", 8, t =>
            {
                float noise = Noise(random);
                // 8초에 딱 떨어지는 주기라 이어 붙인 자리에서 크기가 튀지 않는다.
                float swell = .62f + .24f * Mathf.Sin(t * Mathf.PI * .5f) + .14f * Mathf.Sin(t * Mathf.PI * 1.25f + 1f);
                low += (noise - low) * .05f;
                lower += (low - lower) * .05f;
                float tune = .08f + .1f * swell;
                under += tune * band;
                band += tune * (noise - under - band * .25f);
                return (lower * 5.5f + low * 1.1f + band * .22f * swell) * swell;
            });
        }

        // 가까운 천둥의 '쾅쾅': 낮고 묵직한 폭발이 우르르 소리(Rumble)가 부풀어 오른 뒤에 연달아 터진다.
        // 높은 잡음이 섞이면 나무 쪼개지는 소리가 되고, 너무 낮으면 작은 스피커에서 안 들린다. 그래서 100~700Hz를 크게 낸다.
        public static AudioClip Boom()
        {
            var random = new System.Random(31);
            float[] at = { .5f, .82f, 1.45f }, loud = { 1f, .85f, .55f };
            float low = 0f, lower = 0f;
            return Once("ThunderBoom", 4f, t =>
            {
                low += (Noise(random) - low) * .2f;
                lower += (low - lower) * .2f;
                float burst = 0f, punch = 0f;
                for (int i = 0; i < at.Length; i++)
                {
                    float since = t - at[i];
                    if (since < 0f) continue;
                    float hit = loud[i] * Mathf.Clamp01(since / .025f);
                    burst += hit * Mathf.Exp(-since * 1.9f);
                    // 터지는 순간의 "쿵": 150Hz에서 65Hz로 떨어지는 울림.
                    punch += hit * Mathf.Exp(-since * 4.5f) * Mathf.Sin(2f * Mathf.PI * (65f * since + 85f / 9f * (1f - Mathf.Exp(-since * 9f))));
                }
                return Soft(lower * burst * 16f + punch * 3f);
            });
        }

        // 우르르: 낮은 잡음이 불규칙하게 넘실거리며 커졌다가 길게 사라진다. 먼 천둥은 이 소리만 난다.
        public static AudioClip Rumble()
        {
            var random = new System.Random(47);
            float low = 0f, lower = 0f, swell = .5f, aim = .5f, next = 0f;
            return Once("ThunderRumble", 7f, t =>
            {
                low += (Noise(random) - low) * .15f;
                lower += (low - lower) * .15f;
                // 0.1초 안팎마다 크기를 새로 골라 구르는 느낌을 낸다.
                if (t >= next)
                {
                    next = t + .07f + .11f * (float)random.NextDouble();
                    aim = .35f + .65f * (float)random.NextDouble();
                }
                swell += (aim - swell) * .0012f;
                return Soft(lower * 24f * swell * Mathf.Clamp01(t / .35f) * Mathf.Exp(-t * .4f));
            });
        }

        // 큰 소리를 뚝 자르지 않고 둥글게 누른다. 세게 넣을수록 전체가 고르게 커진다.
        private static float Soft(float x) => 1.1f * x / (1f + Mathf.Abs(x));

        private static float Noise(System.Random random) => (float)random.NextDouble() * 2f - 1f;

        private static AudioClip Loop(string name, int seconds, System.Func<float, float> sound)
        {
            int count = Rate * seconds, seam = Rate / 2;
            var raw = new float[count + seam];
            for (int i = 0; i < raw.Length; i++) raw[i] = sound(i / (float)Rate);
            // 끝과 처음을 겹쳐 이어 붙인 자리가 들리지 않게 한다.
            for (int i = 0; i < seam; i++)
            {
                float mix = i / (float)seam;
                raw[i] = raw[i] * Mathf.Sqrt(mix) + raw[count + i] * Mathf.Sqrt(1f - mix);
            }
            System.Array.Resize(ref raw, count);
            return Clip(name, raw);
        }

        private static AudioClip Once(string name, float seconds, System.Func<float, float> sound)
        {
            var samples = new float[(int)(Rate * seconds)];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                samples[i] = sound(t) * Mathf.Min(1f, (seconds - t) / .2f);
            }
            return Clip(name, samples);
        }

        private static AudioClip Clip(string name, float[] samples)
        {
            for (int i = 0; i < samples.Length; i++) samples[i] = Mathf.Clamp(samples[i], -1f, 1f);
            var clip = AudioClip.Create(name, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
