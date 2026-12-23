using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 물에 번지는 피(출혈 중인 상어). 땅의 핏자국(BloodTrail)은 바닥이 있어야 해서 바다에서는 수면에 넓게 퍼지다 흐려지는 얼룩으로 보인다.
    /// 깊은 바다는 물속의 반투명한 것을 비춰 보이지 않아서 수면 위에 눕혀 그린다.
    /// </summary>
    sealed class WaterBlood : System.IDisposable
    {
        // 돌려 쓰는 판 수: 흘리는 동안(약 4개/초 × Life)과 맞은 순간 뭉치를 합쳐 넉넉하게.
        const int Count = 48, BurstCount = 6;
        const float Life = 6f;
        // 바다 잔물결(높이 .12m)에 묻히지 않게 띄우는 높이(m)와, 바다(3000)보다 나중·물보라(3100)보다 먼저 그리는 순서.
        const float Lift = .15f;
        const int AfterWater = 3090;
        static readonly Color BloodColor = new Color(.42f, .02f, .02f, .6f);

        struct Stain
        {
            public Renderer renderer;
            public Vector3 at, drift;
            public float age, from, to, turn;
        }

        readonly Stain[] stains = new Stain[Count];
        readonly Transform root;
        SoftPuff look;
        int next, alive;

        public WaterBlood(Transform parent)
        {
            root = new GameObject("Water blood").transform;
            root.SetParent(parent, false);
        }

        /// <summary>at: 수면 자리. burst면 맞은 순간처럼 한꺼번에 퍼지고, 아니면 한 방울만 흘린다.</summary>
        public void Play(Vector3 at, bool burst)
        {
            for (int i = burst ? BurstCount : 1; i > 0; i--)
            {
                var side = Random.insideUnitCircle * (burst ? .6f : .25f);
                Emit(at + new Vector3(side.x, Lift, side.y), new Vector3(side.x, 0, side.y) * .4f, burst ? .5f : .35f, Random.Range(1.3f, 2f));
            }
        }

        void Emit(Vector3 at, Vector3 drift, float from, float to)
        {
            look ??= new SoftPuff("Water blood", AfterWater);
            ref var s = ref stains[next];
            next = (next + 1) % Count;
            if (s.renderer == null) s.renderer = look.Create(root);
            if (!s.renderer.gameObject.activeSelf) alive++;
            s.at = at;
            s.drift = drift;
            s.age = 0;
            s.from = from;
            s.to = to;
            s.turn = Random.Range(0f, 360f);
            s.renderer.gameObject.SetActive(true);
        }

        public void Tick(float dt)
        {
            if (alive == 0) return;
            for (int i = 0; i < Count; i++)
            {
                ref var s = ref stains[i];
                if (s.renderer == null || !s.renderer.gameObject.activeSelf) continue;
                s.age += dt;
                float t = s.age / Life;
                if (t >= 1)
                {
                    s.renderer.gameObject.SetActive(false);
                    alive--;
                    continue;
                }
                s.at += s.drift * dt;
                s.renderer.transform.SetPositionAndRotation(s.at, Quaternion.Euler(90, s.turn, 0));
                s.renderer.transform.localScale = Vector3.one * Mathf.Lerp(s.from, s.to, Mathf.Sqrt(t));
                var color = BloodColor;
                color.a *= Mathf.Clamp01(s.age / .15f) * (1 - t);
                look.Tint(s.renderer, color);
            }
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            look?.Dispose();
        }
    }
}
