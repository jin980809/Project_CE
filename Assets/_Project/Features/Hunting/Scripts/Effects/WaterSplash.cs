using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>큰 몸이 수면을 뚫고 나오거나 떨어질 때의 물보라(상어가 뗏목 옆에서 솟구칠 때): 물방울이 솟았다 떨어지고 거품이 퍼진다.</summary>
    sealed class WaterSplash : System.IDisposable
    {
        // 한 번에 튀는 물방울·거품 수, 돌려 쓰는 판 수(솟을 때와 떨어질 때가 겹칠 만큼).
        const int Drops = 18, Foam = 7, Count = (Drops + Foam) * 2;
        const float Gravity = 9.8f;
        // 바다(순서 3000)가 깊이를 써서, 물보다 나중에 그려야 물에 덮이지 않는다.
        const int AfterWater = 3100;
        static readonly Color DropColor = new Color(.88f, .96f, 1, .85f), FoamColor = new Color(.95f, .99f, 1, .6f);

        struct Puff
        {
            public Renderer renderer;
            public Vector3 at, drift;
            public float age, life, from, to, turn, fall;
            public Color color;
        }

        readonly Puff[] puffs = new Puff[Count];
        readonly Transform root;
        SoftPuff look;
        int next, alive;

        public WaterSplash(Transform parent)
        {
            root = new GameObject("Water splash").transform;
            root.SetParent(parent, false);
        }

        /// <summary>at: 수면 위 자리. strength는 크기(1이 보통).</summary>
        public void Play(Vector3 at, float strength)
        {
            for (int i = 0; i < Drops; i++)
            {
                var side = Random.insideUnitCircle;
                var drift = new Vector3(side.x * 2.2f, Random.Range(2f, 5f), side.y * 2.2f) * Mathf.Sqrt(strength);
                Emit(at + new Vector3(side.x, 0, side.y) * (.5f * strength), drift, Gravity, Random.Range(.6f, 1f), .16f * strength, .42f * strength, DropColor);
            }
            for (int i = 0; i < Foam; i++)
            {
                var side = Random.insideUnitCircle;
                Emit(at + new Vector3(side.x * .5f, .1f, side.y * .5f), new Vector3(side.x, 0, side.y) * (1.4f * strength), 0,
                    Random.Range(.8f, 1.3f), .5f * strength, 1.5f * strength, FoamColor);
            }
        }

        void Emit(Vector3 at, Vector3 drift, float fall, float life, float from, float to, Color color)
        {
            look ??= new SoftPuff("Water splash", AfterWater);
            ref var p = ref puffs[next];
            next = (next + 1) % Count;
            if (p.renderer == null) p.renderer = look.Create(root);
            if (!p.renderer.gameObject.activeSelf) alive++;
            p.at = at;
            p.drift = drift;
            p.fall = fall;
            p.age = 0;
            p.life = life;
            p.from = from;
            p.to = to;
            p.turn = Random.Range(0f, 360f);
            p.color = color;
            p.renderer.gameObject.SetActive(true);
        }

        public void Tick(float dt, Quaternion facing)
        {
            if (alive == 0) return;
            for (int i = 0; i < Count; i++)
            {
                ref var p = ref puffs[i];
                if (p.renderer == null || !p.renderer.gameObject.activeSelf) continue;
                p.age += dt;
                float t = p.age / p.life;
                if (t >= 1)
                {
                    p.renderer.gameObject.SetActive(false);
                    alive--;
                    continue;
                }
                p.drift.y -= p.fall * dt;
                p.at += p.drift * dt;
                p.renderer.transform.SetPositionAndRotation(p.at, facing * Quaternion.Euler(0, 0, p.turn));
                p.renderer.transform.localScale = Vector3.one * Mathf.Lerp(p.from, p.to, Mathf.Sqrt(t));
                var color = p.color;
                color.a *= 1 - t * t;
                look.Tint(p.renderer, color);
            }
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            look?.Dispose();
        }
    }
}
