using System.Collections.Generic;

namespace ProjectCE.Core
{
    /// <summary>
    /// 생존 HUD가 읽는 플레이어 상태(기획서 5-1 허기·목마름·추위, 5-3 체력).
    /// 값은 생존 기능이 내주고, 그리기는 UI 기능이 맡습니다. 기능끼리 직접 참조하지 않으려고 Core에 둡니다.
    /// </summary>
    public interface ISurvivalStatus
    {
        /// <summary>체력 0~1.</summary>
        float Health01 { get; }

        /// <summary>먹은 음식으로 앞으로 찰 체력(최대 HP 대비 0~1).</summary>
        float Mending01 { get; }

        /// <summary>맞은 직후 1에서 0으로 줄어드는 번쩍임.</summary>
        float HitFlash { get; }

        /// <summary>굶주림·탈수·체온·출혈처럼 몸이 축나서 체력이 줄고 있는지.</summary>
        bool HealthFalling { get; }

        /// <summary>스태미나 0~1.</summary>
        float Stamina01 { get; }

        /// <summary>스태미나를 다 써서 지친 상태.</summary>
        bool Exhausted { get; }

        /// <summary>허기 0~1(1 = 배부름).</summary>
        float Hunger01 { get; }

        /// <summary>수분 0~1(1 = 충분).</summary>
        float Thirst01 { get; }

        /// <summary>체온(°C). 36.5가 정상.</summary>
        float BodyTemperature { get; }

        /// <summary>지금 걸린 상태이상 8종(HUD 아이콘·막대 색).</summary>
        SurvivalCondition Conditions { get; }

        /// <summary>중독이 지금 HP 끝에서부터 덮은 양(최대 HP 대비 0~1). 풀리면 돌아온다.</summary>
        float PoisonCover01 { get; }

        /// <summary>피로·허기·탈수가 막은 스태미나(최대치 대비 0~1). 막대 오른쪽 끝부터 피로, 허기, 탈수 순.</summary>
        float FatigueBlock01 { get; }
        float HungerBlock01 { get; }
        float ThirstBlock01 { get; }

        /// <summary>지금 걸린 상태를 tags에 채웁니다(비우지 않고 덧붙임).</summary>
        void GetStatusTags(List<StatusTag> tags);

        /// <summary>플레이어 위치(월드). 미니맵에 씁니다.</summary>
        UnityEngine.Vector3 Position { get; }

        /// <summary>플레이어가 보는 방향(도, 0 = +Z 북쪽, 시계 방향). 미니맵 화살표에 씁니다.</summary>
        float Heading { get; }
    }
}
