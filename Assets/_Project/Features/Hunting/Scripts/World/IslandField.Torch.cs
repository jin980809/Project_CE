using ProjectCE.Core;
using UnityEngine;

namespace ProjectCE.Features.Hunting
{
    // 땅에 세우거나 벽에 거는 횃불(12-14 사용자 요청).
    // - 횃불을 들고 좌클릭하면 다른 설치물처럼 자리를 골라 세운다(퀵슬롯 → FacilityPlacement → TorchBuilder → PlantTorch).
    // - 세운 횃불 앞에서 우클릭을 길게 누르면 뽑는다. 사다리 회수와 같은 손(ladderGrip)이라 그동안 활·창을 겨누지 않는다.
    // - 타는 시간은 늘지도 줄지도 않는다. 가방은 "새 횃불 여러 개 + 타다 만 것 하나"만 기억하므로, 뽑을 때 남은 시간을 거기에 더한다.
    public sealed partial class IslandField
    {
        /// <summary>이보다 낮은 땅은 물속으로 본다(LandHit과 같은 기준).</summary>
        internal const float ShoreHeight = -.04f;

        const float TorchReach = 2.2f, TorchReachHeight = 1.5f, TorchReclaimSeconds = .5f;
        // 벽에 건 횃불은 머리 위까지 손이 닿는다(TorchBuilder가 허락하는 높이보다 조금 넉넉하게).
        const float TorchReachUp = TorchBuilder.WallHeight + .3f;
        // 세운 횃불이나 동료가 든 횃불 곁에서 목표 체온이 오르는 거리(m). 시트 GlobalConfig TorchWarmRadius(300 = 3m).
        static float TorchWarm => (Tables.Config.TorchWarmRadius ?? 300) / 100f;

        TorchBuilder torchBuilder;
        PlacedTorch nearTorch, reclaimTorch;
        float torchReclaim;

        void RegisterTorch()
        {
            torchBuilder = new TorchBuilder(this);
            Facilities.Register(FacilityKind.Torch, torchBuilder);
            SurfaceProbe.Water = () => waterMap;
        }

        void UnregisterTorch()
        {
            if (torchBuilder == null) return;
            Facilities.Unregister(FacilityKind.Torch, torchBuilder);
            SurfaceProbe.Water = null;
        }

        /// <summary>설치가 끝났다. 들고 있던 타다 만 횃불을 꽂은 것이므로 남은 시간을 옮긴다(아이템 1개는 놓기 화면이 이미 뺌).</summary>
        internal void PlantTorch(Vector3 position, Quaternion rotation)
        {
            float left = torch != null && torch.Left > 0 ? torch.Left : SurvivorTorch.BurnSeconds;
            torch?.Lose();
            PlacedTorch.Build(position, rotation, left);
        }

        /// <summary>켜진 세운 횃불이 range(m) 안에 있는지.</summary>
        bool NearPlacedTorch(float range)
        {
            foreach (var placed in PlacedTorch.All)
                if (placed.Lit && (placed.transform.position - _player.position).sqrMagnitude < range * range) return true;
            return false;
        }

        /// <summary>세운 횃불이나 횃불을 든 동료 곁이라 온기를 받는지. 저체온을 막아 주는 것은 내 손에 든 횃불뿐이다.</summary>
        bool NearWarmTorch()
        {
            float range = TorchWarm;
            if (NearPlacedTorch(range)) return true;
            foreach (var ally in allies)
                if (ally.TorchHeld && !ally.Down && ally.Root != null && (ally.Root.position - _player.position).sqrMagnitude < range * range) return true;
            return false;
        }

        // UpdateLadder 바로 뒤에서(ladderGrip은 거기서 우클릭을 떼면 풀린다). 사다리가 앞에 있으면 사다리가 먼저다.
        void UpdatePlacedTorch(float dt)
        {
            bool free = Application.isFocused && !PlayerFocus.CursorWanted && !PlayerFocus.Placing && !PlayerFocus.HandsFull && !Resting && !swimming
                && !Health.Fainted && !Picking && !butchering && !treating && !MovementLocked && !Stunned
                && !Airborne && !Climbing && !ActionBusy && nearLadder == null;
            nearTorch = free ? FacedTorch() : null;
            if (nearTorch != null && HuntInput.AimPressed && !aiming && !SpearAimView && !RodLineOut)
            {
                ladderGrip = true;
                reclaimTorch = nearTorch;
                torchReclaim = 0f;
            }
            if (nearTorch == null || !ladderGrip || reclaimTorch != nearTorch || supplies == null)
            {
                torchReclaim = 0f;
                reclaimTorch = null;
                return;
            }
            torchReclaim += dt;
            if (torchReclaim < TorchReclaimSeconds) return;
            torchReclaim = 0f;
            reclaimTorch = null;
            PullTorch(nearTorch);
            nearTorch = null;
        }

        // 몸이 보는 쪽에서 가장 가까운 횃불. 다른 상호작용(E)과 같은 기준이다.
        // 조준선(cam.AimRay)은 활·창을 겨눌 때만 마우스를 따라가므로 평소에 대상을 고르는 데 쓰면 안 된다.
        PlacedTorch FacedTorch()
        {
            PlacedTorch best = null;
            float bestGap = TorchReach;
            foreach (var placed in PlacedTorch.All)
            {
                var at = placed.transform.position;
                float up = at.y - _player.position.y;
                if (up < -TorchReachHeight || up > (placed.OnWall ? TorchReachUp : TorchReachHeight)) continue;
                // 벽 너머에서는 뽑지 못한다.
                if (placed.OnWall && Vector3.Dot(_player.position - at, placed.Out) < 0f) continue;
                float gap = FlatGap(at, _player.position);
                if (gap >= bestGap || !Facing(at, gap)) continue;
                bestGap = gap;
                best = placed;
            }
            return best;
        }

        // 남은 시간을 합쳐 5분이 넘으면 횃불 1개가 늘고, 안 넘으면 타다 만 횃불에 보태기만 한다.
        // 그냥 1개로 돌려주면 세웠다 뽑기만 해도 새 횃불이 되어 시간이 불어난다.
        void PullTorch(PlacedTorch placed)
        {
            if (torch == null) return;
            float full = SurvivorTorch.BurnSeconds;
            bool have = supplies.Get(ResourceType.Torch) > 0;
            float sum = placed.Left + (!have ? 0 : torch.Left > 0 ? torch.Left : full);
            bool gain = !have || sum > full;
            if (gain && supplies.Add(ResourceType.Torch, 1) < 1)
            {
                camp.Notify("가방이 가득 차 횃불을 뽑을 수 없어요");
                return;
            }
            torch.SetLeft(have && gain ? sum - full : sum);
            placed.Remove();
            camp.Notify(gain ? "+횃불 1" : "타다 만 횃불에 합쳤어요 (남은 시간 " + FireSource.Duration(sum) + ")");
        }

        string TorchHint()
        {
            if (nearTorch == null) return null;
            return "[우클릭 길게] 횃불 뽑기 (남은 시간 " + FireSource.Duration(nearTorch.Left) + ")";
        }
    }
}
