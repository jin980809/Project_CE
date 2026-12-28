using System.Collections.Generic;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    /// <summary>
    /// 물에 띄운 뗏목. 타고 있는 PC만 직접 움직이고(Steer), 다른 PC는 드문드문 오는 위치를 부드럽게 이어 따라간다(Follow).
    /// 도끼를 들고 바라보며 우클릭을 길게 누르면 회수한다(IDemolishable). 누가 타고 있으면 안 된다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class FieldRaft : MonoBehaviour, IDemolishable, IMovingDeck
    {
        public const float DeckHeight = .30f;
        public const string SailModel = "raft_flax_sail";
        // 뗏목 모델(island_raft) 가운데 기둥(Mooring post) 자리. 돛대 밑동을 기둥 밑동(뗏목 기준 높이 .335)에 맞춰 기둥 안에 끼워 세운다.
        // 돛 모델은 바람을 받아 뒤(-Z)로 볼록하게 만들어져 있어, 뱃머리(+Z)로 부풀도록 180° 돌리고 그만큼 돛대 중심이 어긋난 것을 보정한 값이다.
        public static readonly Vector3 MastLocalPosition = new Vector3(.013f, .416f, -.207f);
        public static readonly Quaternion SailLocalRotation = Quaternion.Euler(0f, 180f, 0f);
        public static System.Func<FieldRaft, bool> RequestNetworkSail { private get; set; }
        public bool HasSail { get; private set; }
        public bool SailPending { get; set; }
        public Vector3 MastPosition => transform.TransformPoint(MastLocalPosition);
        public Quaternion SailRotation => transform.rotation * SailLocalRotation;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSailRequests() => RequestNetworkSail = null;

        internal void InstallSail()
        {
            if (HasSail || SailPending) return;
            if (RequestNetworkSail?.Invoke(this) != true) ApplySail();
        }

        public void ApplySail()
        {
            SailPending = false;
            if (HasSail) return;
            var sail = WorldPropModels.Create(SailModel, transform);
            if (sail != null) sail.SetLocalPositionAndRotation(MastLocalPosition, SailLocalRotation);
            HasSail = true;
        }
        public const float ForwardSpeed = 3.4f, ReverseSpeed = 1.45f, TurnSpeed = 55f;
        // 돛을 달면 앞으로 갈 때만 빨라진다(바람은 뒤에서 받으므로 후진은 그대로).
        public const float SailForwardSpeed = 5.6f;
        // TurnEase: 도는 속도가 붙고 빠지는 정도(°/초²). 키를 누르고 떼는 순간 뱃머리가 툭툭 꺾이지 않게.
        const float Acceleration = 1.8f, Friction = 1.1f, TurnEase = 160f;
        // 위치 소식(LocalBuildSync가 .2초마다)보다 조금 길게 이어, 다음 소식이 올 때까지 멈추지 않고 흐르게 한다.
        const float FollowSeconds = .25f, FollowJump = 8f;
        // 회수하면 만들 때 든 재료 전부(12-18). 돛을 달았으면 돛 재료도.
        static readonly ResourceCost[] Refund = { new ResourceCost(ResourceType.RaftKit, 1) };
        static readonly ResourceCost[] RefundWithSail = { new ResourceCost(ResourceType.RaftKit, 1), new ResourceCost(ResourceType.RaftSailKit, 1) };
        static readonly Vector2 Half = new Vector2(1.48f, 2.08f);
        static readonly List<FieldRaft> rafts = new List<FieldRaft>();
        public static IReadOnlyList<FieldRaft> All => rafts;
        float speed, turn;
        bool following;
        float followTime;
        Pose from, to;

        public Vector3 Seat => transform.TransformPoint(new Vector3(0, DeckHeight, -.68f));
        internal Vector3 StandPoint => transform.TransformPoint(new Vector3(0f, DeckHeight, .45f));

        public static bool IsDeckPoint(Vector3 local) =>
            Mathf.Abs(local.x) <= Half.x && Mathf.Abs(local.z) <= Half.y
            && Mathf.Abs(local.y - DeckHeight) <= .15f;

        internal static FieldRaft DeckUnder(Vector3 feet)
        {
            foreach (var raft in rafts)
                if (IsDeckPoint(raft.transform.InverseTransformPoint(feet))) return raft;
            return null;
        }

        /// <summary>at이 갑판 바로 위면 그 뗏목. DeckUnder와 달리 갑판에서 뛰어올라 있는 동안도 친다(상어가 노릴 사람을 찾을 때).</summary>
        internal static FieldRaft DeckAround(Vector3 at)
        {
            foreach (var raft in rafts)
            {
                var local = raft.transform.InverseTransformPoint(at);
                if (Mathf.Abs(local.x) <= Half.x + .1f && Mathf.Abs(local.z) <= Half.y + .1f
                    && local.y >= DeckHeight - .35f && local.y <= DeckHeight + 1.6f) return raft;
            }
            return null;
        }

        /// <summary>갑판 위 자리에서 가장 가까운 가장자리까지 거리(m). edge: 그 가장자리 자리, outward: 바깥(물) 쪽.</summary>
        internal float EdgeGap(Vector3 at, out Vector3 edge, out Vector3 outward)
        {
            var local = transform.InverseTransformPoint(at);
            float x = Half.x - Mathf.Abs(local.x), z = Half.y - Mathf.Abs(local.z);
            bool side = x < z;
            var way = side ? new Vector3(local.x < 0 ? -1 : 1, 0, 0) : new Vector3(0, 0, local.z < 0 ? -1 : 1);
            edge = transform.TransformPoint(new Vector3(side ? way.x * Half.x : local.x, DeckHeight, side ? local.z : way.z * Half.y));
            outward = transform.TransformDirection(way);
            return side ? x : z;
        }

        public long NetId { get; set; }
        public bool IsControlledLocally { get; set; }
        public int Driver { get; set; } = -1;

        /// <summary>가장 최근에 받은(또는 직접 몬) 자리. 화면의 뗏목은 조금 늦게 따라가므로 판정과 알림에는 이것을 쓴다.</summary>
        public Pose NetPose => following ? to : new Pose(transform.position, transform.rotation);

        void OnEnable()
        {
            rafts.Add(this);
            MovingDecks.Add(this);
        }

        void OnDisable()
        {
            rafts.Remove(this);
            MovingDecks.Remove(this);
        }

        long IMovingDeck.DeckId => NetId;
        Transform IMovingDeck.Deck => transform;
        bool IMovingDeck.Holds(Vector3 point) => IsDeckPoint(transform.InverseTransformPoint(point));

        public static FieldRaft Build(Vector3 position, Quaternion rotation, bool hasSail = false)
        {
            var root = new GameObject("Island raft");
            root.transform.SetPositionAndRotation(position, rotation);
            WorldPropModels.Create("island_raft", root.transform);
            LookoutBuilder.Box(root.transform, new Vector3(0f, DeckHeight - .175f, 0f), new Vector3(2.95f, .35f, 4.16f));
            var raft = root.AddComponent<FieldRaft>();
            if (hasSail) raft.ApplySail();
            return raft;
        }

        public static float ThrottleSpeed(float throttle, bool hasSail = false) =>
            throttle >= 0f ? throttle * (hasSail ? SailForwardSpeed : ForwardSpeed) : throttle * ReverseSpeed;

        internal void Steer(IslandField field, Vector2 input, float dt)
        {
            following = false;
            speed = Mathf.MoveTowards(speed, ThrottleSpeed(input.y, HasSail), dt * (Mathf.Abs(input.y) > .01f ? Acceleration : Friction));
            turn = Mathf.MoveTowards(turn, input.x * TurnSpeed * (speed < -.1f ? -1 : 1), dt * TurnEase);
            var rotation = transform.rotation * Quaternion.Euler(0f, turn * dt, 0f);
            var next = transform.position + (rotation * Vector3.forward) * (speed * dt);
            if (field.CheckRaftWater(next, rotation, this, out var floor))
                transform.SetPositionAndRotation(floor, rotation);
            else
            {
                speed = 0f;
                if (field.CheckRaftWater(transform.position, rotation, this, out floor))
                    transform.SetPositionAndRotation(floor, rotation);
                else turn = 0f;
            }
        }

        /// <summary>내린 뒤 다시 탔을 때 예전 속도로 튀어 나가지 않게.</summary>
        internal void Halt() => speed = turn = 0f;

        /// <summary>다른 PC가 모는 뗏목의 새 위치. 바로 옮기지 않고 이어 간다.</summary>
        public void Follow(Vector3 position, Quaternion rotation)
        {
            to = new Pose(position, rotation);
            if ((position - transform.position).sqrMagnitude > FollowJump * FollowJump)
            {
                following = false;
                transform.SetPositionAndRotation(position, rotation);
                return;
            }
            from = new Pose(transform.position, transform.rotation);
            followTime = 0f;
            following = true;
        }

        void Update()
        {
            if (!following || IsControlledLocally) return;
            followTime += Time.deltaTime;
            float t = Mathf.Clamp01(followTime / FollowSeconds);
            transform.SetPositionAndRotation(Vector3.Lerp(from.position, to.position, t), Quaternion.Slerp(from.rotation, to.rotation, t));
            if (t >= 1f) following = false;
        }

        // ---- 회수

        public string DisplayName => "뗏목";
        public Vector3 Position => transform.position;
        public bool Occupied => IsControlledLocally || Driver >= 0;

        /// <summary>뗏목 가장자리까지 수평 거리. 누가 타고 있으면 닿지 않는다.</summary>
        public float DistanceTo(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position);
            if (Occupied || Mathf.Abs(local.y) >= 2.5f) return float.MaxValue;
            return new Vector2(Mathf.Max(0f, Mathf.Abs(local.x) - Half.x), Mathf.Max(0f, Mathf.Abs(local.z) - Half.y)).magnitude;
        }

        public void SetHighlight(bool highlighted) => PropTint.Set(gameObject, highlighted);

        public IReadOnlyList<ResourceCost> Demolish()
        {
            bool sail = HasSail;
            Clear();
            return Salvage.Breakdown(sail ? RefundWithSail : Refund);
        }

        public void Clear()
        {
            gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
        }
    }
}
