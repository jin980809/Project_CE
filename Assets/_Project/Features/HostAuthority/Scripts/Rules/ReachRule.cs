namespace ProjectCE.Features.HostAuthority
{
    /// <summary>
    /// 손이 닿는 거리 판정(B5 줍기, C1 채집, C3·C4 철거·회수, C5 장작, C6 상자, C8 작업대 제작, 열매·요리·연료통). 방장이 아는 그 사람 위치와 대상 사이 거리를 본다.
    /// 값은 실제 사용 거리보다 넉넉하다: 걷는 중이거나 접속이 느리면 방장이 보는 위치가 조금 늦기 때문.
    /// 조작 대비가 목적이라 정상 플레이에서 거절되면 안 된다. 거절이 보이면 값을 늘린다.
    /// </summary>
    public static class ReachRule
    {
        /// <summary>바닥 아이템 줍기. 자동 줍기 반경 2m + 날아오는 동안 + 여유.</summary>
        public const float Pickup = 5f;

        /// <summary>채집물(나무·돌) 캐기.</summary>
        public const float Harvest = 5f;

        /// <summary>보관 상자 넣기·꺼내기. 사용 거리 1.4m + 여유.</summary>
        public const float Chest = 4f;

        /// <summary>건축물·시설 철거·회수, 건축 현장 망치질(작업 거리 1.6m + 여유).</summary>
        public const float Remove = 6f;

        /// <summary>모닥불에 장작 넣기.</summary>
        public const float Fire = 5f;

        /// <summary>쓰러진 동물 몸 줍기·손질. 줍기·손질 거리 + 큰 짐승 몸 + 여유.</summary>
        public const float Corpse = 5f;

        /// <summary>덤불 열매 따기. 덤불 가장자리까지 1.2m + 여유.</summary>
        public const float Berry = 4f;

        /// <summary>모닥불 꼬치·그릇에 넣고 꺼내기.</summary>
        public const float Camp = 5f;

        /// <summary>연료통 들기·내려놓기. 붓기는 거리를 재지 않는다.</summary>
        public const float FuelCan = 5f;

        /// <summary>옮기는 요리 들기·내려놓기·떠먹기.</summary>
        public const float Dish = 5f;

        /// <summary>물고기 잡기·미끼 자리. 낚싯대 최대 던지기 6m + 여유(창은 3m).</summary>
        public const float Fish = 12f;

        /// <summary>건축 현장·시설 놓기. 놓는 거리 14m(ConstructionController) + 여유.</summary>
        public const float Place = 20f;

        /// <summary>동물 놀라게 하기(화살이 떨어진 자리). 화살 사거리와 같다.</summary>
        public const float Startle = HuntRule.ArrowReach;

        /// <summary>빗나간 창으로 물고기 겁주기. 창을 던져 물에 들어간 자리(12-10)라 던진 창이 닿는 거리와 같다.</summary>
        public const float FishScare = HuntRule.ThrownSpearReach;

        /// <summary>작업대 레시피 제작. 작업대 사용 거리 1.5m(가장자리 기준) + 작업대 크기 + 여유.</summary>
        public const float Workbench = 5f;

        /// <summary>삽으로 땅 파기. 몸 앞 1.5m를 파므로(TerrainDig.FrontDistance) + 위치 오차 여유.</summary>
        public const float Dig = 5f;

        /// <param name="distance">방장이 아는 그 사람 위치와 대상 사이 거리(m). 위치를 모르면 0을 넘겨 판단하지 않는다.</param>
        public static Verdict Check(float distance, float maxReach)
        {
            if (float.IsNaN(distance) || float.IsInfinity(distance)) return Verdict.Deny(RejectReasons.BadValue);
            return distance <= maxReach ? Verdict.Allow : Verdict.Deny(RejectReasons.TooFar);
        }
    }
}
