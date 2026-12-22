using System;
using System.Collections.Generic;
using UnityEngine;

namespace ProjectCE.Core
{
    /// <summary>
    /// 땅 파기(삽)와 쌓기(흙, 12-22) 공용 창구와 수치. 삽을 휘두르는 쪽은 <see cref="FrontOf"/>로 자리를 정하고 <see cref="Request"/>만 부른다.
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

        /// <summary>한 번 파거나 쌓을 때 땅 높이가 조금이라도 바뀔 수 있는 거리(m): 메우는 범위 2.3m(DigShape) + 지형 격자 한 칸 약 1.2m.</summary>
        public const float ChangeReach = 3.5f;

        /// <summary>섬이 처음 만들어졌을 때 땅보다 이만큼(m) 넘게는 못 판다.</summary>
        public const float MaxDepth = 3f;

        /// <summary>섬이 처음 만들어졌을 때 땅보다 이만큼(m) 넘게는 못 쌓는다(12-22 사용자, 파기와 같은 폭).</summary>
        public const float MaxHeight = 3f;

        /// <summary>몸 앞 이 거리(m)의 땅을 판다.</summary>
        public const float FrontDistance = 1.5f;

        /// <summary>좌클릭을 누르고 있어야 하는 시간(초, 임시값).</summary>
        public const float DigSeconds = 2f;

        /// <summary>흙을 들고 좌클릭을 누르고 있어야 하는 시간(초, 12-22 사용자).</summary>
        public const float FillSeconds = 1f;

        /// <summary>한 번 파면 나오는 흙. 한 번 쌓을 때도 이만큼 쓴다(12-22 사용자).</summary>
        public const int SoilPerDig = 1;

        /// <summary>지금 섬의 땅. 섬이 없으면 null.</summary>
        public static ITerrainDigger Current { get; private set; }

        /// <summary>멀티 동기화가 거는 문. 바꿀 자리를 방장에게 보냈으면 true(여기서는 바꾸지 않음), 혼자면 false나 null.</summary>
        public static Func<DigSpot, bool> RequestGate { get; set; }


        /// <summary>방장이 쌓기를 거절했다. 먼저 뺀 흙을 돌려준다(흙을 쓰는 쪽이 듣는다).</summary>
        public static event Action FillRefused;

        public static void NotifyFillRefused() => FillRefused?.Invoke();

        // 섬(Current)이 생기기 전에 방장이 보낸 바꾼 자리. 섬이 생기면 넘겨준다.
        private static readonly List<DigSpot> Pending = new List<DigSpot>();
        private static bool _pendingReplace;

        /// <summary>body 앞 <see cref="FrontDistance"/>m 자리(높이는 body 높이).</summary>
        public static Vector3 FrontOf(Transform body)
        {
            var forward = Vector3.ProjectOnPlane(body.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-4f) forward = Vector3.forward;
            return body.position + forward.normalized * FrontDistance;
        }

        /// <summary>
        /// 그 자리(x, z) 반경 radius 안을 파거나 쌓은 적이 있는지(12-11). 베거나 캔 나무·바위·덤불이 다시 자랄 때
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

        /// <summary>흙을 쌓을 수 있는 자리인지. 못 쌓으면 reason에 화면 안내.</summary>
        public static bool CanFill(Vector3 center, out string reason)
        {
            if (Current == null)
            {
                reason = "여기에는 흙을 쌓을 수 없어요";
                return false;
            }
            return Current.CanFill(center, out reason);
        }

        /// <summary>
        /// 쌓은 흙에 position이 묻혔는지. 묻혔으면 true이고 surface가 지금 땅 높이다. 서 있던 사람을 위로 올리고, 묻힌 바닥 아이템을 없앨 때 쓴다.
        /// 쌓은 자리는 모든 PC가 같아서 PC마다 따로 해도 된다.
        /// </summary>
        public static bool TryBuried(Vector3 position, out float surface)
        {
            surface = 0f;
            var digs = Current?.Digs;
            if (digs == null) return false;
            const float reach = ChangeReach;
            for (int i = 0; i < digs.Count; i++)
            {
                if (!digs[i].Fill) continue;
                float dx = digs[i].x - position.x, dz = digs[i].y - position.z;
                if (dx * dx + dz * dz > reach * reach) continue;
                surface = Current.SurfaceAt(position);
                return surface > position.y + .05f;
            }
            return false;
        }

        /// <summary>삽질·쌓기가 끝났을 때. 할 수 있으면 땅을 바꾸거나(혼자) 방장에게 보내고(멀티) true.</summary>
        public static bool Request(Vector3 center, bool fill = false)
        {
            if (!(fill ? CanFill(center, out _) : CanDig(center, out _))) return false;
            var spot = new DigSpot(center, fill);
            if (RequestGate != null && RequestGate(spot)) return true;
            Current.Dig(spot);
            return true;
        }

        /// <summary>방장이 허락한 자리를 파거나 쌓는다. 섬이 아직 없으면 생길 때까지 기다린다.</summary>
        public static void ApplyRemote(DigSpot spot)
        {
            if (Current != null)
            {
                Current.Dig(spot);
                return;
            }
            Pending.Add(spot);
        }

        /// <summary>바꾼 땅 전체를 이 목록으로 맞춘다(늦게 들어왔을 때 방장 스냅숏).</summary>
        public static void ReplaceAllRemote(IReadOnlyList<DigSpot> digs)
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
            else foreach (var spot in Pending) digger.Dig(spot);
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

            FillRefused = null;
            Pending.Clear();
            _pendingReplace = false;
        }
    }
}
