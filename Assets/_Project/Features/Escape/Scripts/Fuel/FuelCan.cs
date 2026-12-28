using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 섬 생성이 놓은 연료통 모델에 붙어 들기·내려놓기·급유 상태를 가진다(<see cref="EscapeWorld"/>가 붙임).
    /// 번호(Index)는 섬 생성이 놓은 순서라 같은 시드면 모든 PC에서 같다. 멀티는 이 번호로 맞춘다.
    /// 모델마다 원점·축이 달라서, 처음 붙을 때 렌더러 크기로 통의 위(손잡이)·아래(바닥)와 위쪽 축을 구해 둔다.
    /// </summary>
    public sealed class FuelCan : MonoBehaviour
    {
        /// <summary>섬에 있는 모든 연료통(번호 순).</summary>
        public static readonly List<FuelCan> All = new List<FuelCan>();

        public int Index { get; private set; }
        /// <summary>통이 놓인 구조물.</summary>
        public FuelSite Site { get; private set; }
        /// <summary>기믹 없이 놓인 자연배치 통(시작 해안, 해안·작은 섬).</summary>
        public bool Natural => Site == FuelSite.Start || Site == FuelSite.Trace;
        /// <summary>
        /// 탈출에 필요한 개수에 들어가는 통: 기믹 통과, 기장에게 처음 준 통(GDD 4-1). 아직 아무 통도 주지 않았으면 자연배치 통도 처음 준 통이 되므로 센다.
        /// </summary>
        public bool Counts => !Natural || EscapeFuel.FirstCan < 0 || EscapeFuel.FirstCan == Index;
        public FuelCanState State { get; private set; }
        /// <summary>들고 있는 사람의 자리 번호(들고 있지 않으면 -1).</summary>
        public int CarrierSlot { get; private set; } = -1;
        /// <summary>처음 자리에서 한 번이라도 옮겨졌는지(늦게 들어온 사람에게 보낼 것만 고르려고).</summary>
        public bool Moved { get; private set; }

        /// <summary>통 바닥 가운데(땅에 닿는 점).</summary>
        public Vector3 Bottom => transform.TransformPoint(_localBottom);

        /// <summary>실려 있는 뗏목(없으면 null).</summary>
        public IMovingDeck Deck => _deck != null && _deck is Object alive && alive != null ? _deck : null;

        private IMovingDeck _deck;
        // 멀티에서 받은 뗏목 번호. 늦게 들어와 뗏목이 아직 없으면 생길 때까지 찾는다.
        private long _deckId;
        private Vector3 _deckLocal;
        private float _deckYaw;

        private Vector3 _localTop, _localBottom;
        // 모델의 위쪽 축을 세계 위쪽으로 세우는 회전(모델 원점이 누워 있어도 똑바로 들게).
        private Quaternion _upright = Quaternion.identity;
        // 들 때 통의 넓은 면이 다리와 나란하도록(긴 쪽이 몸 앞뒤로) 돌리는 각도(도).
        private float _holdYaw;
        private Collider[] _colliders;
        // 섬 생성이 놓은 처음 자리(저장본으로 되살릴 때 옮겨지지 않은 통을 돌려놓으려고).
        private Vector3 _homePosition;
        private Quaternion _homeRotation;

        internal void Init(int index, FuelSite site)
        {
            _homePosition = transform.position;
            _homeRotation = transform.rotation;
            Index = index;
            Site = site;
            State = FuelCanState.Resting;
            CarrierSlot = -1;
            Moved = false;
            Release();
            _colliders = GetComponentsInChildren<Collider>(true);
            MeasureShape();
        }

        private void OnEnable()
        {
            if (!All.Contains(this)) All.Add(this);
        }

        private void OnDestroy() => All.Remove(this);

        /// <summary>그 뗏목에 이미 실린 통이 있는지.</summary>
        public static bool On(IMovingDeck deck)
        {
            foreach (var can in All)
                if (can != null && can.State == FuelCanState.Resting && deck != null && ReferenceEquals(can.Deck, deck)) return true;
            return false;
        }

        // 실린 뗏목을 따라간다.
        private void LateUpdate()
        {
            if (State != FuelCanState.Resting) return;
            if (_deckId != 0 && Deck == null) _deck = MovingDecks.Find(_deckId);
            var deck = Deck;
            if (deck != null) PlaceAt(deck.Deck.TransformPoint(_deckLocal), deck.Deck.eulerAngles.y + _deckYaw);
            else if (_deck != null)
            {
                // 실려 있던 뗏목이 없어졌다: 그 자리에 남는다.
                Release();
                SetColliders(true);
            }
        }

        /// <summary>발밑(수평 거리)으로 잰 거리. 돌산 위 통처럼 높이 차가 있어도 가까우면 들 수 있게 높이는 따로 본다.</summary>
        public bool Reachable(Vector3 from, float range)
        {
            var bottom = Bottom;
            var d = bottom - from;
            float dy = d.y;
            d.y = 0f;
            return d.sqrMagnitude <= range * range && Mathf.Abs(dy) < 1.5f;
        }

        // ---- 상태 바꾸기 (EscapeFuel만 부름) ----

        internal void SetCarried(int slot)
        {
            State = FuelCanState.Carried;
            CarrierSlot = slot;
            Moved = true;
            gameObject.SetActive(true);
            Release();
            SetColliders(false);
        }

        internal void SetResting(Vector3 ground, float yaw)
        {
            Rest();
            PlaceAt(ground, yaw);
            var deck = MovingDecks.Under(ground);
            if (deck != null)
            {
                _deck = deck;
                _deckLocal = deck.Deck.InverseTransformPoint(ground);
                _deckYaw = yaw - deck.Deck.eulerAngles.y;
            }
            // 뗏목 위에서는 충돌체를 끈다. 켜 두면 뗏목이 제가 실은 통에 막힌다.
            SetColliders(deck == null);
        }

        /// <summary>뗏목 위에 놓는다. local·localYaw는 뗏목 기준.</summary>
        internal void SetOnDeck(long deckId, Vector3 local, float localYaw)
        {
            Rest();
            _deckId = deckId;
            _deckLocal = local;
            _deckYaw = localYaw;
            SetColliders(false);
        }

        private void Rest()
        {
            State = FuelCanState.Resting;
            CarrierSlot = -1;
            Moved = true;
            gameObject.SetActive(true);
            Release();
        }

        // 뗏목에서 떼어 낸다.
        private void Release()
        {
            _deck = null;
            _deckId = 0;
        }

        private void PlaceAt(Vector3 bottom, float yaw)
        {
            transform.rotation = Quaternion.Euler(0f, yaw, 0f) * _upright;
            transform.position = bottom - (transform.TransformPoint(_localBottom) - transform.position);
        }

        /// <summary>처음 자리·상태로 돌린다(저장본 되살리기에서 그 통이 옮겨진 적 없을 때).</summary>
        internal void ResetHome()
        {
            State = FuelCanState.Resting;
            CarrierSlot = -1;
            Moved = false;
            gameObject.SetActive(true);
            Release();
            transform.SetPositionAndRotation(_homePosition, _homeRotation);
            SetColliders(true);
        }

        internal void SetUsed()
        {
            State = FuelCanState.Used;
            CarrierSlot = -1;
            Moved = true;
            Release();
            gameObject.SetActive(false);
        }

        /// <summary>
        /// 오른손 주먹 안에 손잡이(통 윗면 가운데)가 오게 매단다. 애니메이션은 건드리지 않고 매 프레임(모든 LateUpdate 뒤) 위치만 맞춘다.
        /// 주먹 자리는 손목·검지·새끼 뿌리 뼈로 구한다(손 뼈 원점은 손목이라 그대로 쓰면 통이 손에서 떨어져 보임, 12-09).
        /// 통은 똑바로 세우고, 넓은 면이 다리와 나란하게(좁은 쪽이 앞을 보게) 돌린다.
        /// </summary>
        public void HoldAt(Animator animator, Transform body)
        {
            float yaw = body.eulerAngles.y + _holdYaw;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f) * _upright;
            // 손잡이 막대가 주먹 가운데를 지나도록 윗면을 주먹보다 살짝 위에 둔다.
            var top = Grip(animator, body) + Vector3.up * .02f;
            transform.position = top - (transform.TransformPoint(_localTop) - transform.position);
        }

        private static Vector3 Grip(Animator animator, Transform body)
        {
            if (animator != null && animator.isHuman)
            {
                var wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
                var index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
                var little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
                if (little == null) little = animator.GetBoneTransform(HumanBodyBones.RightRingProximal);
                if (wrist != null && index != null && little != null)
                {
                    var knuckles = (index.position + little.position) * .5f;
                    // 손가락이 말려 쥐는 자리: 손가락 뿌리에서 손바닥 길이의 1/4쯤 더 나간 곳.
                    return knuckles + (knuckles - wrist.position) * .25f;
                }
                if (wrist != null) return wrist.position + Vector3.down * .08f;
            }
            return body.position + body.right * .3f + Vector3.up * .75f;
        }

        private void SetColliders(bool on)
        {
            if (_colliders == null) return;
            foreach (var c in _colliders)
                if (c != null) c.enabled = on;
        }

        // 렌더러 상자(통 자신의 좌표)로 위·아래 점과 위쪽 축을 구한다.
        private void MeasureShape()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            bool any = false;
            var min = Vector3.positiveInfinity;
            var max = Vector3.negativeInfinity;
            foreach (var r in renderers)
            {
                var b = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var p = transform.InverseTransformPoint(r.transform.TransformPoint(corner));
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                    any = true;
                }
            }
            if (!any)
            {
                min = new Vector3(-.15f, 0f, -.1f);
                max = new Vector3(.15f, .45f, .1f);
            }

            // 지금 세계 위쪽에 가장 가까운 모델 축을 통의 위쪽으로 본다(땅 기울기만큼 기울어 있어도 같은 축이 나옴).
            var up = transform.InverseTransformDirection(Vector3.up);
            int axis = Mathf.Abs(up.x) > Mathf.Abs(up.y) ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2) : (Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2);
            float sign = up[axis] >= 0f ? 1f : -1f;
            var localUp = Vector3.zero;
            localUp[axis] = sign;

            var center = (min + max) * .5f;
            _localTop = center;
            _localBottom = center;
            _localTop[axis] = sign > 0 ? max[axis] : min[axis];
            _localBottom[axis] = sign > 0 ? min[axis] : max[axis];
            _upright = Quaternion.FromToRotation(localUp, Vector3.up);

            // 위쪽이 아닌 두 축 중 긴 쪽(통의 넓은 면 방향)이 몸 앞(+Z)을 보게 하는 각도.
            int sideA = (axis + 1) % 3, sideB = (axis + 2) % 3;
            var longAxis = Vector3.zero;
            longAxis[(max[sideA] - min[sideA]) >= (max[sideB] - min[sideB]) ? sideA : sideB] = 1f;
            var flat = Vector3.ProjectOnPlane(_upright * longAxis, Vector3.up);
            _holdYaw = flat.sqrMagnitude > 1e-6f ? -Vector3.SignedAngle(Vector3.forward, flat, Vector3.up) : 0f;
        }
    }
}
