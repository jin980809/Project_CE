using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>근접 무기가 짐승을 맞힌 자리의 짧은 효과(12-23 사용자): 하얗게 번쩍하고 먼지 몇 덩이가 때린 쪽으로 튄다.</summary>
    sealed class HitBurst : System.IDisposable
    {
        // 한 번에 튀는 먼지 수, 돌려 쓰는 판 수(번쩍임 포함, 연속으로 두 번 맞힐 만큼).
        const int Dust = 7, Count = (Dust + 1) * 2;
        const float DustLife = .38f, FlashLife = .1f;
        static readonly Color DustColor = new Color(.78f, .72f, .62f, .55f), FlashColor = new Color(1, 1, 1, .75f);

        struct Puff
        {
            public Renderer renderer;
            public Vector3 at, drift;
            public float age, life, from, to, turn;
            public Color color;
        }

        readonly Puff[] puffs = new Puff[Count];
        readonly Transform root;
        SoftPuff look;
        int next, alive;

        public HitBurst(Transform body)
        {
            root = new GameObject("Hit burst").transform;
            root.SetParent(body, false);
        }

        /// <summary>at에서 way(때린 방향)로 터뜨린다. strength는 무기 세기(1이 보통).</summary>
        public void Play(Vector3 at, Vector3 way, float strength)
        {
            Emit(at, Vector3.zero, FlashLife, .12f, .5f * strength, FlashColor);
            for (int i = 0; i < Dust; i++)
                Emit(at + Random.insideUnitSphere * .05f, (way.normalized * .8f + Random.insideUnitSphere + Vector3.up * .5f) * (1.5f * strength),
                    DustLife * Random.Range(.7f, 1.1f), .06f, .2f * strength, DustColor);
        }

        void Emit(Vector3 at, Vector3 drift, float life, float from, float to, Color color)
        {
            look ??= new SoftPuff("Hit burst");
            ref var p = ref puffs[next];
            next = (next + 1) % Count;
            if (p.renderer == null) p.renderer = look.Create(root);
            if (!p.renderer.gameObject.activeSelf) alive++;
            p.at = at;
            p.drift = drift;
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
                // 확 튀었다가 공기에 막혀 멈춘다.
                p.drift *= Mathf.Exp(-6 * dt);
                p.at += p.drift * dt;
                p.renderer.transform.SetPositionAndRotation(p.at, facing * Quaternion.Euler(0, 0, p.turn));
                // 판은 몸의 자식이라 몸 크기를 나눠 실제 크기(m)를 맞춘다.
                p.renderer.transform.localScale = Vector3.one * (Mathf.Lerp(p.from, p.to, Mathf.Sqrt(t)) / Mathf.Max(.01f, root.lossyScale.x));
                var color = p.color;
                color.a *= 1 - t;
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
