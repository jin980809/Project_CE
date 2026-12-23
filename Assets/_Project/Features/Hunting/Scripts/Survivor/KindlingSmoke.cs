using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 나무를 비빌 때 홈에서 피어오르는 연기(12-23 사용자). 처음에는 가늘게 나다가 비빌수록 짙어진다.
    /// 부드러운 원 무늬 판 몇 장을 돌려 쓰고 늘 카메라를 보게 한다.
    /// </summary>
    sealed class KindlingSmoke : System.IDisposable
    {
        // 한 번에 보이는 연기 덩이 수, 덩이 하나가 사라지기까지(초).
        const int Count = 16;
        const float Life = 1.4f;
        // 비비기 시작하고 이만큼(초) 뒤부터 나고, 이만큼 비비면 가장 짙다.
        const float StartAfter = .4f, FullAfter = 2.2f;
        // 초당 덩이 수(처음, 가장 짙을 때), 오르는 빠르기(m/s), 크기(m, 날 때, 사라질 때), 짙기(처음, 가장 짙을 때).
        const float RateMin = 4f, RateMax = 10f, Rise = .38f, SizeFrom = .05f, SizeTo = .30f, AlphaMin = .18f, AlphaMax = .42f;
        static readonly Color Gray = new Color(.80f, .79f, .77f);

        struct Puff
        {
            public Transform quad;
            public Renderer renderer;
            public Vector3 at, drift;
            public float age, turn, alpha;
        }

        readonly Puff[] puffs = new Puff[Count];
        readonly Transform root;
        // 처음 불을 피울 때 한 번만 만든다.
        SoftPuff look;
        float wait;
        int next, alive;

        public KindlingSmoke(Transform body)
        {
            root = new GameObject("Kindling smoke").transform;
            root.SetParent(body, false);
        }

        public void Tick(float dt, Vector3 from, bool rubbing, float rubbed)
        {
            if (rubbing && rubbed > StartAfter)
            {
                float strength = Mathf.Clamp01((rubbed - StartAfter) / (FullAfter - StartAfter));
                wait -= dt;
                if (wait <= 0)
                {
                    wait = 1f / Mathf.Lerp(RateMin, RateMax, strength);
                    Emit(from, Mathf.Lerp(AlphaMin, AlphaMax, strength));
                }
            }
            if (alive == 0) return;
            var camera = Camera.main;
            var facing = camera != null ? camera.transform.rotation : Quaternion.identity;
            for (int i = 0; i < Count; i++)
            {
                ref var p = ref puffs[i];
                if (p.quad == null || !p.quad.gameObject.activeSelf) continue;
                p.age += dt;
                float t = p.age / Life;
                if (t >= 1)
                {
                    p.quad.gameObject.SetActive(false);
                    alive--;
                    continue;
                }
                p.at += p.drift * dt;
                p.quad.SetPositionAndRotation(p.at, facing * Quaternion.Euler(0, 0, p.turn + p.age * 25));
                // 판은 몸의 자식이라 몸 크기를 나눠 실제 크기(m)를 맞춘다.
                p.quad.localScale = Vector3.one * (Mathf.Lerp(SizeFrom, SizeTo, Mathf.Sqrt(t)) / Mathf.Max(.01f, root.lossyScale.x));
                // 금방 나타났다가 서서히 흩어진다.
                float alpha = p.alpha * Mathf.Clamp01(t / .12f) * (1 - t);
                look.Tint(p.renderer, new Color(Gray.r, Gray.g, Gray.b, alpha));
            }
        }

        void Emit(Vector3 from, float alpha)
        {
            look ??= new SoftPuff("Kindling smoke");
            ref var p = ref puffs[next];
            next = (next + 1) % Count;
            if (p.quad == null)
            {
                p.renderer = look.Create(root);
                p.quad = p.renderer.transform;
            }
            if (!p.quad.gameObject.activeSelf) alive++;
            var aside = Random.insideUnitCircle;
            p.at = from + new Vector3(aside.x, 0, aside.y) * .02f;
            p.drift = new Vector3(aside.x * .07f, Rise * Random.Range(.8f, 1.2f), aside.y * .07f);
            p.age = 0;
            p.turn = Random.Range(0f, 360f);
            p.alpha = alpha;
            p.quad.gameObject.SetActive(true);
        }

        public void Dispose()
        {
            if (root) Object.Destroy(root.gameObject);
            look?.Dispose();
        }
    }
}
