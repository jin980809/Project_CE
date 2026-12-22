using UnityEngine;

namespace ProjectCE.Shared.UI
{
    /// <summary>
    /// 버튼 소리. 소리 파일이 아직 없어서 나무를 똑 두드리는 짧은 소리를 코드로 만들어 쓴다.
    /// 인게임(IMGUI)과 아웃게임(uGUI)이 같은 소리를 내도록 Shared에 두고, 음량은 Core 설정이 넣어 준다(Shared는 Core를 모른다).
    /// </summary>
    public static class UiSound
    {
        private const int Rate = 44100;
        private const float Seconds = .09f;
        private const float Loudness = .4f;

        private static AudioSource _source;
        private static AudioClip _click;

        /// <summary>효과음 음량 0~1. 전체 음량은 AudioListener가 따로 곱한다.</summary>
        public static float Volume { get; set; } = 1f;

        public static void Click()
        {
            if (!Application.isPlaying || Volume <= 0f) return;
            if (_source == null) Create();
            _source.PlayOneShot(_click, Volume * Loudness);
        }

        private static void Create()
        {
            // 씬이 바뀌어도(출발·나가기 버튼) 소리가 끊기지 않게 남겨 둔다.
            var go = new GameObject("UiSound") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            _source = go.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.ignoreListenerPause = true;
            if (_click == null) _click = Knock();
        }

        // 나무 두드리는 소리: 낮은 울림 둘이 금방 잦아들고, 맨 앞에 아주 짧은 잡음(부딪히는 순간)이 섞인다.
        private static AudioClip Knock()
        {
            int count = Mathf.CeilToInt(Rate * Seconds);
            var samples = new float[count];
            var random = new System.Random(7);
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float body = Mathf.Sin(2f * Mathf.PI * 520f * t) * Mathf.Exp(-t * 60f);
                float ring = Mathf.Sin(2f * Mathf.PI * 1240f * t) * Mathf.Exp(-t * 110f) * .45f;
                float tap = ((float)random.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 700f) * .35f;
                // 시작과 끝에서 툭 튀는 잡음이 나지 않게 양 끝을 눌러 준다.
                float edge = Mathf.Min(1f, t / .0008f) * Mathf.Min(1f, (Seconds - t) / .01f);
                samples[i] = (body + ring + tap) * .55f * edge;
            }
            var clip = AudioClip.Create("UiClick", count, 1, Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
