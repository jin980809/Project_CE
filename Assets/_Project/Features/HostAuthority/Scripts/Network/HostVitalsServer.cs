using System.Collections.Generic;
using Mirror;
using ProjectCE.Core;
using ProjectCE.Features.Hunting;
using ProjectCE.Features.Survival;
using UnityEngine;
using Msg = ProjectCE.Features.HostAuthority.HostAuthorityMessages;

namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 방장 PC: 참가자의 생존 수치·장비 보고(B2)를 받아 믿는 값(<see cref="TrustedVitals"/>)을 갱신한다.
    /// 판정은 TrustedVitals가 하고, 여기서는 규칙(최대 회복 속도)을 섬에서 찾아 넘기고 기록만 남긴다.
    /// 지금은 관찰만: 설명 안 되는 회복은 로그로 남기고, 섬 세이브에는 믿는 값을 쓴다. 참가자 화면은 고치지 않는다.
    /// </summary>
    internal static class HostVitalsServer
    {
        /// <summary>손으로 떠 마시는 동작 한 번에 걸리는 최소 시간(초). 물가에서는 이 간격으로 반 잔씩 오를 수 있다고 본다.</summary>
        private const float HandDrinkSeconds = 1f;

        /// <summary>물가 판정 여유(m). 방장이 믿는 위치는 조금 늦을 수 있다.</summary>
        private const float WaterSlack = 3f;

        private static VitalsLimits _limits;
        private static bool _limitsKnown;
        private static IWaterMap _water;
        private static readonly List<string> Unexplained = new List<string>();

        /// <summary>섬이 열리면 방장 PC의 생존 규칙으로 최대 회복 속도를 채운다(모두 같은 빌드라 같음).</summary>
        internal static void FindRules()
        {
            if (_limitsKnown) return;
            var island = Object.FindFirstObjectByType<IslandField>();
            if (island == null) return;
            var t = island.SurvivalRules;
            float pondSip = Mathf.Max(Food.Thirst(ResourceType.PondWater), Food.Thirst(ResourceType.SeaWater)) * IslandField.HandDrinkShare;
            _limits = new VitalsLimits
            {
                HealthRegen = t.Regen * Mathf.Max(1f, t.RestHealthRegen(RestPose.Sit), t.RestHealthRegen(RestPose.Lie)) * t.SatedRegen + t.MendRate,
                StaminaRegen = t.StaminaRegen * Mathf.Max(1f, t.RestStaminaRegen(RestPose.Sit), t.RestStaminaRegen(RestPose.Lie)) * t.TorchStaminaRegen * t.SatedRegen,
                TemperatureRate = Mathf.Max(t.WarmPerSecond, t.CoolPerSecond),
                EffectDecay = Mathf.Max(1f, t.RestIllness(RestPose.Sit), t.RestIllness(RestPose.Lie)),
                HandDrinkPerSecond = Mathf.Max(0f, pondSip) / HandDrinkSeconds,
                WakeHealth = SurvivorHealth.Max * Mathf.Max(t.SoloWakeHealth, t.AllyReviveHealth),
                WakeHunger = t.RespawnHunger,
                WakeThirst = t.RespawnThirst,
                FaintSeconds = t.FaintSeconds,
            };
            _water = island.WaterMap;
            HostPlayers.HungerOf = Food.Hunger;
            HostPlayers.ThirstOf = Food.Thirst;
            HostPlayers.HealOf = Food.Heal;
            _limitsKnown = true;
        }

        internal static void Clear()
        {
            _limitsKnown = false;
            _water = null;
        }

        internal static void OnVitalsReport(NetworkConnectionToClient conn, Msg.VitalsReport msg)
        {
            var player = HostPlayers.GetOrCreate(conn.connectionId);
            if (player == null || !_limitsKnown) return; // 섬이 아직 안 열렸다. 1초 뒤 다음 보고를 받는다.
            if (msg.Restored < player.RestoreSeq) return; // 저장본을 적용하기 전에 보낸 보고
            bool host = conn is LocalConnectionToClient;
            float now = Time.unscaledTime;

            CheckWorn(conn, player, msg.Worn, msg.WornDurability, host, now);

            // 방장 자신은 판정하지 않고 그대로 믿는다(섬 세이브에 쓰려고 기억만).
            if (host)
            {
                if (msg.Vitals.IsFinite) player.Vitals.Set(msg.Vitals, now);
                return;
            }

            bool nearWater = _water != null && HostAuthorityServer.PositionOf(conn) is Vector3 at
                && _water.WaterNear(at, IslandField.HandDrinkReach + WaterSlack) != WaterKind.None;
            Unexplained.Clear();
            if (!player.Vitals.Accept(msg.Vitals, now, _limits, nearWater, Unexplained))
            {
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 생존 수치 보고를 받지 않음 (숫자가 아닌 값)");
                return;
            }
            foreach (var line in Unexplained)
                Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 방장이 모르는 회복: {line}");
        }

        // 장비: 새로 입은 것은 방장 가방 사본에 있어야 한다(입으면 가방 보고보다 수치 보고가 먼저 온다).
        // 벗은 것은 가방으로 돌아오므로 장부에 적는다(이것도 가방 보고보다 먼저 온다).
        private static void CheckWorn(NetworkConnectionToClient conn, HostPlayer player, int[] worn, int[] durability, bool host, float now)
        {
            var was = player.Worn;
            var wasDurability = player.WornDurability;
            player.Worn = worn != null ? (int[])worn.Clone() : null;
            player.WornDurability = durability != null ? (int[])durability.Clone() : null;
            if (host || was == null || worn == null) return;
            int count = Mathf.Max(was.Length, worn.Length);
            for (int i = 0; i < count; i++)
            {
                int before = i < was.Length ? was[i] : -1;
                int after = i < worn.Length ? worn[i] : -1;
                int left = wasDurability != null && i < wasDurability.Length ? wasDurability[i] : 0;
                int leftNow = durability != null && i < durability.Length ? durability[i] : 0;
                // 종류는 같아도 더 닳은 것으로 갈아 신었으면 덜 닳은 것이 가방으로 돌아온다.
                // 1만 줄었으면 걸어서 닳은 것이다(1 닳을 때마다 바로 보고하므로). 장부에 적지 않는다.
                if (before == after && leftNow >= left - 1) continue;
                if (before >= 0) player.GrantUsed((ResourceType)before, 1, now, left);
                if (before == after) continue;
                if (after >= 0 && player.BagKnown && player.Bag.Count((ResourceType)after) < 1)
                    Debug.Log($"[HostAuthority] 접속 {conn.connectionId} 가방에 없는 장비를 입음: {(ResourceType)after}");
            }
        }
    }
}
