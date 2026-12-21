using System;
using System.Collections.Generic;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 동료 구조(H-03, 통합기획서 5-3 "동료가 업어서 거점으로 옮긴 뒤 소생시킨다").
    // - 쓰러진 동료 앞에서 [E]: 업는다. 업은 동안 느려지고(SurvivalTuning.CarryAllySpeed) 달리기·점프·조준·퀵슬롯은 쓰지 못한다.
    // - 업은 채 [E]: 내려놓는다. 업은 사람이 기절하거나 나가면 저절로 내려놓는다(방장이 정함).
    // - 쓰러진 동료 앞에서 [E 길게]: 치료 동작(IP_healing_torso)으로 깨운다. 떼거나 움직이거나 맞으면 처음부터.
    //   거점 안이면 HP를 넉넉히(AllyReviveHealth), 쓰러진 자리면 적게(AllyFieldReviveHealth) 받는다(12-17 플레이테스트).
    // - 물에서는 업기·깨우기 모두 못 한다. 헤엄치다 쓰러지면 바로 거점에서 깨어나고(재료를 잃음), 업은 채 물에 들어가면 동료를 내려놓는다(12-17).
    // - 서 있는 동료가 있으면 기절해도 저절로 깨어나지 않고 기다린다. 60초(SurvivalTuning.AllyRescueSeconds) 안에
    //   구조되지 않으면 혼자 기절했을 때처럼 재료·음식을 잃고 거점에서 깨어난다(12-14 결정). 업혀 있거나 깨우는 중에는 시간이 멈춘다.
    // - 모두 쓰러졌거나 혼자면 예전처럼 깨어난다(WakeAtBase).
    //   전원 기절 롤백(H-04)이 생기면 "모두 쓰러짐"이 그쪽으로 갈라진다.
    // 네트워크는 모른다. 로컬 멀티(NetworkSurvivor)가 SetAllies로 동료를 알려 주고, 아래 이벤트를 방장에게 보낸다.
    public sealed partial class IslandField
    {
        const float RescueReach = 1.6f, RescueReachHeight = 1.2f;
        // 내려놓을 때 업은 사람 앞으로 이만큼(m). 벽이 있으면 그 앞에서 멈춘다.
        const float LayDownAhead = .8f;

        /// <summary>이 동료(번호)를 업으려 한다.</summary>
        public event Action<uint> CarryRequested;
        /// <summary>업고 있는 동료를 내려놓으려 한다.</summary>
        public event Action LayDownRequested;
        /// <summary>이 동료(번호)를 깨우기 시작했다.</summary>
        public event Action<uint> ReviveStarted;
        /// <summary>이 동료(번호)를 깨우는 동작을 끝까지 했다.</summary>
        public event Action<uint> ReviveFinished;

        readonly List<RescueAlly> allies = new List<RescueAlly>();
        uint myRescueId, myCarrier;
        RescueAlly? nearAlly;
        bool allyHeld, reviving, wasCarried, wakeAlone, awaitingRescue;
        float rescueLeft;
        uint reviveId;
        float reviveTime;
        int reviveHits;
        // 마지막으로 업혀 있던 자리(업은 사람의 발 위치와 앞쪽).
        Vector3 carrierFeet, carrierAhead;

        /// <summary>처음 선 자리. 쉼터를 짓기 전에는 여기가 거점이다(K03).</summary>
        public Vector3 StartPoint => spawnPoint;

        /// <summary>동료 업기·깨우기를 할 수 있는 거리(m). 방장 판정이 여유를 더해 쓴다.</summary>
        public const float RescueRange = RescueReach;

        /// <summary>로컬 멀티: 내 번호, 나를 업은 사람(0이면 없음), 다른 참가자들. 혼자면 부르지 않는다.</summary>
        public void SetAllies(uint myId, uint carrier, List<RescueAlly> list)
        {
            myRescueId = myId;
            myCarrier = carrier;
            allies.Clear();
            if (list != null) allies.AddRange(list);
        }

        bool AllyStanding
        {
            get
            {
                foreach (var ally in allies)
                    if (!ally.Down) return true;
                return false;
            }
        }

        bool TryAlly(uint id, out RescueAlly found)
        {
            foreach (var ally in allies)
                if (ally.Id == id && ally.Root != null)
                {
                    found = ally;
                    return true;
                }
            found = default;
            return false;
        }

        /// <summary>기절한 채 동료에게 업혀 있으면 true.</summary>
        bool Carried => myCarrier != 0 && Health.Fainted && TryAlly(myCarrier, out _);

        // 기절 시간을 멈출지 정한다(UpdateFaint에서). 한 번 "모두 쓰러짐"이 되면 깨어날 때까지 그대로 간다.
        // 그러지 않으면 먼저 깨어난 사람 때문에 나머지가 다시 기다리게 된다.
        void UpdateFaintWait()
        {
            if (!Health.Fainted)
            {
                wakeAlone = false;
                awaitingRescue = false;
                return;
            }
            if (!wakeAlone && AllyStanding)
            {
                if (!awaitingRescue)
                {
                    awaitingRescue = true;
                    rescueLeft = Vitals.Tuning.AllyRescueSeconds;
                }
                else if (!Carried && !BeingRevived) rescueLeft -= Time.deltaTime;
                // 0이 되면 WakeDue가 켜져 UpdateFaint가 거점에서 깨운다.
                Health.SetFaintLeft(rescueLeft);
                return;
            }
            // 기다리던 동료마저 쓰러지거나 나갔다: 남은 구조 시간 대신 짧은 기절 시간을 센다.
            if (awaitingRescue) Health.SetFaintLeft(Vitals.Tuning.FaintSeconds);
            awaitingRescue = false;
            wakeAlone = true;
        }

        // 거점에 누운 나를 동료가 바로 옆에서 깨우고 있는지. 깨우는 도중에 시간이 다 되어 거점으로 옮겨지지 않게 한다.
        bool BeingRevived
        {
            get
            {
                const float near = RescueReach * 2;
                foreach (var ally in allies)
                    if (ally.Tending && FlatGap(ally.Position, _player.position) < near * near) return true;
                return false;
            }
        }

        // UpdateTent보다 먼저: 쓰러진 동료가 앞에 있으면 E는 구조가 가져간다(PlayerFocus.InteractTaken).
        void UpdateRescue(float dt)
        {
            nearAlly = null;
            PlayerFocus.AllyTargeted = false;
            if (Carried)
            {
                reviving = false;
                SetAllyHeld(false);
                RideCarrier();
                return;
            }
            if (wasCarried) LeaveCarrier();
            if (Health.Fainted || allies.Count == 0)
            {
                reviving = false;
                SetAllyHeld(false);
                return;
            }

            bool carrying = false;
            foreach (var ally in allies)
                if (ally.Down && ally.Carrier == myRescueId) carrying = true;
            SetAllyHeld(carrying);

            if (reviving)
            {
                TickRevive(dt);
                return;
            }
            bool free = Application.isFocused && !PlayerFocus.CursorWanted && !Stunned && !ActionBusy;
            if (carrying)
            {
                // 업은 채 물에 들어가면 내려놓는다(물에서는 업을 수 없음). 내려놓인 동료는 바로 거점에서 깨어난다(UpdateFaint).
                if (swimming)
                {
                    if (!carryDropSent)
                    {
                        carryDropSent = true;
                        LayDownRequested?.Invoke();
                        camp.Notify("물에서는 동료를 업을 수 없어요");
                    }
                    return;
                }
                carryDropSent = false;
                if (free && HuntInput.RescueTapped) LayDownRequested?.Invoke();
                return;
            }
            carryDropSent = false;
            // 물에서는 업기·깨우기를 하지 않는다(12-17).
            if (!free || swimming || PlayerFocus.FuelCanHeld || Resting || Picking || butchering || treating || MovementLocked || aiming
                || Climbing || Airborne) return;
            nearAlly = NearestDownAlly();
            if (!nearAlly.HasValue) return;
            PlayerFocus.AllyTargeted = true;
            if (HuntInput.RescueHoldStarted) StartRevive(nearAlly.Value);
            else if (HuntInput.RescueTapped) CarryRequested?.Invoke(nearAlly.Value.Id);
        }

        // 업은 채 물에 들어가 내려놓기를 한 번만 보냈는지(방장 답이 올 때까지 매 프레임 보내지 않게).
        bool carryDropSent;

        RescueAlly? NearestDownAlly()
        {
            RescueAlly? best = null;
            float bestGap = RescueReach * RescueReach;
            foreach (var ally in allies)
            {
                if (!ally.Down || ally.Carrier != 0 || ally.Root == null) continue;
                if (Mathf.Abs(ally.Position.y - _player.position.y) > RescueReachHeight) continue;
                float gap = FlatGap(ally.Position, _player.position);
                if (gap >= bestGap || !Facing(ally.Position)) continue;
                bestGap = gap;
                best = ally;
            }
            return best;
        }

        void SetAllyHeld(bool held)
        {
            if (held && !allyHeld)
            {
                // 두 손으로 업으므로 손에 든 것은 넣는다(연료통과 같음).
                heldItem?.PutAway();
                if (aiming) SetAiming(false);
                rest = RestPose.None;
            }
            allyHeld = held;
            PlayerFocus.AllyHeld = held;
        }

        // ---- 깨우기

        void StartRevive(RescueAlly ally)
        {
            heldItem?.PutAway();
            reviving = true;
            reviveId = ally.Id;
            reviveTime = 0;
            reviveHits = Health.Hits;
            ReviveStarted?.Invoke(ally.Id);
        }

        void TickRevive(float dt)
        {
            bool ready = TryAlly(reviveId, out var ally) && ally.Down && ally.Carrier == 0;
            if (!ready || !HuntInput.RescueHeld || HuntInput.MovePressed || PlayerFocus.CursorWanted || !Application.isFocused
                || Health.Hits != reviveHits || stunned > 0 || Pinned || swimming)
            {
                reviving = false;
                return;
            }
            PlayerFocus.AllyTargeted = true;
            var to = ally.Position - _player.position;
            to.y = 0;
            if (to.sqrMagnitude > 1e-4f)
                _player.rotation = Quaternion.RotateTowards(_player.rotation, Quaternion.LookRotation(to), dt * 540);
            reviveTime += dt;
            if (reviveTime < Vitals.Tuning.AllyReviveSeconds) return;
            reviving = false;
            ReviveFinished?.Invoke(reviveId);
        }

        /// <summary>동료가 나를 깨웠다. 그 자리에서 일어나고 가방은 그대로다. atBase가 아니면(쓰러진 자리) HP를 적게 받는다.</summary>
        public void ReviveByAlly(string rescuer, bool atBase = true)
        {
            if (!Health.Fainted) return;
            Vitals.ReviveByAlly(atBase);
            knock = Vector3.zero;
            stunned = 0;
            ClearPin();
            hungerStage = Vitals.HungerNoticeStage;
            wasFainted = false;
            wakeAlone = false;
            awaitingRescue = false;
            camp.Notify(rescuer + " 님이 깨워 줬어요");
        }

        // ---- 업혀 있는 동안

        void RideCarrier()
        {
            if (!TryAlly(myCarrier, out var carrier)) return;
            wasCarried = true;
            carrierFeet = carrier.Root.position;
            carrierAhead = carrier.Root.forward;
            var hips = SelfHips();
            var head = SelfHead();
            if (hips == null || head == null)
            {
                TeleportPlayer(carrierFeet);
                return;
            }
            var pose = RescuePose.OnShoulders(carrier.Root, _player.InverseTransformPoint(hips.position), _player.InverseTransformPoint(head.position));
            TeleportPlayer(pose.position);
            _player.rotation = pose.rotation;
        }

        // 업은 사람 발밑에서 앞으로 밀어 놓는다(벽·바위에 막히면 그 앞에 멈춤). 높이는 중력이 맞춘다.
        void LeaveCarrier()
        {
            wasCarried = false;
            TeleportPlayer(carrierFeet + Vector3.up * .05f);
            carrierAhead.y = 0;
            if (carrierAhead.sqrMagnitude > 1e-4f) body.Move(carrierAhead.normalized * LayDownAhead);
        }

        // ---- 안내

        // 가운데 기절 상자(UI 시안 22)에 보낼 내용. UI 기능이 Core FaintScreen으로 읽는다.
        FaintScreen.Info FaintInfo()
        {
            if (this == null || Health == null || !Health.Fainted) return default;
            string state = Carried && TryAlly(myCarrier, out var carrier) ? carrier.Name + " 님이 업고 있어요"
                : awaitingRescue && BeingRevived ? "동료가 깨우는 중"
                : awaitingRescue ? "동료 구조 대기"
                : WakePlaceName + "에서 깨어나는 중";
            return new FaintScreen.Info
            {
                Active = true,
                State = state,
                SecondsLeft = BeingRevived ? 0 : Health.FaintLeft,
                Rescue = awaitingRescue,
                Note = awaitingRescue ? "시간 안에 동료가 깨워 주지 않으면 재료·음식을 잃고 거점에서 깨어나요" : "들고 있던 재료·음식은 잃고 장비는 남아요",
            };
        }

        string FaintLine()
        {
            if (Carried && TryAlly(myCarrier, out var carrier)) return carrier.Name + " 님이 업고 있어요 (깨울 수 있는 시간 " + Mathf.CeilToInt(Health.FaintLeft) + "초, 업힌 동안 멈춤)";
            if (awaitingRescue && BeingRevived) return "동료가 깨우고 있어요…";
            if (awaitingRescue) return "기절했어요… " + Mathf.CeilToInt(Health.FaintLeft) + "초 안에 동료가 깨워 주지 않으면 재료·음식을 잃고 " + WakePlaceName + "에서 깨어나요";
            return "기절했어요… " + Mathf.CeilToInt(Health.FaintLeft) + "초 뒤 " + WakePlaceName + "에서 깨어납니다 (재료·음식을 잃고 장비는 남아요)";
        }

        string RescueHint()
        {
            if (reviving) return "동료를 깨우는 중 " + Mathf.RoundToInt(100 * Mathf.Clamp01(reviveTime / Vitals.Tuning.AllyReviveSeconds)) + "%";
            if (allyHeld) return "[E] 동료 내려놓기";
            if (!nearAlly.HasValue) return null;
            var ally = nearAlly.Value;
            return ally.AtBase
                ? "[E 길게] " + ally.Name + " 님 깨우기   [E] 업기"
                : "[E 길게] " + ally.Name + " 님 깨우기 (HP 적게)   [E] 업기 (거점에서 깨우면 HP 넉넉히)";
        }

        void ClearRescue()
        {
            PlayerFocus.AllyHeld = false;
            PlayerFocus.AllyTargeted = false;
        }
    }
}
