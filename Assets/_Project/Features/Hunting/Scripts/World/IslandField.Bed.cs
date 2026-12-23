using ProjectCE.Core;
using ProjectCE.Features.Survival;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 침대에 눕기와 자고 아침 맞기(12-23). Z는 앉기 전용이라(12/8) 눕기는 침대(LieSpot)에서 E로 한다.
    // - 침대 가장자리 근처에서 [E]: 침대 위로 옮겨 눕는다(RestPose.Lie → 병 3배·회복 2배, 피로는 SurvivalTuning.BedRecoverSeconds에 걸쳐 풀림).
    // - [Z]·이동 키·맞기·기절 등으로 일어나면(UpdateRest가 rest를 푼다) 침대 위에서 그대로 몸을 일으킨다. 언제든 누울 수 있고 맞을 때만 깬다.
    // - 밤에 누워 있으면 자는 것이다. 화면이 서서히 어두워지고, 모두 자면 아침이 된다(NightSleep). 멀티에서는 방장이 넘긴다(LocalBedSync).
    // - 자다가 아침이 되면 일어나며 피로·출혈·중독이 없어진다(골절·체력은 그대로).
    public sealed partial class IslandField
    {
        // 화면이 어두워지고 밝아지는 데 걸리는 시간(초). 남을 기다리는 동안은 WaitDark까지만 어두워진다.
        const float DarkenSeconds = 3.5f, BrightenSeconds = 2.5f, WaitDark = .6f;
        // 누운 동안의 몸(캡슐) 높이. 서 있는 높이 그대로면 낮은 천장에 닿아 침대에서 밀려난다.
        const float LyingHeight = .7f;
        // 누운 자리에서 이보다 멀리 있으면 이미 다른 곳으로 옮겨진 것이라(되돌리기 등) 눕기 전 자리로 끌어오지 않는다.
        const float BedDrift = 2f;

        LieSpot nearBed, bedIn;
        bool inBed, asleep;
        Vector3 bedExit, bedPoint;
        float sleptFor;

        /// <summary>침대에 누워 있으면 true.</summary>
        internal bool InBed => inBed && rest == RestPose.Lie;

        // UpdateRest 바로 뒤에서: 누워 있으면 일어났는지 보고 나오고, 아니면 가까운 침대를 찾아 E를 받는다.
        void UpdateBed()
        {
            nearBed = null;
            if (inBed)
            {
                // 침대가 철거되었거나(null) 방장이 다른 사람 자리라고 알려 오면 일어난다.
                bool evicted = bedIn != null && bedIn.Evicted;
                if (rest == RestPose.Lie && bedIn != null && !evicted) return;
                if (evicted) camp.Notify("다른 사람이 누워 있어요");
                LeaveBed(evicted);
                return;
            }
            bool free = Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.HandsFull && !Resting && !swimming
                && !Health.Fainted && !Picking && !butchering && !treating && !MovementLocked && !Stunned
                && !aiming && !Airborne && !ActionBusy;
            if (!free) return;
            nearBed = NearestBed(out var edge);
            if (nearBed == null) return;
            bedOffer.Show(edge);
            if (!bedOffer.Wins || !HuntInput.InteractTapped) return;
            EnterBed(nearBed);
            HuntInput.ConsumeInteract();
        }

        LieSpot NearestBed(out Vector3 front)
        {
            LieSpot best = null;
            front = default;
            var pick = new InteractPick();
            var feet = _player.position;
            foreach (var spot in LieSpot.All)
            {
                if (spot == null || spot.Taken || !spot.TryGetComponent<BoxCollider>(out var box)) continue;
                var b = box.bounds;
                if (feet.y < b.min.y - 1f || feet.y > b.max.y + .5f) continue;
                // 침대 가장자리까지의 평면 거리.
                var edge = box.ClosestPoint(new Vector3(feet.x, b.center.y, feet.z));
                float gap = FlatGap(edge, feet);
                if (gap > spot.Reach * spot.Reach || !Facing(edge, gap) || !pick.Take(edge, gap)) continue;
                best = spot;
                front = edge;
            }
            return best;
        }

        void EnterBed(LieSpot spot)
        {
            if (aiming) SetAiming(false);
            bedExit = _player.position;
            bedPoint = spot.LiePoint;
            SetBodyHeight(LyingHeight);
            TeleportPlayer(bedPoint);
            _player.rotation = spot.LieRotation;
            rest = RestPose.Lie;
            restHits = Health.Hits;
            spot.Evicted = false;
            bedIn = LieSpot.Mine = spot;
            inBed = true;
        }

        // 침대 위에서 그대로 일어난다(12-23 사용자: 침대 옆이 아니라 침대에서 일어나게). 앉았다 일어서는 클립이 거기서 돌고, 걸으면 내려온다.
        // 다른 사람이 누워 있거나 천장이 낮아 침대 위에 설 수 없을 때만 눕기 전 자리로 나온다.
        void LeaveBed(bool evicted)
        {
            bool stepOut = evicted || !RoomToStand();
            rest = RestPose.None;
            inBed = false;
            bedIn = LieSpot.Mine = null;
            SetBodyHeight(BodyHeight);
            if (!stepOut || (_player.position - bedPoint).sqrMagnitude > BedDrift * BedDrift) return;
            var outward = bedExit - _player.position;
            outward.y = 0;
            TeleportPlayer(bedExit);
            if (outward.sqrMagnitude > 1e-4f) _player.rotation = Quaternion.LookRotation(outward);
        }

        // 누운 자리 위로 선 키만큼 비었는지. 구가 자기 몸 안에서 출발하므로 자기 캡슐에는 걸리지 않는다.
        bool RoomToStand()
        {
            const float From = .35f, Radius = .25f;
            return !Physics.SphereCast(_player.position + Vector3.up * From, Radius, Vector3.up, out var hit, BodyHeight - From - Radius, standMask, QueryTriggerInteraction.Ignore)
                || hit.transform.IsChildOf(_player);
        }

        void SetBodyHeight(float height)
        {
            body.height = height;
            body.center = Vector3.up * (height * .5f + BodySkin);
        }

        // 매 프레임: 자는 중인지, 아침이 왔는지, 화면이 얼마나 어두운지.
        void UpdateSleep(float dt)
        {
            bool night = WorldClock.Running && WorldClock.IsNight;
            bool lying = InBed && bedIn != null && !Health.Fainted;
            if (asleep && !night && lying) WakeInMorning();
            asleep = NightSleep.Mine = lying && night && rest == RestPose.Lie;
            if (!NightSleep.Shared)
            {
                NightSleep.Needed = 1;
                NightSleep.Asleep = asleep ? 1 : 0;
                sleptFor = asleep ? sleptFor + dt : 0f;
                if (sleptFor >= NightSleep.SkipSeconds)
                {
                    // 아침 저장(WorldSaveRunner)이 회복한 뒤의 모습을 담도록 같은 프레임에 일으킨다.
                    NightSleep.Dawn();
                    WakeInMorning();
                    asleep = NightSleep.Mine = false;
                    sleptFor = 0f;
                }
            }
            float dark = !asleep ? 0f : NightSleep.Everyone ? 1f : WaitDark;
            NightSleep.Dark = Mathf.MoveTowards(NightSleep.Dark, dark, dt / (dark > NightSleep.Dark ? DarkenSeconds : BrightenSeconds));
        }

        void WakeInMorning()
        {
            Vitals.WakeRested();
            // 일어서기는 다음 UpdateBed가 한다(rest가 풀린 것을 보고 침대에서 나온다).
            rest = RestPose.None;
            camp.Notify("아침이에요. 푹 자고 일어났어요");
        }

        string BedHint() => nearBed == null || !bedOffer.Wins ? null
            : WorldClock.Running && WorldClock.IsNight ? "[E] 침대에서 자기" : "[E] 침대에 눕기";
    }
}
