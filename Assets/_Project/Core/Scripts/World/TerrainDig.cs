using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 땅 파기(삽) 공용 창구와 수치. 삽을 휘두르는 쪽은 <see cref="FrontOf"/>로 자리를 정하고 <see cref="Request"/>만 부른다.
    /// 멀티면 동기화(LocalMulti)가 <see cref="RequestGate"/>로 가로채 방장에게 묻고, 방장이 허락하면 모두 <see cref="ApplyRemote"/>로 같은 자리를 판다.
    /// 판 결과가 그때 땅에 따라 달라지므로 내 화면에서 먼저 파지 않고, 방장이 정한 순서대로만 판다.
    /// 목적은 건물을 올릴 평평한 토대를 만드는 것(12-10, 동굴 파기는 과해서 뺐음).
    /// </summary>
    public static class TerrainDig
    {
        /// <summary>
        /// 구덩이 반지름(m). 12-10 사용자 결정으로 2 → 1m. 지형 격자(약 1.17m)보다 작아서 격자 점 1~4개만 내려가
        /// 위에서 보면 원보다 마름모·깔때기에 가깝다(모양이 거칠어도 괜찮다고 함).
        /// </summary>
        public const float Radius = 1f;

        /// <summary>섬이 처음 만들어졌을 때 땅보다 이만큼(m) 넘게는 못 판다.</summary>
        public const float MaxDepth = 3f;

        /// <summary>몸 앞 이 거리(m)의 땅을 판다.</summary>
        public const float FrontDistance = 1.5f;

        /// <summary>좌클릭을 누르고 있어야 하는 시간(초, 임시값).</summary>
        public const float DigSeconds = 2f;

        /// <summary>지금 섬의 땅. 섬이 없으면 null.</summary>
        public static ITerrainDigger Current { get; private set; }

        /// <summary>멀티 동기화가 거는 문. 판 자리를 방장에게 보냈으면 true(여기서는 파지 않음), 혼자면 false나 null.</summary>
        public static Func<Vector3, bool> RequestGate { get; set; }

        // 섬(Current)이 생기기 전에 방장이 보낸 판 자리. 섬이 생기면 넘겨준다.
        private static readonly List<Vector2> Pending = new List<Vector2>();
        private static bool _pendingReplace;

        /// <summary>body 앞 <see cref="FrontDistance"/>m 자리(높이는 body 높이).</summary>
        public static Vector3 FrontOf(Transform body)
        {
            var forward = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            return body.position + forward.normalized * FrontDistance;
        }

        /// <summary>
        /// 그 자리(x, z) 반경 radius 안을 판 적이 있는지(12-11). 베거나 캔 나무·바위·덤불이 다시 자랄 때
        /// 구덩이에 떠 있거나 묻히지 않게 본다. 판 자리는 저장·멀티로 모든 PC가 같으므로 PC마다 따로 봐도 같은 답이 나온다.
        /// </summary>
        public static bool DugNear(Vector3 position, float radius)
        {
            var digs = Current?.Digs;
            if (digs == null || digs.Count == 0) return false;
            float reach = radius + Radius;
            float reachSq = reach * reach;
            for (int i = 0; i < digs.Count; i++)
            {
                float dx = digs[i].x - position.x, dz = digs[i].y - position.z;
                if (dx * dx + dz * dz < reachSq) return true;
            }
            return false;
        }

        public static bool CanDig(Vector3 center, out string reason)
        {
            if (Current == null)
            {
                reason = "여기서는 땅을 팔 수 없어요";
                return false;
            }
            return Current.CanDig(center, out reason);
        }

        /// <summary>삽질이 끝났을 때. 팔 수 있으면 파거나(혼자) 방장에게 보내고(멀티) true.</summary>
        public static bool Request(Vector3 center)
        {
            if (!CanDig(center, out _)) return false;
            if (RequestGate != null && RequestGate(center)) return true;
            Current.Dig(new Vector2(center.x, center.z));
            return true;
        }

        /// <summary>방장이 허락한 자리를 판다. 섬이 아직 없으면 생길 때까지 기다린다.</summary>
        public static void ApplyRemote(Vector2 center)
        {
            if (Current != null)
            {
                Current.Dig(center);
                return;
            }
            Pending.Add(center);
        }

        /// <summary>판 땅 전체를 이 목록으로 맞춘다(늦게 들어왔을 때 방장 스냅숏).</summary>
        public static void ReplaceAllRemote(IReadOnlyList<Vector2> digs)
        {
            if (Current != null)
            {
                Current.ReplaceAll(digs);
                return;
            }
            Pending.Clear();
            Pending.AddRange(digs);
            _pendingReplace = true;
        }

        public static void Register(ITerrainDigger digger)
        {
            Current = digger;
            if (digger == null || (Pending.Count == 0 && !_pendingReplace)) return;
            if (_pendingReplace) digger.ReplaceAll(Pending.ToArray());
            else foreach (var center in Pending) digger.Dig(center);
            Pending.Clear();
            _pendingReplace = false;
        }

        public static void Unregister(ITerrainDigger digger)
        {
            if (Current == digger) Current = null;
        }

        // 플레이 모드를 다시 시작할 때(도메인 리로드를 끈 에디터) 이전 판의 값이 남지 않게.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Current = null;
            RequestGate = null;
            Pending.Clear();
            _pendingReplace = false;
        }
    }
}
