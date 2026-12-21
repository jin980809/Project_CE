using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 텐트에 들어가 눕기. Z는 앉기 전용이라(12/8) 눕기는 텐트·침대 같은 물체(LieSpot)에서 E로 한다.
    // - 텐트 가장자리 근처에서 [E]: 텐트 가운데로 옮겨 긴 쪽을 따라 눕는다(RestPose.Lie → 병 3배·회복 2배, SurvivalTuning·시트 StatusCure 4104).
    // - [Z]·이동 키·맞기·기절 등으로 일어나면(UpdateRest가 rest를 푼다) 들어오기 전 자리(텐트 앞)로 나온다.
    // - 누워 있는 동안은 텐트 충돌을 이 생존자 몸에만 끈다(안에 있어도 밀려나지 않게). 나오면 되살린다.
    // - 낮에는 텐트 안이 그늘이다. 밤에는 지금처럼 따뜻한 불 곁이어야 춥지 않다(통합기획서 7-1: 불이 켜져 있어야 추위 차단).
    // - 아직 혼자 기준: 다른 참가자가 같은 텐트에 누운 것은 알지 못한다(Occupied는 내 PC 안에서만).
    public sealed partial class IslandField
    {
        const float LieRefreshSeconds = 2f;

        readonly List<LieSpot> lieSpots = new List<LieSpot>();
        readonly List<Collider> tentIgnored = new List<Collider>();
        LieSpot nearTent, tentIn;
        Vector3 tentExit;
        float lieRefresh;

        /// <summary>텐트 안에 누워 있으면 true.</summary>
        internal bool InTent => tentIn != null;

        // UpdateRest 바로 뒤에서: 텐트 안이면 일어났는지 보고 나오고, 밖이면 가까운 텐트를 찾아 E를 받는다.
        void UpdateTent(float dt)
        {
            if ((lieRefresh -= dt) <= 0)
            {
                lieRefresh = LieRefreshSeconds;
                lieSpots.Clear();
                lieSpots.AddRange(FindObjectsByType<LieSpot>(FindObjectsSortMode.None));
            }
            nearTent = null;
            if (tentIn != null)
            {
                if (rest != RestPose.Lie || tentIn == null) LeaveTent();
                return;
            }
            bool free = Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && !Resting && !swimming
                && !Health.Fainted && !Effects.Stiff && !Picking && !butchering && !treating && !MovementLocked && !Stunned
                && !aiming && !Airborne && !ActionBusy;
            if (!free) return;
            nearTent = NearestTent(out var edge);
            if (nearTent == null) return;
            tentOffer.Show(edge);
            if (!tentOffer.Wins || !HuntInput.InteractTapped) return;
            EnterTent(nearTent);
            HuntInput.ConsumeInteract();
        }

        LieSpot NearestTent(out Vector3 front)
        {
            LieSpot best = null;
            front = default;
            var pick = new InteractPick();
            var feet = _player.position;
            foreach (var spot in lieSpots)
            {
                if (spot == null || spot.Occupied) continue;
                var b = TentBounds(spot);
                if (feet.y < b.min.y - 1f || feet.y > b.max.y) continue;
                // 텐트 가장자리(바닥 높이에서 잰 가장 가까운 점)까지의 평면 거리.
                var edge = b.ClosestPoint(new Vector3(feet.x, b.center.y, feet.z));
                float gap = FlatGap(edge, feet);
                if (gap > spot.Reach || !Facing(edge, gap) || !pick.Take(edge, gap)) continue;
                best = spot;
                front = edge;
            }
            return best;
        }

        static Bounds TentBounds(LieSpot spot)
        {
            var box = spot.GetComponent<BoxCollider>();
            if (box != null) return box.bounds;
            var renderers = spot.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) return new Bounds(spot.transform.position, Vector3.one);
            var b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        // 누울 자리(텐트 바닥 가운데)와 긴 축 방향. 상자 충돌체가 있으면 그 축을, 없으면 월드 범위의 긴 쪽을 쓴다.
        static void LiePlace(LieSpot spot, out Vector3 point, out Vector3 along)
        {
            var box = spot.GetComponent<BoxCollider>();
            if (box != null)
            {
                var t = box.transform;
                point = t.TransformPoint(box.center);
                var size = Vector3.Scale(box.size, t.lossyScale);
                along = Mathf.Abs(size.x) >= Mathf.Abs(size.z) ? t.right : t.forward;
            }
            else
            {
                var b = TentBounds(spot);
                point = b.center;
                along = b.size.x >= b.size.z ? Vector3.right : Vector3.forward;
            }
            // 텐트 오브젝트는 섬 생성이 지면 높이에 맞춰 둔다.
            point.y = spot.transform.position.y;
            along.y = 0;
            along = along.sqrMagnitude > 1e-4f ? along.normalized : Vector3.forward;
        }

        void EnterTent(LieSpot spot)
        {
            LiePlace(spot, out var point, out var along);
            tentExit = _player.position;
            // 입구(지금 선 쪽)에서 안쪽을 보는 방향으로 눕는다.
            var inward = point - tentExit;
            inward.y = 0;
            if (Vector3.Dot(along, inward) < 0) along = -along;
            tentIgnored.Clear();
            foreach (var c in spot.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger) continue;
                Physics.IgnoreCollision(body, c, true);
                tentIgnored.Add(c);
            }
            if (aiming) SetAiming(false);
            TeleportPlayer(point);
            _player.rotation = Quaternion.LookRotation(along);
            rest = RestPose.Lie;
            restHits = Health.Hits;
            spot.Occupied = true;
            tentIn = spot;
        }

        void LeaveTent()
        {
            foreach (var c in tentIgnored)
                if (c != null) Physics.IgnoreCollision(body, c, false);
            tentIgnored.Clear();
            if (tentIn != null) tentIn.Occupied = false;
            tentIn = null;
            // 들어오기 전 자리(텐트 앞)로 나와 텐트 반대쪽(바깥)을 본다. 일어나는 클립은 거기서 돈다.
            var outward = tentExit - _player.position;
            outward.y = 0;
            TeleportPlayer(tentExit);
            if (outward.sqrMagnitude > 1e-4f) _player.rotation = Quaternion.LookRotation(outward);
        }

        string TentHint() => nearTent != null && tentOffer.Wins ? "[E] 텐트에 들어가 눕기" : null;
    }
}
