using System;
using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Escape
{
    /// <summary>
    /// 기장에게 넣은 연료통 개수와 연료통 부탁의 창구(G-01 연료통, 기장 급유).
    /// 내 생존자(<see cref="FuelCarrier"/>)는 Request로 부탁만 한다. 혼자면 바로 적용하고, 멀티면 <see cref="Net"/>이 방장에게 보내
    /// 방장이 판정한 결과를 모든 PC가 Apply로 적용한다. 그래서 이 기능은 네트워크를 모른다.
    /// 저장(12-10): 처음 준 통 번호와 옮겨진 통 상태를 월드 저장본에 담는다(<see cref="EscapeSaveSection"/>). 단계는 통 상태로 다시 계산된다.
    /// 엔딩(12-10): 탈출·수리 단계는 리터가 아니라 기장에게 넣은(Used) 통 개수로 정한다. 통 상태는 이미 모든 PC가 맞추므로
    /// 늦게 들어온 사람도 같은 단계가 된다. 떠나기는 방장만 고를 수 있고, 결과(성공·실패)를 모든 PC에 알린다.
    /// </summary>
    public static class EscapeFuel
    {
        /// <summary>
        /// 기장에게 처음 준 통의 번호(아직 없으면 -1). 자연배치 통이어도 이 통은 탈출 개수에 센다(GDD 4-1). 방장이 정한 순서를 모든 PC가 따른다.
        /// </summary>
        public static int FirstCan { get; private set; } = -1;

        /// <summary>기장에게 넣은 연료통 개수. 세지 않는 자연배치 통(<see cref="FuelCan.Counts"/>)은 뺀다.</summary>
        public static int CansPoured
        {
            get
            {
                int count = 0;
                foreach (var can in FuelCan.All)
                    if (can != null && can.Counts && can.State == FuelCanState.Used) count++;
                return count;
            }
        }

        /// <summary>탈출할 만큼 넣었음(필요 개수 이상).</summary>
        public static bool Ready => CansPoured >= EscapeTuning.Current.RequiredCans;

        /// <summary>비행기 수리 단계(넣은 통 개수로 정함).</summary>
        public static PlaneStage Stage
        {
            get
            {
                var t = EscapeTuning.Current;
                int cans = CansPoured;
                if (cans >= t.RepairedCans) return PlaneStage.Repaired;
                return cans >= t.RepairStartCans ? PlaneStage.Repairing : PlaneStage.Damaged;
            }
        }

        /// <summary>떠나기를 고를 수 있는 사람(혼자면 나, 멀티면 방장).</summary>
        public static bool IsHost => Net == null || Net.IsHost;

        /// <summary>떠나는 중(페이드·결과 문구). 그동안 다시 떠날 수 없다.</summary>
        public static bool Departing { get; internal set; }

        /// <summary>내 자리 번호. 혼자면 0, 멀티면 LocalMulti가 정한다.</summary>
        public static int LocalSlot { get; set; }

        /// <summary>멀티일 때만 있음(LocalMulti가 넣음).</summary>
        public static IEscapeFuelNet Net { get; set; }

        /// <summary>방장: 저장본으로 통 상태를 통째로 바꿨다. 멀티는 참가자 모두에게 다시 알린다(LocalMulti).</summary>
        public static event Action Restored;

        internal static void RaiseRestored() => Restored?.Invoke();

        /// <summary>누가 기장에게 연료를 부었다(부은 통, 부은 사람 자리). 모든 PC에서 불린다.</summary>
        public static event Action<FuelCan, int> Poured;

        public static FuelCan Find(int index)
        {
            foreach (var can in FuelCan.All)
                if (can != null && can.Index == index) return can;
            return null;
        }

        /// <summary>내가 들고 있는 통(없으면 null).</summary>
        public static FuelCan CarriedByMe()
        {
            foreach (var can in FuelCan.All)
                if (can != null && can.State == FuelCanState.Carried && can.CarrierSlot == LocalSlot) return can;
            return null;
        }

        /// <summary>새 섬을 열었을 때.</summary>
        internal static void ResetIsland()
        {
            FirstCan = -1;
            Departing = false;
        }

        // ---- 부탁 (내 생존자) ----

        public static void RequestPickUp(FuelCan can)
        {
            if (can == null || can.State != FuelCanState.Resting) return;
            if (Net != null) Net.RequestPickUp(can.Index);
            else ApplyPickUp(can.Index, LocalSlot);
        }

        public static void RequestPutDown(FuelCan can, Vector3 ground, float yaw)
        {
            if (can == null || can.State != FuelCanState.Carried) return;
            var deck = MovingDecks.Under(ground);
            if (Net != null)
            {
                // 뗏목은 PC마다 자리가 조금 달라, 뗏목 위면 뗏목 기준 자리로 보낸다.
                if (deck != null && deck.DeckId != 0)
                    Net.RequestPutDown(can.Index, deck.Deck.InverseTransformPoint(ground), yaw - deck.Deck.eulerAngles.y, deck.DeckId);
                else Net.RequestPutDown(can.Index, ground, yaw, 0);
            }
            else ApplyRest(can.Index, ground, yaw);
        }

        public static void RequestPour(FuelCan can)
        {
            if (can == null || can.State != FuelCanState.Carried) return;
            if (Net != null) Net.RequestPour(can.Index);
            else ApplyPour(can.Index, LocalSlot);
        }

        // ---- 적용 (혼자면 바로, 멀티면 방장 판정 뒤 모든 PC) ----

        public static void ApplyPickUp(int index, int slot) => Find(index)?.SetCarried(slot);

        /// <summary>deckId가 0이 아니면 ground·yaw는 그 뗏목 기준이다.</summary>
        public static void ApplyRest(int index, Vector3 ground, float yaw, long deckId = 0)
        {
            var can = Find(index);
            if (can == null) return;
            if (deckId != 0) can.SetOnDeck(deckId, ground, yaw);
            else can.SetResting(ground, yaw);
        }

        public static void ApplyPour(int index, int slot)
        {
            var can = Find(index);
            if (can != null) can.SetUsed();
            if (FirstCan < 0) FirstCan = index;
            Poured?.Invoke(can, slot);
        }

        /// <summary>방장: 떠나기. 지금 넣은 통이 필요 개수 이상이면 성공. 방장이 아니면 아무것도 하지 않는다.</summary>
        public static void RequestDepart()
        {
            if (!IsHost || Departing) return;
            bool success = Ready;
            // 저장본에 적어 두면 섬에서 나갈 때 올라가 섬 목록에 「탈출함」으로 보인다(12-22).
            // 그리고 여기서 저장을 끝낸다: 결과 화면을 보는 동안 섬에서 일어난 일은 남기지 않는다(GDD 4-2 탈출 직전 시점으로 저장).
            if (success)
            {
                WorldSaveRunner.Current?.Session?.MarkEscaped();
                WorldSaveRunner.Current?.SaveOnLeave();
            }
            if (Net != null) Net.BroadcastDepart(success);
            ApplyDepart(success);
        }

        /// <summary>떠나기 결과를 적용(모든 PC). 페이드와 결과 문구는 <see cref="EscapeEnding"/>이 맡는다.</summary>
        public static void ApplyDepart(bool success)
        {
            if (Departing) return;
            Departing = true;
            EscapeEnding.Play(success);
        }

        /// <summary>늦게 들어온 사람: 이미 쓰인 통을 기장 대사 없이 없앤다.</summary>
        public static void ApplyUsedSilently(int index) => Find(index)?.SetUsed();

        /// <summary>통을 섬 생성이 놓은 처음 자리로 돌린다(저장본 되살리기).</summary>
        public static void ApplyHome(int index) => Find(index)?.ResetHome();

        /// <summary>처음 준 통을 저장본·방장 것으로 맞춘다. 없으면 -1.</summary>
        public static void ApplyFirstCan(int index) => FirstCan = index;

        // ---- 물 ----

        // 이보다 깊은 물에서는 서 있을 수 없다(IslandField의 헤엄 시작 깊이). 통은 이만큼(m) 잠겨서 뜬다.
        private const float FloatDepth = 1.25f, FloatDraft = .22f;

        /// <summary>통을 내려놓을 자리를 물에 맞춘다: 헤엄쳐야 하는 깊이면 물 위에 뜬 높이로 올린다.</summary>
        public static Vector3 Settle(Vector3 ground)
        {
            var water = EscapeWorld.Water;
            if (water == null) return ground;
            if (!water.TryGetPondColumn(ground, out float surface, out float depth) && !water.TryGetWaterColumn(ground, out surface, out depth)) return ground;
            if (depth >= FloatDepth && ground.y < surface - FloatDraft) ground.y = surface - FloatDraft;
            return ground;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            FirstCan = -1;
            LocalSlot = 0;
            Net = null;
            Poured = null;
            Restored = null;
            Departing = false;
        }
    }
}
