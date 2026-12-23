using ProjectCE.Core;
using ProjectCE.Features.Inventory;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 불 피우기(나무 비비기) 소품(12-23 사용자: 빈손을 비비는 것처럼 보임): 홈 파인 장작과 나뭇가지, 비빌 때 나는 연기.
    /// 둘이 한 세트로 보이지 않게 따로 나온다: 장작은 왼손으로 땅에 내려놓고, 가지는 오른손에 들고 있다가 두 손을 모을 때 홈에 꽂는다.
    /// 비비는 동안 가지 아래 끝은 홈에, 위쪽은 두 손에 있고 손이 엇갈려 움직인 만큼 돈다. 다 비비면 다시 오른손에 든다.
    /// 내 생존자(IslandField)와 다른 사람 아바타(SurvivorGear)가 같이 쓴다. 자세가 정해진 뒤에 Tick을 부른다.
    /// </summary>
    public sealed class KindlingProps : System.IDisposable
    {
        // 두 손이 비비는 곳(몸 기준 m, 클립에서 잰 값). 장작을 처음 놓을 자리다.
        static readonly Vector3 Hands = new Vector3(-.13f, 0, .30f);
        // 장작: 반지름·길이, 깎아 낸 평평한 윗면의 높이(m). 가지: 길이·굵기, 손에 쥐는 곳(아래 끝에서 길이의 비율).
        const float LogRadius = .095f, LogLength = .62f, LogTop = .14f;
        const float StickLength = .58f, StickRadius = .013f, StickHold = .5f;
        // 홈 바닥 높이(m). 가지 끝이 윗면보다 조금 들어간다.
        const float NotchHeight = LogTop - .008f;
        // 두 주먹이 이만큼(m) 가까우면 가지를 두 손 사이에 끼운 것으로 본다.
        const float GripGap = .24f;
        // 장작을 손에서 내려놓기 시작하는 때와 땅에 닿는 때(초), 가지를 홈에 꽂는 데 걸리는 시간(초).
        const float LayFrom = .45f, LayTo = 1f, PlantSeconds = .35f;
        // 장작이 두 손 바로 아래로 맞춰지는 빠르기(m/s). 비비기 시작할 때 한 번만 맞춘다.
        const float SettleSpeed = .5f, SettleSeconds = .5f;

        readonly Transform body, log, stick;
        readonly Mesh logMesh, stickMesh;
        readonly KindlingSmoke smoke;
        Animator animator;
        Vector3 notch, logAt;
        float spin, lastSlide, settle, clock, plant, rubbed;
        bool placed, held;

        public KindlingProps(Transform body, Material paint)
        {
            this.body = body;
            log = Part("Kindling log", logMesh = LogMesh(), paint);
            stick = Part("Kindling stick", stickMesh = StickMesh(), paint);
            smoke = new KindlingSmoke(body);
        }

        // 가로로 누운 통나무. 위를 평평하게 깎아 속살이 보이고, 가운데에 그을린 홈과 앞쪽으로 재가 떨어지는 골이 있다. 원점은 땅 위.
        static Mesh LogMesh()
        {
            var bark = new Color(.30f, .20f, .13f);
            var wood = new Color(.76f, .60f, .39f);
            var ring = new Color(.60f, .44f, .27f);
            var burnt = new Color(.09f, .07f, .06f);
            var m = new TreeCritters.Sculpt();
            const int sides = 14;
            float half = LogLength * .5f, middle = LogRadius * .9f;
            Vector3 Rim(int i, float x, float scale)
            {
                float a = 2 * Mathf.PI * i / sides;
                float y = Mathf.Min(middle + Mathf.Sin(a) * LogRadius, LogTop);
                return new Vector3(x, middle + (y - middle) * scale, Mathf.Cos(a) * LogRadius * scale);
            }
            var inside = new Vector3(0, middle, 0);
            for (int i = 0; i < sides; i++)
            {
                Vector3 a = Rim(i, -half, 1), b = Rim(i + 1, -half, 1), c = Rim(i, half, 1), d = Rim(i + 1, half, 1);
                bool top = a.y > LogTop - .001f && b.y > LogTop - .001f;
                m.Tri(a, b, d, top ? wood : bark, inside);
                m.Tri(a, d, c, top ? wood : bark, inside);
                // 양 끝: 속살과 나이테.
                for (int end = -1; end <= 1; end += 2)
                {
                    Vector3 o = Rim(i, half * end, 1), p = Rim(i + 1, half * end, 1), q = Rim(i, half * end, .5f), r = Rim(i + 1, half * end, .5f);
                    m.Tri(o, p, r, wood, inside);
                    m.Tri(o, r, q, wood, inside);
                    m.Tri(q, r, new Vector3(half * end, middle, 0), ring, inside);
                }
            }
            m.Blob(new Vector3(0, LogTop - .001f, 0), new Vector3(.034f, .004f, .034f), burnt, 10, 3);
            m.Blob(new Vector3(0, LogTop - .002f, .045f), new Vector3(.013f, .005f, .042f), burnt, 6, 3);
            return m.Build("Kindling log");
        }

        // 곧은 가지. 아래 끝이 원점, +y로 선다. 장작과 다른 나무로 보이게 색을 밝게 하고, 도는 것이 보이게 잔가지 자국을 둔다.
        static Mesh StickMesh()
        {
            var bark = new Color(.58f, .43f, .27f);
            var cut = new Color(.86f, .73f, .52f);
            var burnt = new Color(.10f, .08f, .07f);
            var m = new TreeCritters.Sculpt();
            m.Blob(new Vector3(0, StickLength * .5f, 0), new Vector3(StickRadius, StickLength * .5f, StickRadius), bark, 6, 8);
            m.Blob(new Vector3(0, .014f, 0), new Vector3(StickRadius * .8f, .016f, StickRadius * .8f), burnt, 6, 3);
            m.Cone(new Vector3(StickRadius * .5f, StickLength * .84f, 0), new Vector3(StickRadius * 3.2f, StickLength * .92f, 0), .007f, cut, 4);
            m.Cone(new Vector3(-StickRadius * .5f, StickLength * .30f, 0), new Vector3(-StickRadius * 2.4f, StickLength * .34f, 0), .006f, cut, 4);
            return m.Build("Kindling stick");
        }

        // 생존자의 자식으로 두지 않으면 씬을 옮길 때 남으므로 자식으로 두고, 자리는 매 프레임 월드 좌표로 정한다.
        Transform Part(string name, Mesh mesh, Material paint)
        {
            var part = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer)).transform;
            part.SetParent(body, false);
            part.GetComponent<MeshFilter>().sharedMesh = mesh;
            part.GetComponent<MeshRenderer>().sharedMaterial = paint;
            part.gameObject.SetActive(false);
            return part;
        }

        public void Tick(SurvivorMotion motion)
        {
            float dt = Time.deltaTime;
            bool show = motion != null && motion.Shown == SurvivorMotion.Activity.FireStick && !motion.Cutting;
            bool rubbing = show && placed && motion.Looping && plant >= 1;
            rubbed = rubbing ? rubbed + dt : 0;
            // 그만둔 뒤에도 이미 난 연기는 마저 흩어진다.
            smoke.Tick(dt, notch, rubbing, rubbed);
            if (!show)
            {
                if (!placed) return;
                placed = held = false;
                log.gameObject.SetActive(false);
                stick.gameObject.SetActive(false);
                return;
            }
            if (animator == null) animator = body.GetComponentInChildren<Animator>();
            if (!HandGrip.TryGet(animator, false, out var left, out _) || !HandGrip.TryGet(animator, true, out var right, out var fist)) return;
            if (!placed)
            {
                placed = true;
                held = false;
                settle = clock = plant = 0;
                PlaceLog(body.TransformPoint(Hands));
                log.gameObject.SetActive(true);
                stick.gameObject.SetActive(true);
            }
            clock += dt;

            // 장작: 왼손에 들고 앉으면서 땅에 내려놓는다. 끝에 빨라져서 툭 놓인 것처럼 보인다.
            float lay = motion.Looping ? 1 : Mathf.Clamp01((clock - LayFrom) / (LayTo - LayFrom));
            log.position = Vector3.Lerp(left - Vector3.up * LogRadius, logAt, lay * lay);

            // 앉으며 손을 모으기 전과 다 비비고 손을 뗀 뒤에는 오른손에만 들고 있다.
            var middle = (left + right) * .5f;
            bool grip = lay >= 1 && (motion.Looping || (right - left).sqrMagnitude < GripGap * GripGap);
            float slide = Vector3.Dot(right - left, body.forward);
            if (grip && !held) lastSlide = slide;
            held = grip;
            plant = Mathf.MoveTowards(plant, grip ? 1 : 0, dt / PlantSeconds);

            // 서 있는 자리·몸 크기에 따라 손이 어긋나면 비비기 시작할 때 장작을 손 아래로 조금 당긴다(가지가 비스듬해지지 않게).
            if (motion.Looping && settle < SettleSeconds)
            {
                settle += dt;
                var under = new Vector3(middle.x, notch.y, middle.z);
                PlaceLog(Vector3.MoveTowards(notch, under, SettleSpeed * dt));
                log.position = logAt;
            }
            // 두 손바닥이 반대로 미끄러진 거리만큼 가지가 구른다.
            if (grip) spin = Mathf.Repeat(spin + (slide - lastSlide) * .5f / StickRadius * Mathf.Rad2Deg, 360);
            lastSlide = slide;

            var up = middle - notch;
            up = up.y > .05f ? up.normalized : Vector3.up;
            var carried = fist * Vector3.up;
            var carriedAt = right - carried * (StickLength * StickHold);
            float t = Mathf.SmoothStep(0, 1, plant);
            stick.SetPositionAndRotation(Vector3.Lerp(carriedAt, notch, t),
                Quaternion.Slerp(Quaternion.FromToRotation(Vector3.up, carried), Quaternion.FromToRotation(Vector3.up, up), t) * Quaternion.Euler(0, spin, 0));
        }

        // 장작을 at 아래 땅에 몸과 나란히 놓고 홈 자리를 기억한다.
        void PlaceLog(Vector3 at)
        {
            var from = new Vector3(at.x, body.position.y + .6f, at.z);
            int ground = 1 | (1 << WorldLayers.Ground) | (1 << WorldLayers.Obstacle);
            float y = body.position.y;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, 1.2f, ground, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(body) && Mathf.Abs(hit.point.y - body.position.y) < .35f) y = Mathf.Max(y == body.position.y ? -1e5f : y, hit.point.y);
            logAt = new Vector3(at.x, y, at.z);
            log.SetPositionAndRotation(logAt, Quaternion.Euler(0, body.eulerAngles.y, 0));
            notch = new Vector3(at.x, y + NotchHeight, at.z);
        }

        public void Dispose()
        {
            if (log) Object.Destroy(log.gameObject);
            if (stick) Object.Destroy(stick.gameObject);
            smoke.Dispose();
            Object.Destroy(logMesh);
            Object.Destroy(stickMesh);
        }
    }
}
