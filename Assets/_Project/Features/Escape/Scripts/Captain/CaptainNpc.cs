using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 비행기 옆 물가에 서 있는 기장(N01). <see cref="EscapeWorld"/>가 섬 생성의 기장 자리에 모델을 놓고 붙인다.
    /// 연료를 받으면(누가 붓든 모든 PC에서) 새 합계를, 빈손으로 말을 걸면 지금 합계를 말풍선으로 알려 준다.
    /// 애니메이션은 모델의 IDLE 그대로 두고, 말할 때 몸만 말 건 사람 쪽으로 돌린다.
    /// </summary>
    public sealed class CaptainNpc : MonoBehaviour
    {
        private const float TurnSpeed = 240f;

        public static CaptainNpc Current { get; private set; }

        private SpeechBubble _bubble;
        private float _faceYaw;
        private float _nextCarrierCheck;

        private static EscapeTuning T => EscapeTuning.Current;

        private void Awake()
        {
            Current = this;
            _faceYaw = transform.eulerAngles.y;
            _bubble = gameObject.AddComponent<SpeechBubble>();
            // 걸어서 몸을 통과하지 않게, 동물·카메라가 장애물로 보게 둔다.
            if (GetComponent<Collider>() == null)
            {
                // 모델을 생존자 키에 맞춰 키웠으므로 지금 키(세계)를 자기 크기 단위로 바꿔 넣는다.
                float scale = Mathf.Max(.0001f, transform.lossyScale.y);
                float height = 0f;
                foreach (var r in GetComponentsInChildren<Renderer>())
                    height = Mathf.Max(height, r.bounds.max.y - transform.position.y);
                if (height < .3f) height = 1.8f;
                var body = gameObject.AddComponent<CapsuleCollider>();
                body.height = height / scale;
                body.center = new Vector3(0f, body.height * .5f, 0f);
                body.radius = .3f / scale;
            }
            gameObject.layer = WorldLayers.Obstacle;
            EscapeFuel.Poured += OnPoured;
        }

        private void OnDestroy()
        {
            EscapeFuel.Poured -= OnPoured;
            if (Current == this) Current = null;
        }

        private void Update()
        {
            // 내 생존자가 섬보다 늦게 생기는 씬도 있어 아직 없으면 가끔 다시 붙인다.
            if (FuelCarrier.Local == null && Time.time >= _nextCarrierCheck)
            {
                _nextCarrierCheck = Time.time + 1f;
                EscapeWorld.AttachCarrier();
            }
            float yaw = Mathf.MoveTowardsAngle(transform.eulerAngles.y, _faceYaw, TurnSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public bool InRange(Vector3 position)
        {
            var d = position - transform.position;
            float dy = d.y;
            d.y = 0f;
            float range = T.CaptainRange;
            return d.sqrMagnitude <= range * range && Mathf.Abs(dy) < 2f;
        }

        public void FaceTowards(Vector3 position)
        {
            var d = position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > .01f) _faceYaw = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        /// <summary>빈손으로 말을 걸었을 때: 지금 얼마나 찼는지.</summary>
        public void SayStatus()
        {
            float liters = EscapeFuel.Liters;
            string line = EscapeFuel.Ready ? T.StatusReadyLine : liters <= 0f ? T.StatusEmptyLine : T.StatusLine;
            Say(T.Format(line, 0f, liters));
        }

        public void SayFull() => Say(T.Format(T.FullLine, 0f, EscapeFuel.Liters));

        private void OnPoured(float added, float liters, int slot)
        {
            Say(T.Format(EscapeFuel.Ready ? T.PourReadyLine : T.PourLine, added, liters));
        }

        private void Say(string text) => _bubble.Show(text, T.BubbleSeconds, T.BubbleDistance);
    }
}
