using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    public sealed partial class IslandField
    {
        const float RaftReach = 2.1f;
        static readonly Vector2[] RaftSamples =
        {
            new Vector2(-1.31f,-1.91f), new Vector2(1.31f,-1.91f), new Vector2(-1.31f,1.91f),
            new Vector2(1.31f,1.91f), new Vector2(0f,0f),
        };
        static readonly Vector2[] LookoutSamples =
        {
            new Vector2(-.91f,-.86f), new Vector2(.91f,-.86f), new Vector2(-.91f,.86f),
            new Vector2(.91f,.86f), new Vector2(0f,1.78f),
        };

        readonly Collider[] raftOverlaps = new Collider[24];
        FieldRaft nearRaft, ridingRaft, deckRaft;
        Matrix4x4 lastDeckPose;

        public FieldRaft PlayerDeck =>
            ridingRaft != null ? ridingRaft :
            !Airborne && !swimming && !Climbing && !Carried ? FieldRaft.DeckUnder(_player.position) : null;

        void CarryDeckPassenger()
        {
            if (deckRaft == null || !deckRaft.isActiveAndEnabled || Airborne || Climbing || Carried) return;
            var feet = lastDeckPose.inverse.MultiplyPoint3x4(_player.position);
            if (!FieldRaft.IsDeckPoint(feet)) return;
            var destination = deckRaft.transform.TransformPoint(feet);
            if ((destination - _player.position).sqrMagnitude <= 1e-10f) return;

            // 움직인 갑판의 충돌 위치를 이번 프레임의 CharacterController 이동에도 사용한다.
            Physics.SyncTransforms();
            TeleportPlayer(destination);
        }

        void RememberDeck()
        {
            deckRaft = PlayerDeck;
            if (deckRaft != null) lastDeckPose = deckRaft.transform.localToWorldMatrix;
        }

        internal bool CheckLookoutFootprint(Vector3 at, Quaternion rotation, out Vector3 floor, out string reason)
        {
            floor = at;
            reason = "평평하고 빈 땅에 망루를 놓아 주세요";
            if (!LandHit(at, out var hit) || hit.normal.y < .90f) return false;
            floor = hit.point;
            const float size = LookoutBuilder.Scale;
            foreach (var offset in LookoutSamples)
            {
                var sample = floor + rotation * new Vector3(offset.x, 0f, offset.y) * size;
                if (!LandHit(sample, out var corner) || Mathf.Abs(corner.point.y - floor.y) > .22f * size) return false;
            }
            if (Physics.CheckBox(floor + rotation * new Vector3(0f, 1.82f, .35f) * size,
                new Vector3(.98f, 1.60f, 1.48f) * size, rotation, _obstacleLayers | 1, QueryTriggerInteraction.Ignore))
                return false;
            reason = null;
            return true;
        }

        internal bool TryRaftShore(Vector3 at, out Vector3 edge, out Vector3 towardWater)
        {
            edge = towardWater = default;
            return waterMap != null && waterMap.TryFindShore(at, 3.1f, out edge, out towardWater);
        }

        public bool CheckRaftWater(Vector3 at, Quaternion rotation, FieldRaft self, out Vector3 floor)
        {
            floor = at;
            if (waterMap == null || !waterMap.TryGetWaterColumn(at, out float surface, out _)) return false;
            floor.y = surface;
            foreach (var offset in RaftSamples)
            {
                var point = floor + rotation * new Vector3(offset.x, 0f, offset.y);
                if (waterMap is IIslandMap island && !island.MapArea.Contains(new Vector2(point.x, point.z))) return false;
                if (!waterMap.TryGetWaterColumn(point, out var localSurface, out var depth)
                    || Mathf.Abs(localSurface - surface) > .2f || depth < .24f) return false;
            }
            int count = Physics.OverlapBoxNonAlloc(floor + Vector3.up * .1f, new Vector3(1.45f, .24f, 2.04f),
                raftOverlaps, rotation, _obstacleLayers | 1, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if ((self == null || !raftOverlaps[i].transform.IsChildOf(self.transform)) && !IsPerson(raftOverlaps[i])) return false;
            return count < raftOverlaps.Length;
        }

        /// <summary>뗏목을 타고 있으면 true. 그동안 벌목·건설·회수 같은 다른 손일은 하지 않는다.</summary>
        internal bool Rafting => ridingRaft != null;

        // 뗏목에 탄 사람(나, 다른 PC의 아바타)의 몸은 막는 것으로 치지 않는다. 치면 제가 탄 뗏목이 저 때문에 멈칫거린다.
        bool IsPerson(Collider hit) =>
            hit is CharacterController || _player != null && hit.transform.IsChildOf(_player) || hit.GetComponentInParent<CharacterController>() != null
            || hit.GetComponentInParent<Animator>() != null;

        bool UpdateRaft(float dt)
        {
            nearRaft = null;
            if (ridingRaft != null)
            {
                if (!ridingRaft.IsControlledLocally)
                {
                    LeaveRaft(true);
                    return false;
                }
                if (Health.Fainted || Stunned)
                {
                    LeaveRaft(false);
                    return false;
                }
                bool controls = Application.isFocused && !PlayerFocus.MoveBlocked;
                if (controls && HuntInput.PoseTapped)
                {
                    HuntInput.ConsumeInteract();
                    LeaveRaft(true);
                    return false;
                }
                var row = controls ? HuntInput.Move : Vector2.zero;
                // 갑판에 뛰어 올라오는 것은 막지 않고, 정원을 넘으면 노를 저어도 나아가지 않는다.
                if (row != Vector2.zero && OthersOn(ridingRaft) >= RaftSeats)
                {
                    row = Vector2.zero;
                    RaftFull();
                }
                ridingRaft.Steer(this, row, dt);
                TeleportPlayer(ridingRaft.Seat);
                _player.rotation = ridingRaft.transform.rotation;
                return true;
            }

            if (Health.Fainted || Stunned || Climbing || Resting || aiming || MovementLocked || ActionBusy
                || Picking || butchering || treating || PlayerFocus.CursorWanted || PlayerFocus.HandsFull) return false;
            float best = RaftReach * RaftReach;
            var raftEdge = Vector3.zero;
            foreach (var raft in FieldRaft.All)
            {
                if (raft == null || (raft.Occupied && !swimming)) continue;
                var local = raft.transform.InverseTransformPoint(_player.position);
                var nearest = raft.transform.TransformPoint(new Vector3(Mathf.Clamp(local.x,-1.48f,1.48f), FieldRaft.DeckHeight,
                    Mathf.Clamp(local.z,-2.06f,2.06f)));
                float gap = (_player.position - nearest).sqrMagnitude;
                if (gap >= best) continue;
                best = gap;
                nearRaft = raft;
                raftEdge = nearest;
            }
            if (nearRaft == null) return false;
            // 갑판 위에 서 있으면 가장 가까운 자리가 발밑이라 늘 정면이 된다. 그때는 노 젓는 자리로 겨룬다.
            raftOffer.Show(InteractFacing.DistanceTo(raftEdge) < .2f ? nearRaft.Seat : raftEdge);
            if (!raftOffer.Wins || !HuntInput.InteractTapped) return false;
            HuntInput.ConsumeInteract();
            if (FieldRaft.DeckAround(_player.position) != nearRaft && OthersOn(nearRaft) >= RaftSeats)
            {
                RaftFull();
                return false;
            }
            if (nearRaft.Occupied)
            {
                Physics.SyncTransforms();
                TeleportPlayer(nearRaft.StandPoint);
                nearRaft = null;
                return false;
            }

            ridingRaft = nearRaft;
            ridingRaft.IsControlledLocally = true;
            ridingRaft.Halt();
            TeleportPlayer(ridingRaft.Seat);
            _player.rotation = ridingRaft.transform.rotation;
            return true;
        }

        // ---- 정원 (12-28 사용자: 한 척에 3명까지, 시트 RaftMaxRiders)
        static int RaftSeats => GameTables.ConfigOrNull("RaftMaxRiders") ?? 3;
        float raftFullAt;

        // 그 뗏목에 있는 다른 사람 수(서 있거나 누워 있거나 업힌 사람 모두).
        int OthersOn(FieldRaft raft)
        {
            int count = 0;
            foreach (var ally in allies)
                if (FieldRaft.DeckAround(ally.Root != null ? ally.Root.position : ally.Position) == raft) count++;
            return count;
        }

        void RaftFull()
        {
            if (Time.time < raftFullAt) return;
            raftFullAt = Time.time + 2f;
            camp.Notify("뗏목에는 " + RaftSeats + "명까지 탈 수 있어요");
        }

        void LeaveRaft(bool standOnDeck)
        {
            var raft = ridingRaft;
            ridingRaft = null;
            raft.IsControlledLocally = false;
            raft.Halt();
            if (standOnDeck) TeleportPlayer(raft.StandPoint);
        }

        string RaftHint() => ridingRaft != null ? "[W/S] 전진·후진  [A/D] 방향 전환  [E] 내리기"
            : nearRaft != null && raftOffer.Wins ? (nearRaft.Occupied ? "[E] 갑판 오르기" : "[E] 뗏목 타기") : null;
    }
}
