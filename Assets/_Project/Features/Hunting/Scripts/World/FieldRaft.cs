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
    public sealed class FieldRaft : MonoBehaviour, IDemolishable
    {
        public const float DeckHeight = .30f;
        public const float ForwardSpeed = 3.4f, ReverseSpeed = 1.45f, TurnSpeed = 55f;
        // TurnEase: 도는 속도가 붙고 빠지는 정도(°/초²). 키를 누르고 떼는 순간 뱃머리가 툭툭 꺾이지 않게.
        const float Acceleration = 1.8f, Friction = 1.1f, TurnEase = 160f;
        // 위치 소식(LocalBuildSync가 .2초마다)보다 조금 길게 이어, 다음 소식이 올 때까지 멈추지 않고 흐르게 한다.
        const float FollowSeconds = .25f, FollowJump = 8f;
        // 제작 재료(통나무 묶음 2·줄 6·통나무 3)의 절반(내림).
        static readonly ResourceCost[] Refund =
        {
            new ResourceCost(ResourceType.BoardKit, 1), new ResourceCost(ResourceType.Rope, 3), new ResourceCost(ResourceType.Wood, 1),
        };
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

        public long NetId { get; set; }
        public bool IsControlledLocally { get; set; }
        public int Driver { get; set; } = -1;

        /// <summary>가장 최근에 받은(또는 직접 몬) 자리. 화면의 뗏목은 조금 늦게 따라가므로 판정과 알림에는 이것을 쓴다.</summary>
        public Pose NetPose => following ? to : new Pose(transform.position, transform.rotation);

        void OnEnable() => rafts.Add(this);
        void OnDisable() => rafts.Remove(this);

        public static FieldRaft Build(Vector3 position, Quaternion rotation)
        {
            var root = new GameObject("Island raft");
            root.transform.SetPositionAndRotation(position, rotation);
            WorldPropModels.Create("island_raft", root.transform);
            LookoutBuilder.Box(root.transform, new Vector3(0f, DeckHeight - .175f, 0f), new Vector3(2.95f, .35f, 4.16f));
            return root.AddComponent<FieldRaft>();
        }

        public static float ThrottleSpeed(float throttle) => throttle >= 0f ? throttle * ForwardSpeed : throttle * ReverseSpeed;

        internal void Steer(IslandField field, Vector2 input, float dt)
        {
            following = false;
            speed = Mathf.MoveTowards(speed, ThrottleSpeed(input.y), dt * (Mathf.Abs(input.y) > .01f ? Acceleration : Friction));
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
            Clear();
            return Refund;
        }

        public void Clear()
        {
            gameObject.SetActive(false);
            if (Application.isPlaying) Destroy(gameObject); else DestroyImmediate(gameObject);
        }
    }
}
