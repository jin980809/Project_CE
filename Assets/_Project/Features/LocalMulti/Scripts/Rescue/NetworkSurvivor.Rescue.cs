using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using UnityEngine;

namespace ProjectCE.Features.LocalMulti
{
    // 동료 구조(H-03)의 네트워크 쪽. 조작·안내·동작은 IslandField.Rescue가 하고, 여기서는 방장 판정과 동기화만 한다.
    // - 누가 누구를 업었는지는 업힌 사람의 _carrier 하나로만 적는다(업은 사람 쪽에 따로 두면 어긋날 수 있음).
    // - 업힌 사람의 위치는 그 사람 PC가 업은 사람을 따라가며 보낸다(NetworkTransform 클라이언트 권한 그대로).
    //   다른 PC에서는 두 사람 위치가 따로 늦게 와 어긋나므로, 업힌 모델을 업은 아바타에 바로 붙여 그린다.
    public sealed partial class NetworkSurvivor
    {
        // 방장 거리 판정 여유(m): 누운 몸 길이와 위치가 늦게 오는 만큼.
        private const float RescueSlack = 3f;
        // 깨우기 시간은 참가자 PC가 세므로 접속 지연만큼 짧게 보일 수 있다.
        private const float ReviveTimeGrace = .7f;
        // 내려놓은 모델이 어깨에서 제자리로 옮겨 가는 빠르기.
        private const float LaySharpness = 12f;

        // 나를 업은 사람의 netId(0이면 없음), 거점 안에 누워 있는지. 둘 다 방장이 정한다.
        [SyncVar] private uint _carrier;
        [SyncVar] private bool _atBase;
        // 피로에 지쳐 그 자리에서 잠들었는지(IslandField.Doze). 본인 PC가 알린다.
        [SyncVar] private bool _dozing;
        private bool _sentDozing;

        private readonly List<RescueAlly> _allies = new List<RescueAlly>();
        private IslandField _rescueSource;
        private Transform _model, _headBone, _hipsBone;
        private Vector3 _modelPosition;
        private Quaternion _modelRotation;

        // 방장: 이 사람이 깨우고 있는 동료와 시작한 때.
        private uint _reviveTarget;
        private float _reviveSince;

        private static NetworkSurvivor Find(uint id)
        {
            if (id == 0) return null;
            foreach (var avatar in All)
                if (avatar != null && avatar.netId == id) return avatar;
            return null;
        }

        // 내 아바타: 다른 사람들의 상태를 내 생존자에게 알려 준다.
        private void ReportRescue()
        {
            var field = Field;
            if (field != _rescueSource)
            {
                UnwatchRescue();
                _rescueSource = field;
                if (field != null)
                {
                    field.CarryRequested += OnCarryRequested;
                    field.LayDownRequested += OnLayDownRequested;
                    field.ReviveStarted += OnReviveStarted;
                    field.ReviveFinished += OnReviveFinished;
                    field.WakeRequested += OnWakeRequested;
                }
            }
            if (field == null) return;
            if (field.Dozing != _sentDozing)
            {
                _sentDozing = field.Dozing;
                CmdSetDozing(_sentDozing);
            }
            _allies.Clear();
            foreach (var avatar in All)
            {
                if (avatar == null || avatar == this) continue;
                var position = avatar.transform.position;
                if ((avatar._down || avatar._dozing) && avatar._hipsBone != null)
                    position = new Vector3(avatar._hipsBone.position.x, position.y, avatar._hipsBone.position.z);
                _allies.Add(new RescueAlly
                {
                    Id = avatar.netId, Name = avatar._nickname, Root = avatar.transform, Position = position,
                    Down = avatar._down, Dozing = avatar._dozing, ReviveAsked = avatar._reviveAsked, Carrier = avatar._carrier, AtBase = avatar._atBase,
                    TorchHeld = avatar._heldItem == (short)ResourceType.Torch,
                    Tending = !avatar._down && avatar._activity == (byte)SurvivorMotion.Activity.Treat,
                    Pushes = avatar.PushesOthers,
                });
            }
            field.SetAllies(netId, _carrier, _allies);
        }

        // 서 있거나 앉아 있는 동료만 나를 밀어낸다. 뗏목 위 사람은 위치가 따로 늦게 와서 엉뚱하게 밀 수 있어 뺀다.
        private bool PushesOthers => !_down && _carrier == 0 && _deckId == 0
            && (SurvivorMotion.Activity)_activity is not (SurvivorMotion.Activity.Sleep or SurvivorMotion.Activity.Climb
                or SurvivorMotion.Activity.ClimbExit or SurvivorMotion.Activity.ClimbEnter);

        private void UnwatchRescue()
        {
            if (_rescueSource == null) return;
            _rescueSource.CarryRequested -= OnCarryRequested;
            _rescueSource.LayDownRequested -= OnLayDownRequested;
            _rescueSource.ReviveStarted -= OnReviveStarted;
            _rescueSource.ReviveFinished -= OnReviveFinished;
            _rescueSource.WakeRequested -= OnWakeRequested;
            _rescueSource.SetAllies(0, 0, null);
            _rescueSource = null;
        }

        private void OnCarryRequested(uint id) => CmdCarry(id);
        private void OnLayDownRequested() => CmdLayDown();
        private void OnReviveStarted(uint id) => CmdReviveStart(id);
        private void OnReviveFinished(uint id) => CmdReviveFinish(id);

        private void OnWakeRequested(uint id) => CmdWake(id);

        // ---- 방장 판정

        [Command]
        private void CmdSetDozing(bool dozing) => _dozing = dozing;

        // 지쳐 잠든 동료를 흔들어 깨운다. 그사이 스스로 깼으면 아무 일도 없다.
        [Command]
        private void CmdWake(uint id)
        {
            var target = Find(id);
            if (_down || target == null || target == this || !target._dozing) return;
            if (!HostAuthority.HostAuthorityServer.InReach(connectionToClient, target.transform.position, IslandField.RescueRange + RescueSlack, "잠든 동료 깨우기")) return;
            target.TargetWoken(_nickname);
        }

        [TargetRpc]
        private void TargetWoken(string friend)
        {
            var field = Field;
            if (field != null) field.WakeByAlly(friend);
        }

        [Command]
        private void CmdCarry(uint id)
        {
            var target = Find(id);
            if (_down || CarriedBy(netId) != null || !CanTend(target, "동료 업기")) return;
            target._carrier = netId;
        }

        [Command]
        private void CmdLayDown() => ReleaseCarried();

        [Command]
        private void CmdReviveStart(uint id)
        {
            _reviveTarget = 0;
            // 거리는 끝낼 때만 본다. 방장이 아는 내 위치는 조금 늦게 따라와서, 시작할 때 거절하면
            // 참가자는 모른 채 게이지를 다 채우고도 아무 일이 없었다(12-18 테스트 "여러 번 해야 깨어남").
            if (_down || !Tendable(Find(id))) return;
            _reviveTarget = id;
            _reviveSince = Time.unscaledTime;
        }

        [Command]
        private void CmdReviveFinish(uint id)
        {
            bool started = id != 0 && _reviveTarget == id;
            _reviveTarget = 0;
            var field = Field;
            var target = Find(id);
            // 그사이 이미 깨어났거나 누가 업었으면 알릴 것이 없다(화면에 바로 보임).
            if (_down || field == null || !Tendable(target)) return;
            if (!started || Time.unscaledTime - _reviveSince < field.SurvivalRules.AllyReviveSeconds * ReviveTimeGrace)
            {
                Debug.Log($"[LocalMulti] 동료 깨우기 거절: 시작 {started}, {Time.unscaledTime - _reviveSince:0.0}초");
                LocalWorldSync.Deny(connectionToClient, LocalMultiMessages.DenyReason.ReviveTooShort);
                return;
            }
            if (!CanTend(target, "동료 깨우기"))
            {
                LocalWorldSync.Deny(connectionToClient, LocalMultiMessages.DenyReason.ReviveTooFar);
                return;
            }
            // 12-17 플레이테스트: 거점 밖에서도 깨울 수 있다(쓰러진 자리면 HP를 적게 받음). 물에 빠진 사람은 쓰러지자마자 거점에서 깨어나 여기 오지 않는다.
            target.TargetRevived(_nickname, Shelter.Inside(target.transform.position));
        }

        // 쓰러져 있고 아무도 업지 않은 동료인지.
        private bool Tendable(NetworkSurvivor target) => target != null && target != this && target._down && target._carrier == 0;

        // 그리고 손이 닿는지.
        private bool CanTend(NetworkSurvivor target, string what) =>
            Tendable(target)
            && HostAuthority.HostAuthorityServer.InReach(connectionToClient, target.transform.position, IslandField.RescueRange + RescueSlack, what);

        private static NetworkSurvivor CarriedBy(uint carrier)
        {
            foreach (var avatar in All)
                if (avatar != null && avatar._carrier == carrier) return avatar;
            return null;
        }

        [Server]
        private void ReleaseCarried()
        {
            var carried = CarriedBy(netId);
            if (carried != null) carried._carrier = 0;
        }

        // 기절하면 업고 있던 사람을 놓고, 깨어나면 업힌 것이 풀린다.
        [Server]
        private void RescueDownChanged()
        {
            _reviveTarget = 0;
            _carrier = 0;
            _atBase = false;
            _reviveAsked = false;
            if (_down) ReleaseCarried();
        }

        // 쓰러진 사람이 거점 안에 있는지는 방장이 보고 모두에게 알린다(안내와 판정이 어긋나지 않게).
        [Server]
        private void WatchBase()
        {
            bool inside = _down && _carrier == 0 && Shelter.Inside(transform.position);
            if (inside != _atBase) _atBase = inside;
        }

        // 업은 사람이 나갔다.
        public override void OnStopServer() => ReleaseCarried();

        [TargetRpc]
        private void TargetRevived(string rescuer, bool atBase)
        {
            var field = Field;
            if (field != null) field.ReviveByAlly(rescuer, atBase);
        }

        // ---- 남의 아바타: 업힌 모습

        private void KeepModel(Transform model)
        {
            _model = model;
            _modelPosition = model.localPosition;
            _modelRotation = model.localRotation;
            _headBone = SurvivorBody.Bone(model, "Head");
            _hipsBone = SurvivorBody.Bone(model, "Hips");
        }

        // 쓰러진 사람은 내 PC에서 따로 굴린다(보이는 모습만, 규칙은 IslandField.Ragdoll과 같음). 자세까지 맞추지는 않는다.
        private SurvivorRagdoll _ragdoll;

        // 동작·손에 든 것·모델 자리가 다 정해진 뒤 부른다.
        private void TickRagdoll(float dt)
        {
            if (_ragdoll == null) return;
            bool limp = _down && Find(_carrier) == null && _deckId == 0;
            if (limp && !_ragdoll.Down)
            {
                // 물에서 쓰러졌으면 눕는 클립 그대로 둔다. 내려놓은 모델이 제자리로 다 온 뒤에 힘을 뺀다.
                bool placed = _model.localPosition == _modelPosition && _model.localRotation == _modelRotation;
                if (placed && (Field == null || !Field.InDeepWater(transform.position))) _ragdoll.Drop(Vector3.zero);
            }
            else if (!limp && _ragdoll.Down)
            {
                if (_down) _ragdoll.Cancel();
                else _ragdoll.Release();
            }
            _ragdoll.Apply(dt);
            _motion.FaintCovered = _ragdoll.Down;
        }

        private void PlaceModel(float dt)
        {
            if (_model == null) return;
            var carrier = _down ? Find(_carrier) : null;
            if (carrier != null && _headBone != null && _hipsBone != null)
            {
                // 내가 업었으면 한 프레임 늦은 내 아바타 말고 내 생존자를 따라간다.
                var root = carrier.isLocalPlayer && LocalIslandBootstrap.LocalSurvivor != null ? LocalIslandBootstrap.LocalSurvivor : carrier.transform;
                var pose = RescuePose.OnShoulders(root, _model.InverseTransformPoint(_hipsBone.position), _model.InverseTransformPoint(_headBone.position));
                _model.SetPositionAndRotation(pose.position, pose.rotation);
                return;
            }
            if (_remoteDeck != null)
            {
                var deck = _remoteDeck.transform;
                var facing = deck.rotation * Quaternion.Euler(0f, _shownDeckYaw, 0f);
                _model.SetPositionAndRotation(deck.TransformPoint(_shownDeckPoint) + facing * _modelPosition,
                    facing * _modelRotation);
                return;
            }
            if (_model.localPosition == _modelPosition && _model.localRotation == _modelRotation) return;
            float step = 1f - Mathf.Exp(-dt * LaySharpness);
            _model.localPosition = Vector3.Lerp(_model.localPosition, _modelPosition, step);
            _model.localRotation = Quaternion.Slerp(_model.localRotation, _modelRotation, step);
            if ((_model.localPosition - _modelPosition).sqrMagnitude > 1e-6f) return;
            _model.localPosition = _modelPosition;
            _model.localRotation = _modelRotation;
        }
    }
}
