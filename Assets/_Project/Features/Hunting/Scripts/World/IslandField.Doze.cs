using System;
using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 피로가 가득 차면 그 자리에서 잠든다(12-31 플레이테스트).
    // - SurvivalTuning.DozeSeconds 동안 아무것도 못 하고 누워 있다. 기절이 아니라 체력·가방·허리의 짐승은 그대로다.
    // - 맞으면 바로 깨고, 동료가 앞에서 [E]를 눌러 깨울 수도 있다. 어떻게 깨든 피로는 절반이 남아 침대에서 자지 않으면 다시 잠든다.
    // - 물에 있거나 사다리·뗏목·공중이면 벗어날 때까지 미룬다(자다가 익사하거나 떨어지지 않게). 그동안 스태미나는 모두 막혀 있다.
    public sealed partial class IslandField
    {
        // 화면이 어두워지고 밝아지는 데 걸리는 시간(초)과 가장 어두운 정도. 다가오는 짐승은 어렴풋이 보인다.
        const float DozeFadeSeconds = 1.2f, DozeDark = .8f;

        /// <summary>잠든 이 동료(번호)를 깨우려 한다.</summary>
        public event Action<uint> WakeRequested;

        bool dozing, sleepyTold;
        float dozeTime, dozeDark;
        int dozeHits;
        RescueAlly? nearSleeper;

        /// <summary>피로에 지쳐 그 자리에서 잠들어 있는지. 로컬 멀티가 읽어 동료에게 알린다.</summary>
        public bool Dozing => dozing;

        // UpdateFaint 바로 뒤에서 부른다.
        void UpdateDoze(float dt)
        {
            dozeDark = Mathf.MoveTowards(dozeDark, dozing ? DozeDark : 0, dt / DozeFadeSeconds);
            if (Health.Fainted)
            {
                // 피로가 가득한 채 쓰러졌다가 동료가 깨워 주자마자 다시 잠들지 않게 한다.
                if (dozing || Vitals.WornOut) Vitals.WakeFromDoze();
                dozing = false;
                return;
            }
            if (dozing)
            {
                dozeTime += dt;
                if (Health.Hits != dozeHits) StopDoze("아파서 잠이 깼어요");
                else if (Pinned || swimming) StopDoze(null);
                else if (dozeTime >= Vitals.Tuning.DozeSeconds) StopDoze("잠깐 졸았어요. 침대에서 자야 피로가 다 풀려요");
                return;
            }
            bool sleepy = Vitals.Fatigue >= Vitals.Tuning.FatigueWarn;
            if (sleepy && !sleepyTold) camp.Notify("너무 졸려요. 침대에서 자지 않으면 그 자리에서 잠들어요");
            sleepyTold = sleepy;
            if (Vitals.WornOut && CanDozeHere) StartDoze();
        }

        // 줍기·불 피우기 같은 한 번 동작은 끝까지 하게 두고 그 뒤에 잠든다(도중에 끊으면 물건이 어중간하게 남는다).
        bool CanDozeHere => !InBed && !swimming && !Wading && !Airborne && !Climbing && ridingRaft == null && !Pinned && !Picking
            && !ActionBusy && !GimmickCutscene.Playing;

        void StartDoze()
        {
            dozing = true;
            dozeTime = 0;
            dozeHits = Health.Hits;
            // 작업(제작·건설·벌목)은 다른 기능이라 Core로 알려 멈추게 한다.
            PlayerFocus.RequestCancelWork();
            butchering = false;
            treating = false;
            reviving = false;
            rest = RestPose.None;
            if (aiming) SetAiming(false);
            if (allyHeld) LayDownRequested?.Invoke();
            if (PlayerFocus.FuelCanHeld) FuelCanRelease.DropMine?.Invoke();
            heldItem?.PutAway();
            camp.Notify("너무 지쳐서 잠들었어요");
        }

        void StopDoze(string message)
        {
            dozing = false;
            Vitals.WakeFromDoze();
            if (message != null) camp.Notify(message);
        }

        /// <summary>동료가 나를 흔들어 깨웠다. 로컬 멀티가 부른다.</summary>
        public void WakeByAlly(string friend)
        {
            if (dozing) StopDoze(friend + " 님이 깨워 줬어요");
        }

        // 쓰러진 동료가 없을 때 UpdateRescue가 부른다: 앞에 잠든 동료가 있으면 E로 깨운다.
        void OfferWake()
        {
            float bestGap = RescueReach * RescueReach;
            foreach (var ally in allies)
            {
                if (!ally.Dozing || ally.Down || ally.Root == null) continue;
                if (Mathf.Abs(ally.Position.y - _player.position.y) > RescueReachHeight) continue;
                float gap = FlatGap(ally.Position, _player.position);
                if (gap >= bestGap || !Facing(ally.Position)) continue;
                bestGap = gap;
                nearSleeper = ally;
            }
            if (!nearSleeper.HasValue) return;
            PlayerFocus.AllyTargeted = true;
            if (HuntInput.RescueTapped) WakeRequested?.Invoke(nearSleeper.Value.Id);
        }

        void DrawDozeDark()
        {
            if (dozeDark <= 0 || Event.current.type != EventType.Repaint) return;
            var before = GUI.color;
            GUI.color = new Color(.01f, .015f, .04f, dozeDark);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = before;
        }

        // ---- 작업 스태미나(12-31). 벌목·채굴·삽질·건설은 HuntingWorker가, 손질은 UpdateButcher가 부른다.

        internal const string TiredLine = "지쳤어요. 잠깐 쉬었다가 하세요";

        /// <summary>지쳐서 힘쓰는 일을 할 수 없는지. 골절은 달리기만 막고 일은 할 수 있어 Usable을 쓰지 않는다.</summary>
        internal bool WorkTired => Stamina.Exhausted;

        /// <summary>도구를 한 번 찍은 만큼 스태미나를 쓴다.</summary>
        internal void SpendWorkStrike() => Stamina.Spend(Vitals.Tuning.WorkStrikeStamina);

        /// <summary>손질·건설처럼 이어지는 일을 dt초 한 만큼 쓴다. 자리로 걸어가는 동안은 쓰지 않는다.</summary>
        internal void SpendSteadyWork(float dt)
        {
            if (!spotActive) Stamina.Spend(Vitals.Tuning.WorkSteadyStamina * dt);
        }

        internal void HoldWorkStamina() => Stamina.HoldRegen();
    }
}
