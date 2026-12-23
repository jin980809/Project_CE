using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 맞은 몸을 잠깐 밝게 깜빡이게 한다(짐승은 흰색, 생존자는 붉은색).
    // 원래 재질은 그대로 두고, 깜빡이는 동안만 스킨 메시 렌더러의 재질 목록 끝에 HitFlash 셰이더 재질을 붙였다가 뗀다.
    // 재질이 더 붙으면 Unity는 마지막 서브메시를 한 번 더 그린다. 지금 모델은 모두 서브메시가 하나라 몸 전체가 깜빡인다.
    public sealed class HitFlash : System.IDisposable
    {
        const string ShaderResource = "Hunting/Shaders/HitFlash";
        static readonly int ColorId = Shader.PropertyToID("_FlashColor");

        // 불투명 물체로 치는 마지막 순서.
        const int OpaqueQueue = 2500;

        readonly SkinnedMeshRenderer[] skins;
        readonly Material[][] plain, lit;
        readonly Material material;
        readonly Color color;
        float time, length;
        int blinks;
        bool shown;

        /// <summary>underwater: 바닷물 아래에서도 보여야 하는 몸(상어). 바다는 불투명 물체만 찍은 화면을 비춰 보이므로, 깜빡임도 불투명 순서에 그려야 물에 가려지지 않는다.</summary>
        public HitFlash(GameObject root, Color color, bool underwater = false)
        {
            this.color = color;
            skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            material = new Material(Resources.Load<Shader>(ShaderResource)) { name = "HitFlash" };
            if (underwater) material.renderQueue = OpaqueQueue;
            plain = new Material[skins.Length][];
            lit = new Material[skins.Length][];
            for (int i = 0; i < skins.Length; i++)
            {
                plain[i] = skins[i].sharedMaterials;
                lit[i] = new Material[plain[i].Length + 1];
                plain[i].CopyTo(lit[i], 0);
                lit[i][plain[i].Length] = material;
            }
        }

        public bool Flashing => time > 0;

        // seconds 동안 blinks번 깜빡인다. 깜빡이는 중에 또 맞으면 처음부터 다시.
        public void Trigger(float seconds = .25f, int blinks = 1)
        {
            length = time = Mathf.Max(.01f, seconds);
            this.blinks = Mathf.Max(1, blinks);
            Show(true);
        }

        public void Tick(float dt)
        {
            if (time <= 0) return;
            time -= dt;
            if (time <= 0)
            {
                Show(false);
                return;
            }
            // 각 깜빡임은 바로 밝아졌다가 사그라진다. 뒤로 갈수록 약하게.
            float t = 1 - time / length;
            float blink = Mathf.Repeat(t * blinks, 1);
            float strength = (1 - blink) * (1 - blink) * Mathf.Lerp(1, .5f, t);
            var c = color;
            c.a *= strength;
            material.SetColor(ColorId, c);
        }

        void Show(bool on)
        {
            if (on) material.SetColor(ColorId, color);
            if (shown == on) return;
            shown = on;
            for (int i = 0; i < skins.Length; i++)
                if (skins[i]) skins[i].sharedMaterials = on ? lit[i] : plain[i];
        }

        public void Dispose()
        {
            Show(false);
            if (material) Object.Destroy(material);
        }
    }
}
